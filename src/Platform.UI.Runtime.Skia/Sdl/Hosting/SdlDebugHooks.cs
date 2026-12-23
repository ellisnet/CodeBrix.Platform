#if DEBUG
using System.Diagnostics;
using System.Globalization;
using CodeBrix.Sdl3;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Drives a running window without a person at the screen, for maintainers. In Debug builds only, and off unless the
/// environment variable <c>CODEBRIX_SDL_DEBUG_SCRIPT</c> holds a script (or the path of one).
/// </summary>
/// <remarks>
/// Commands are separated by <c>;</c> or line ends and run one after the other; each writes what it saw to standard
/// error. Input commands push SDL events, so they take the same way as real input. See <see cref="Execute"/> for the list.
/// <c>CODEBRIX_SDL_DEBUG_EVENTS=1</c> writes every SDL event to standard error as it arrives, and
/// <c>CODEBRIX_SDL_DEBUG_LOG=Information</c> (or another level) the head's log, whatever the application does with logs.
/// <c>CODEBRIX_SDL_DEBUG_PRESENT=Mailbox</c> (or another mode the surface offers) sets the GPU renderer's present mode.
/// </remarks>
internal static class SdlDebugHooks
{
	private const string ScriptVariable = "CODEBRIX_SDL_DEBUG_SCRIPT";

	private static readonly bool _logsEvents = Environment.GetEnvironmentVariable("CODEBRIX_SDL_DEBUG_EVENTS") == "1";

	private static SdlHost _host = null!;
	private static int _changedCount;
	private static int _renderingCount;

	/// <summary>Starts the script, if there is one.</summary>
	/// <param name="host">The host.</param>
	internal static void Start(SdlHost host)
	{
		if (Environment.GetEnvironmentVariable(ScriptVariable) is not { Length: > 0 } script)
		{
			return;
		}

		_host = host;
		_ = RunAsync(File.Exists(script) ? File.ReadAllText(script) : script);
	}

	/// <summary>Writes an event to standard error, if asked for.</summary>
	/// <param name="e">The event.</param>
	internal static unsafe void OnEvent(SDL_Event* e)
	{
		if (_logsEvents && e->Type < SDL_EventType.SDL_EVENT_USER)
		{
			Log($"event: {SDL_GetEventDescription(*e)}");
		}
	}

	/// <summary>The host, once a script runs.</summary>
	internal static SdlHost Host => _host;

	private static SdlWindow Window => _host.Windows[^1];

	private static void OnRendering(object? sender, object e) => _renderingCount++;

