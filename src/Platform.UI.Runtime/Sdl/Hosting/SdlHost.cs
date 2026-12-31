using System.Reflection;
using System.Runtime.ExceptionServices;
using CodeBrix.Platform.ApplicationModel.Core;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.UI.Dispatching;
using CodeBrix.Platform.UI.Dispatching.Desktop;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Platform.UI.Xaml.Controls;
using CodeBrix.Sdl3;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel;
using Windows.Graphics.Display;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Sdl;

/// <summary>
/// Runs the framework in SDL windows, on SDL's main callbacks. The windowed heads derive from it and supply an
/// <see cref="ISdlPlatform"/> for what differs per operating system.
/// </summary>
/// <remarks>
/// <para>
/// There is one UI thread: the one that calls <c>Run()</c>, which must be the process's main thread. SDL sleeps until
/// there is an event; <see cref="OnAppEvent"/> only stores it, and <see cref="OnAppIterate"/> then delivers the input,
/// runs posted work and draws the windows whose next frame is due.
/// </para>
/// <para>
/// Nothing in here or in a head may block inside a callback: the application would stand still.
/// </para>
/// </remarks>
internal abstract unsafe class SdlHost : DesktopHost, IDesktopApplicationHost, ISdlInputSink
{
	/// <summary>
	/// How long one iterate runs posted work before it lets input and drawing have their turn, so an application that
	/// posts all the time still answers.
	/// </summary>
	private static readonly TimeSpan _dispatchBudget = TimeSpan.FromMilliseconds(8);

	private static SdlHost? _current;

	private readonly Func<Application> _appBuilder;
	private readonly SdlDispatchQueue _dispatchQueue = new();
	private readonly SdlInputQueue _inputQueue = new();
	private readonly Dictionary<SDL_EventType, Action<SdlInputEvent>> _eventHandlers = new();
	private readonly List<SdlDisplayInformation> _displayInformations = new();

	// Replaced, never changed, so it can be walked while windows open and close.
	private SdlWindow[] _windows = [];

	private int _uiThreadId;
	private int _iterateDepth;
	private bool _wasWindowCreated;
	private bool _isExitRequested;
	private SdlTextInput? _textInput;
	private ExceptionDispatchInfo? _fatalException;

	/// <summary>Creates the host. A process has at most one.</summary>
	/// <param name="appBuilder">Creates the application object.</param>
	/// <param name="options">What the host-builder chain asked for.</param>
	/// <param name="platform">What differs per operating system.</param>
	protected SdlHost(Func<Application> appBuilder, SdlHostOptions options, ISdlPlatform platform)
	{
		if (_current is not null)
		{
			throw new InvalidOperationException("This process has an SDL host already.");
		}

		_current = this;
		_appBuilder = appBuilder;
		Options = options;
		Platform = platform;
		Rendering = new SdlRendering(this);
#if DEBUG
		SdlDebugLog.Start();
#endif

		// The framework may ask for its dispatcher before the run starts.
		_uiThreadId = Environment.CurrentManagedThreadId;
		DispatcherPumpDesktopPlatform.DispatchOverride = (action, _) => Post(action);
		DispatcherPumpDesktopPlatform.HasThreadAccessOverride = () => Environment.CurrentManagedThreadId == _uiThreadId;
	}

	/// <summary>What the host-builder chain asked for.</summary>
	internal SdlHostOptions Options { get; }

	/// <summary>What differs per operating system.</summary>
	internal ISdlPlatform Platform { get; }

	/// <summary>The video driver SDL runs on, or an empty string before the run.</summary>
	internal string VideoDriver { get; private set; } = "";

	/// <summary>The open windows, in the order they were created.</summary>
	internal IReadOnlyList<SdlWindow> Windows => _windows;

	/// <summary>What draws the windows, and the GPU device.</summary>
	internal SdlRendering Rendering { get; }

	/// <summary>Turns Windows' 1 ms timer on while something moves. Replaced when the run starts.</summary>
	internal SdlTimerResolution TimerResolution { get; private set; } = new(null);

	/// <summary>Queues work for the main thread. Can be called from any thread.</summary>
	/// <param name="action">The work.</param>
	internal void Post(Action action) => _dispatchQueue.Post(action);

	/// <summary>Makes the main loop run soon. Can be called from any thread.</summary>
	internal void Wake() => _dispatchQueue.Wake();

	/// <summary>
	/// Adds a handler for a kind of SDL event the host itself does nothing with. This is how a part of the host that has
	/// its own events (clipboard, drops, theme, touch, pen) gets them: on the main thread, in order with everything else.
	/// </summary>
	/// <param name="type">The event type. Each type has one handler.</param>
	/// <param name="handler">The handler.</param>
	internal void AddEventHandler(SDL_EventType type, Action<SdlInputEvent> handler) => _eventHandlers.Add(type, handler);

	/// <summary>The open window with the given SDL id.</summary>
	/// <param name="id">The id, as SDL's events carry it.</param>
	/// <returns>The window, or null when it is closed or not ours.</returns>
	internal SdlWindow? FindWindow(SDL_WindowID id) => Array.Find(_windows, window => window.WindowId == id);

	/// <summary>The open window with the given framework id.</summary>
	/// <param name="id">The id.</param>
	/// <returns>The window, or null.</returns>
	internal SdlWindow? FindWindow(Microsoft.UI.WindowId id) => Array.Find(_windows, window => window.AppWindowId == id);

	/// <summary>The open window an application view belongs to.</summary>
	/// <param name="view">The view.</param>
	/// <returns>The window, or null.</returns>
	internal SdlWindow? FindWindow(ApplicationView view)
		=> Array.Find(_windows, window => ApplicationView.GetForWindowId(window.AppWindowId) == view);

	/// <summary>Adds a window. Called by its constructor.</summary>
	/// <param name="window">The window.</param>
	internal void RegisterWindow(SdlWindow window)
	{
		_wasWindowCreated = true;
		_windows = [.. _windows, window];
	}

	/// <summary>Removes a window that closes. When it was the last, the run ends.</summary>
	/// <param name="window">The window.</param>
	internal void UnregisterWindow(SdlWindow window)
	{
		_displayInformations.RemoveAll(information => information.IsFor(window));
		_windows = Array.FindAll(_windows, other => other != window);
		Wake();
	}

	/// <summary>Adds a display-information object. Called by its constructor.</summary>
	/// <param name="information">The object.</param>
	internal void AddDisplayInformation(SdlDisplayInformation information) => _displayInformations.Add(information);

	/// <summary>Brings what the application reads about a window's display up to date.</summary>
	/// <param name="window">The window.</param>
	internal void RefreshDisplayInformation(SdlWindow window)
	{
		foreach (var information in _displayInformations.FindAll(information => information.IsFor(window)))
		{
			information.Refresh();
		}
	}

	/// <summary>Closes every window without asking, which ends the run.</summary>
	internal void Exit()
	{
		_isExitRequested = true;
		foreach (var window in _windows)
		{
			window.Close();
		}

		Wake();
	}

	/// <summary>The application's id for the desktop (taskbar grouping, the match with a desktop file).</summary>
	/// <returns>The package's name, else the name of the application's assembly.</returns>
	internal static string GetApplicationId()
		=> Package.Current.Id.Name is { Length: > 0 } packageName
			? packageName
			: Assembly.GetEntryAssembly()?.GetName().Name ?? "codebrix.platform.app";

	/// <inheritdoc />
	protected override void Initialize() => _uiThreadId = Environment.CurrentManagedThreadId;

	/// <inheritdoc />
	protected override Task RunLoop()
	{
		SdlMainCallbacks.Run(this);

		// A start-up that crashed must look like one to the caller of Run().
		_fatalException?.Throw();
		return Task.CompletedTask;
	}

	/// <summary>SDL's <c>AppInit</c>: starts SDL's video and queues the start of the application.</summary>
	/// <returns>Whether to go on.</returns>
	internal SDL_AppResult OnAppInit()
	{
		try
		{
			using var synchronizationContext = NativeDispatcher.Main.SynchronizationContext.Apply();

			SetHints();
			TimerResolution = SdlTimerResolution.Create();
			var name = Assembly.GetEntryAssembly()?.GetName();
			SDL_SetAppMetadata(name?.Name, name?.Version?.ToString(), name?.Name);
			Platform.BeforeSdlInit();

			var driver = Platform.ChooseVideoDriver();
			if (driver.Hint is not null)
			{
				SDL_SetHintWithPriority(SDL_HINT_VIDEO_DRIVER, driver.Hint, SDL_HintPriority.SDL_HINT_OVERRIDE);
			}

			if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO))
			{
				ReportNoVideo(driver, SDL_GetError());
				return SDL_AppResult.SDL_APP_FAILURE;
			}