	private static async Task RunAsync(string script)
	{
		foreach (var line in script.Split(['\n', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
		{
			var words = line.Split(' ', 2);
			var arguments = words.Length > 1 ? words[1] : "";
			try
			{
				if (words[0] == "wait")
				{
					await Task.Delay(int.Parse(arguments, CultureInfo.InvariantCulture));
				}
				else if (words[0] == "bench")
				{
					// How long posted work takes to come back while a window animates.
					var count = int.Parse(arguments, CultureInfo.InvariantCulture);
					var start = Stopwatch.GetTimestamp();
					for (var i = 0; i < count; i++)
					{
						Window.RequestFrame();
						await Task.Run(static () => { });
					}

					Log($"bench: {count} awaits in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1} ms");
				}
				else
				{
					Execute(words[0], arguments);
				}
			}
			catch (Exception e)
			{
				Log($"{line}: {e.GetType().Name}: {e.Message}");
			}
		}

		Log("script done");
	}

	private static unsafe void Execute(string command, string arguments)
	{
		var numbers = arguments.Split(' ').Select(static word => float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : 0).ToArray();
		var appWindow = _host.Windows.Count > 0 ? Window.Window!.AppWindow : null;
		switch (command)
		{
			case "watch": // counts AppWindow.Changed from now on
				appWindow!.Changed += (_, _) => _changedCount++;
				break;
			case "stats":
				if (_host.Windows.Count == 0)
				{
					Log("stats: no window");
				}

				foreach (var window in _host.Windows)
				{
					Log($"stats: window {(uint)window.WindowId} '{window.Title}' on {_host.VideoDriver}: frames {window.PresentedFrames}, renderer '{window.Renderer?.Description}', client {window.ClientSize.Width}x{window.ClientSize.Height}, framed {window.Size.Width}x{window.Size.Height}, position {window.Position.X},{window.Position.Y}, bounds {window.Bounds}, scale {window.Units.Scale}, density {window.Units.Density}, refresh {window.DisplayRefreshRate}, state {window.State}, visible {window.IsVisible}, activation {window.ActivationState}, presenter {window.Window!.AppWindow.Presenter.Kind}, changed {_changedCount}, Rendering raised {_renderingCount}, flags {SDL_GetWindowFlags(window.Handle)}, cpu {Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds:F0} ms");
				}

				break;
			case "display":
				var display = Windows.Graphics.Display.DisplayInformation.GetOrCreateForWindowId(Window.AppWindowId);
				Log($"display: {display.ScreenWidthInRawPixels}x{display.ScreenHeightInRawPixels}, {display.RawPixelsPerViewPixel}, {display.LogicalDpi} dpi, {display.ResolutionScale}, {display.CurrentOrientation}, diagonal {display.DiagonalSizeInInches?.ToString(CultureInfo.InvariantCulture) ?? "null"}");
				break;
			case "dump": // path
				if (Window.Renderer is GraphiteWindowRenderer graphite)
				{
					// Read back from the texture of the next frame.
					Log($"dump: {arguments} {(graphite.SaveNextFrame(arguments) ? "requested" : "cannot be read back")}");
					Window.RequestFrameNow();
				}
				else
				{
					Log($"dump: {arguments} {(Window.Renderer as SoftwareWindowRenderer)?.SaveFrame(arguments)}");
				}

				break;
			case "key": // name of an SDL key, e.g. A or Left; optionally preceded by ctrl, shift, alt
				PushKey(arguments);
				break;
			case "text":
				PushText(arguments);
				break;
			case "move": // x y, in SDL window coordinates
				PushMotion(numbers[0], numbers[1]);
				break;
			case "down" or "up": // x y button
				PushButton(command == "down", numbers[0], numbers[1], (byte)numbers[2]);
				break;
			case "wheel": // x y, in notches
				PushWheel(numbers[0], numbers[1]);
				break;
			case "resize": // raw pixels, framed
				appWindow!.Resize(new SizeInt32((int)numbers[0], (int)numbers[1]));
				break;
			case "resizeclient": // effective pixels
				appWindow!.ResizeClient(new SizeInt32((int)numbers[0], (int)numbers[1]));
				break;
			case "moveto": // raw pixels
				appWindow!.Move(new PointInt32((int)numbers[0], (int)numbers[1]));
				break;
			case "limits": // min width, min height, max width, max height; 0 for none
				var limited = (OverlappedPresenter)appWindow!.Presenter;
				limited.PreferredMinimumWidth = numbers[0] > 0 ? (int)numbers[0] : null;
				limited.PreferredMinimumHeight = numbers[1] > 0 ? (int)numbers[1] : null;
				limited.PreferredMaximumWidth = numbers[2] > 0 ? (int)numbers[2] : null;
				limited.PreferredMaximumHeight = numbers[3] > 0 ? (int)numbers[3] : null;
				break;
			case "maximize":
				((OverlappedPresenter)appWindow!.Presenter).Maximize();
				break;
			case "minimize":
				((OverlappedPresenter)appWindow!.Presenter).Minimize();
				break;
			case "restore":
				((OverlappedPresenter)appWindow!.Presenter).Restore();
				break;
			case "fullscreen":
				appWindow!.SetPresenter(AppWindowPresenterKind.FullScreen);
				break;
			case "overlapped":
				appWindow!.SetPresenter(AppWindowPresenterKind.Overlapped);
				break;
			case "set": // resizable, minimizable, maximizable, ontop, titlebar; 0 or 1
				var (name, value) = (arguments.Split(' ')[0], numbers[1] != 0);
				var presenter = (OverlappedPresenter)appWindow!.Presenter;
				switch (name)
				{
					case "resizable": presenter.IsResizable = value; break;
					case "minimizable": presenter.IsMinimizable = value; break;
					case "maximizable": presenter.IsMaximizable = value; break;
					case "ontop": presenter.IsAlwaysOnTop = value; break;
					case "titlebar": presenter.SetBorderAndTitleBar(true, value); break;
				}

				break;
			case "title":
				appWindow!.Title = arguments;
				break;
			case "activate":
				Window.Window!.Activate();
				break;
			case "newwindow":
				var window2 = new Microsoft.UI.Xaml.Window { Title = arguments };
				window2.Content = new Microsoft.UI.Xaml.Controls.TextBlock { Text = arguments };
				window2.Activate();
				break;
			case "refuseclose": // the next close request only
				void OnClosing(AppWindow sender, AppWindowClosingEventArgs e)
				{
					Log("closing: refused");
					e.Cancel = true;
					sender.Closing -= OnClosing;
				}

				appWindow!.Closing += OnClosing;
				break;
			case "close": // as Window.Close()
				Window.Window!.Close();
				break;
			case "quit":
				SDL_Event quit = default;
				quit.type = (uint)SDL_EventType.SDL_EVENT_QUIT;
				Push(&quit);
				break;
			case "exit":
				Microsoft.UI.Xaml.Application.Current.Exit();
				break;
			case "exitfromthread":
				var application = Microsoft.UI.Xaml.Application.Current;
				new Thread(() => application.Exit()).Start();
				break;
			case "animate": // 1 or 0: a CompositionTarget.Rendering handler, which asks for a frame after each frame
				if (numbers[0] != 0)
				{
					Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += OnRendering;
				}
				else
				{
					Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= OnRendering;
				}

				break;
			case "hint": // the main callback rate, to measure the alternative to SdlFrameTimer
				SDL_SetHint(SDL_HINT_MAIN_CALLBACK_RATE, arguments);
				break;
			default:
				if (!SdlDebugServices.TryExecute(command, arguments, Window, Log) && !SdlDebugGpu.TryExecute(command, arguments, Window, Log))
				{
					Log($"unknown command '{command}'");
				}

				break;
		}
	}

	private static unsafe void PushKey(string name)
	{
		var modifiers = SDL_Keymod.SDL_KMOD_NONE;
		var words = name.Split(' ');
		foreach (var word in words[..^1])
		{
			modifiers |= word switch
			{
				"ctrl" => SDL_Keymod.SDL_KMOD_LCTRL,
				"shift" => SDL_Keymod.SDL_KMOD_LSHIFT,
				"alt" => SDL_Keymod.SDL_KMOD_LALT,
				_ => throw new FormatException($"unknown modifier '{word}'"),
			};
		}

		var scancode = SDL_GetScancodeFromName(words[^1]);
		SDL_Event e = default;
		e.key.timestamp = SDL_GetTicksNS();
		e.key.windowID = Window.WindowId;
		e.key.which = (SDL_KeyboardID)1;
		e.key.scancode = scancode;
		e.key.key = SDL_GetKeyFromScancode(scancode, SDL_Keymod.SDL_KMOD_NONE, true);
		e.key.mod = modifiers;
		e.key.raw = 8;
		e.type = (uint)SDL_EventType.SDL_EVENT_KEY_DOWN;
		e.key.down = true;
		Push(&e);
		e.type = (uint)SDL_EventType.SDL_EVENT_KEY_UP;
		e.key.down = false;
		Push(&e);
	}

	private static unsafe void PushText(string text)
	{
		// SDL keeps the pointer until the event is handled, so the text is never freed.
		var bytes = System.Text.Encoding.UTF8.GetBytes(text + "\0");
		var copy = (byte*)System.Runtime.InteropServices.NativeMemory.Alloc((nuint)bytes.Length);
		bytes.CopyTo(new Span<byte>(copy, bytes.Length));

		SDL_Event e = default;
		e.type = (uint)SDL_EventType.SDL_EVENT_TEXT_INPUT;
		e.text.timestamp = SDL_GetTicksNS();
		e.text.windowID = Window.WindowId;
		e.text.text = copy;
		Push(&e);
	}

	private static unsafe void PushMotion(float x, float y)
	{
		SDL_Event e = default;
		e.type = (uint)SDL_EventType.SDL_EVENT_MOUSE_MOTION;
		e.motion.timestamp = SDL_GetTicksNS();
		e.motion.windowID = Window.WindowId;
		e.motion.which = (SDL_MouseID)1;
		e.motion.x = x;
		e.motion.y = y;
		Push(&e);
	}

	private static unsafe void PushButton(bool down, float x, float y, byte button)
	{
		SDL_Event e = default;
		e.type = (uint)(down ? SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN : SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP);
		e.button.timestamp = SDL_GetTicksNS();
		e.button.windowID = Window.WindowId;
		e.button.which = (SDL_MouseID)1;
		e.button.button = button;
		e.button.down = down;
		e.button.x = x;
		e.button.y = y;
		Push(&e);
	}

	private static unsafe void PushWheel(float x, float y)
	{
		SDL_Event e = default;
		e.type = (uint)SDL_EventType.SDL_EVENT_MOUSE_WHEEL;
		e.wheel.timestamp = SDL_GetTicksNS();
		e.wheel.windowID = Window.WindowId;
		e.wheel.which = (SDL_MouseID)1;
		e.wheel.x = x;
		e.wheel.y = y;
		e.wheel.mouse_x = 200;
		e.wheel.mouse_y = 200;
		Push(&e);
	}

	private static unsafe void Push(SDL_Event* e)
	{
		if (!SDL_PushEvent(e))
		{
			Log($"SDL_PushEvent failed: {SDL_GetError()}");
		}
	}

	private static void Log(string message)
		=> Console.Error.WriteLine($"[{Stopwatch.GetElapsedTime(0).TotalMilliseconds:F0}] {message}");
}
#endif