			VideoDriver = SDL_GetCurrentVideoDriver() ?? "";
			var version = SDL_GetVersion();
			this.LogInfo()?.Info($"SDL {SDL_VERSIONNUM_MAJOR(version)}.{SDL_VERSIONNUM_MINOR(version)}.{SDL_VERSIONNUM_MICRO(version)} runs on the '{VideoDriver}' video driver, because {driver.Reason}.");
			Platform.AfterSdlInit(VideoDriver);
			Rendering.Start();

			// SDL would accept files and text dropped on a window. A head that wants that calls SdlDropTarget.Attach.
			SDL_SetEventEnabled(SDL_EventType.SDL_EVENT_DROP_FILE, false);
			SDL_SetEventEnabled(SDL_EventType.SDL_EVENT_DROP_TEXT, false);

			RegisterExtensions();
			Platform.RegisterExtensions(this);

			_dispatchQueue.Post(StartApplication);
			_dispatchQueue.Start(SDL_RegisterEvents(1));
			SdlFrameTimer.SetQueue(_dispatchQueue);
#if DEBUG
			SdlDebugHooks.Start(this);
#endif
			return SDL_AppResult.SDL_APP_CONTINUE;
		}
		catch (Exception e)
		{
			_fatalException = ExceptionDispatchInfo.Capture(e);
			return SDL_AppResult.SDL_APP_FAILURE;
		}
	}

	/// <summary>
	/// SDL's <c>AppEvent</c>. It may run on another thread, and inside any SDL call, so it only stores the event.
	/// </summary>
	/// <param name="e">The event, which SDL frees after this call.</param>
	/// <returns>Whether to go on.</returns>
	internal SDL_AppResult OnAppEvent(SDL_Event* e)
	{
#if DEBUG
		SdlDebugHooks.OnEvent(e);
#endif
		try
		{
			// Our own wake event, and anyone else's user event, has done its job by ending SDL's sleep.
			if (e->Type < SDL_EventType.SDL_EVENT_USER)
			{
				_inputQueue.Enqueue(SdlInputEvent.Copy(e));
			}
		}
		catch (Exception exception)
		{
			this.LogError()?.Error($"The SDL event {e->Type} was lost.", exception);
		}

		return SDL_AppResult.SDL_APP_CONTINUE;
	}

	/// <summary>SDL's <c>AppIterate</c>: input, posted work, drawing, in this order.</summary>
	/// <returns>Whether to go on.</returns>
	internal SDL_AppResult OnAppIterate()
	{
		_iterateDepth++;
		var platformToken = Platform.BeginIterate();
		try
		{
			using var synchronizationContext = NativeDispatcher.Main.SynchronizationContext.Apply();

			// A nested call comes from an operating system's own loop, started by something this very method called
			// (dragging a window's edge, for one). It keeps the windows painted; it must not run one piece of the
			// application inside another.
			if (_iterateDepth == 1)
			{
				_dispatchQueue.BeginIterate();
				_inputQueue.Drain(this);
				_dispatchQueue.Drain(_dispatchBudget);
				Rendering.HandleLoss(SDL_GetTicksNS());
			}

			DrawWindows();
		}
		catch (Exception e)
		{
			this.LogError()?.Error("An iteration of the main loop failed.", e);
		}
		finally
		{
			Platform.EndIterate(platformToken);
			_iterateDepth--;
		}

		if (_fatalException is not null)
		{
			return SDL_AppResult.SDL_APP_FAILURE;
		}

		return _windows.Length == 0 && (_wasWindowCreated || _isExitRequested) ? SDL_AppResult.SDL_APP_SUCCESS : SDL_AppResult.SDL_APP_CONTINUE;
	}

	/// <summary>SDL's <c>AppQuit</c>: frees what is left. SDL shuts itself down afterwards.</summary>
	internal void OnAppQuit()
	{
		try
		{
			this.LogDebug()?.Debug("The run is over.");

			_dispatchQueue.Stop();
			SdlFrameTimer.SetQueue(null);
			foreach (var window in _windows)
			{
				window.Close();
			}

			Rendering.Dispose();
			SdlPointer.ReleaseCursors();
		}
		catch (Exception e)
		{
			this.LogError()?.Error("Shutting down failed.", e);
		}
	}

	/// <inheritdoc />
	void ISdlInputSink.OnKeyDown(in SDL_KeyboardEvent e, string? text)
	{
		var copy = e;
		Guard(copy.type, () => FindWindow(copy.windowID)?.Keyboard?.ProcessKeyDown(copy, text));
	}

	/// <inheritdoc />
	void ISdlInputSink.OnKeyUp(in SDL_KeyboardEvent e)
	{
		var copy = e;
		Guard(copy.type, () => FindWindow(copy.windowID)?.Keyboard?.ProcessKeyUp(copy));
	}

	/// <inheritdoc />
	void ISdlInputSink.OnText(SDL_WindowID windowId, string text)
		=> Guard(SDL_EventType.SDL_EVENT_TEXT_INPUT, () => FindWindow(windowId)?.Keyboard?.ProcessText(text));

	/// <inheritdoc />
	void ISdlInputSink.OnTextEditing(SDL_WindowID windowId, string text, int start, int length)
		=> Guard(SDL_EventType.SDL_EVENT_TEXT_EDITING, () => _textInput?.OnComposition(windowId, text, start, length));

	/// <inheritdoc />
	void ISdlInputSink.OnEvent(in SdlInputEvent e)
	{
		var copy = e;
		Guard(copy.Type, () => HandleEvent(copy));
	}

	private void HandleEvent(in SdlInputEvent e)
	{
		switch (e.Type)
		{
			case >= SDL_EventType.SDL_EVENT_WINDOW_FIRST and <= SDL_EventType.SDL_EVENT_WINDOW_LAST:
				FindWindow(e.Event.window.windowID)?.OnWindowEvent(e.Event.window);
				break;
			case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
				FindWindow(e.Event.motion.windowID)?.Pointer?.ProcessMouse(e.Event);
				break;
			case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN or SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
				FindWindow(e.Event.button.windowID)?.Pointer?.ProcessMouse(e.Event);
				break;
			case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
				FindWindow(e.Event.wheel.windowID)?.Pointer?.ProcessMouse(e.Event);
				break;
			case >= SDL_EventType.SDL_EVENT_DISPLAY_FIRST and <= SDL_EventType.SDL_EVENT_DISPLAY_LAST:
				foreach (var window in _windows)
				{
					window.UpdateDisplay();
				}

				break;
			case SDL_EventType.SDL_EVENT_QUIT:
				OnQuit();
				break;
			default:
				if (_eventHandlers.TryGetValue(e.Type, out var handler))
				{
					handler(e);
				}

				break;
		}
	}

	/// <summary>
	/// The system asks the application to end (macOS's Quit, for one). Every window is asked, as with its close button;
	/// one that refuses stops it.
	/// </summary>
	/// <remarks>SIGTERM and SIGINT do not come here: .NET handles them first and ends the process.</remarks>
	private void OnQuit()
	{
		this.LogDebug()?.Debug("The system asked the application to quit.");

		if (_windows.Length == 0)
		{
			_isExitRequested = true;
			return;
		}

		foreach (var window in _windows)
		{
			if (!window.RequestClose())
			{
				return;
			}
		}
	}

	// One event that fails is dropped; the run goes on.
	private void Guard(SDL_EventType type, Action action)
	{
		try
		{
			action();
		}
		catch (Exception e)
		{
			this.LogError()?.Error($"Handling {type} failed.", e);
		}
	}

	private void DrawWindows()
	{
		var nextDueNs = ulong.MaxValue;
		foreach (var window in _windows)
		{
			if (window.IsClosed || !window.IsFrameRequested)
			{
				continue;
			}

			var nowNs = SDL_GetTicksNS();
			if (window.IsFrameDue(nowNs))
			{
				window.DrawFrame(nowNs);

				// Drawing raises CompositionTarget.Rendering, which often asks for the next frame.
				if (window.IsClosed || !window.IsFrameRequested)
				{
					continue;
				}
			}

			nextDueNs = Math.Min(nextDueNs, window.NextFrameDueNs);
		}

		if (Rendering.RunUpkeep(SDL_GetTicksNS()) is { } upkeepDueNs)
		{
			nextDueNs = Math.Min(nextDueNs, upkeepDueNs);
		}

		if (TimerResolution.Relax(SDL_GetTicksNS()) is { } relaxDueNs)
		{
			nextDueNs = Math.Min(nextDueNs, relaxDueNs);
		}

		if (nextDueNs != ulong.MaxValue)
		{
			SdlFrameTimer.WakeAt(nextDueNs, SDL_GetTicksNS());
		}
	}

	private void StartApplication()
	{
		try
		{
			Application.Start(_ =>
			{
				var application = _appBuilder();
				application.Host = this;
			});
		}
		catch (Exception e)
		{
			_fatalException = ExceptionDispatchInfo.Capture(e);
		}
	}

	private static void SetHints()
	{
		// SDL sleeps until there is an event. SdlFrameTimer makes one when a frame is due.
		SDL_SetHint(SDL_HINT_MAIN_CALLBACK_RATE, "waitevent"u8);

		// The framework decides when the application is over, and a close can be refused.
		SDL_SetHint(SDL_HINT_QUIT_ON_LAST_WINDOW_CLOSE, "0"u8);

		// One device, one kind of event: touch and pen do not also arrive as a mouse, nor a pen as touch.
		SDL_SetHint(SDL_HINT_TOUCH_MOUSE_EVENTS, "0"u8);
		SDL_SetHint(SDL_HINT_PEN_MOUSE_EVENTS, "0"u8);
		SDL_SetHint(SDL_HINT_PEN_TOUCH_EVENTS, "0"u8);

		// The click that activates a window also reaches the control under it.
		SDL_SetHint(SDL_HINT_MOUSE_FOCUS_CLICKTHROUGH, "1"u8);

		// SDL's defaults suit games: a user interface does not keep the screen awake, and a full-screen window stays when
		// another one gets the focus.
		SDL_SetHint(SDL_HINT_VIDEO_ALLOW_SCREENSAVER, "1"u8);
		SDL_SetHint(SDL_HINT_VIDEO_MINIMIZE_ON_FOCUS_LOSS, "0"u8);
	}

	private void ReportNoVideo(SdlVideoDriverChoice driver, string? error)
	{
		// An ordinary condition (no display server), so a clear message and an exit code, not a stack trace.
		var message = $"This application could not open a display{(driver.Hint is null ? "" : $" with SDL's '{driver.Hint}' video driver")}: {error}";
		var details = $"The driver was chosen because {driver.Reason}. {driver.Advice}".TrimEnd();
		Console.Error.WriteLine(message);
		Console.Error.WriteLine(details);
		this.LogError()?.Error($"{message} {details}");
		Environment.ExitCode = 1;
	}

	private void RegisterExtensions()
	{
		ApiExtensibility.Register(typeof(ICoreApplicationExtension), _ => new SdlCoreApplication(this));
		ApiExtensibility.Register(typeof(IApplicationViewExtension), owner => new SdlApplicationView(owner, this));
		ApiExtensibility.Register(typeof(IDisplayInformationExtension), owner => new SdlDisplayInformation(owner, this));
		ApiExtensibility.Register(typeof(INativeWindowFactoryExtension), _ => new SdlWindowFactory(this));
		ApiExtensibility.Register<IXamlRootHost>(typeof(ICodeBrixCorePointerInputSource), host => new SdlPointer(host));
		ApiExtensibility.Register<IXamlRootHost>(typeof(ICodeBrixKeyboardInputSource), host => new SdlKeyboard(host));
		ApiExtensibility.Register<XamlRoot>(typeof(IHeadGraphiteDevice), root => HeadGraphiteDevice.For(root)!);
		_textInput = SdlServices.Register(this);

		AddEventHandler(SDL_EventType.SDL_EVENT_LOW_MEMORY, _ => Rendering.OnLowMemory());
	}
}
