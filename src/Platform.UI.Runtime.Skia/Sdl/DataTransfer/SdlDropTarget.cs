using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Sdl3;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Files and text dropped on a window, through SDL's own drop events. For a head that has nothing better.
/// </summary>
/// <remarks>
/// SDL accepts everything on the application's behalf, and hands over the data only when it is dropped. So while the data
/// hovers, handlers see an empty package. When it is dropped that hovering ends (<c>DragLeave</c>) and a second session
/// with the data runs through <c>DragEnter</c>, <c>DragOver</c> and <c>Drop</c>: a handler that looks at the data before it
/// accepts gets its chance.
/// </remarks>
internal sealed class SdlDropTarget
{
	private readonly Func<SDL_WindowID, Func<double, double, Point>?> _getUnits;
	private readonly Func<SDL_WindowID, DataPackageView, Point, ISdlDropSession?> _startSession;
	private readonly Dictionary<SDL_WindowID, State> _states = new();

	/// <summary>Creates a target without SDL. <see cref="Attach"/> is what a head calls.</summary>
	/// <param name="getUnits">Gives the conversion from SDL's coordinates to effective pixels of a window; null for a window that is gone.</param>
	/// <param name="startSession">Starts a session in a window.</param>
	internal SdlDropTarget(Func<SDL_WindowID, Func<double, double, Point>?> getUnits, Func<SDL_WindowID, DataPackageView, Point, ISdlDropSession?> startSession)
	{
		_getUnits = getUnits;
		_startSession = startSession;
	}

	/// <summary>
	/// Lets the application's windows take drops this way. A head calls it before the first window exists.
	/// </summary>
	/// <param name="host">The host.</param>
	internal static void Attach(SdlHost host)
	{
		var target = new SdlDropTarget(
			id => host.FindWindow(id) is { } window ? window.Units.WindowToEffective : null,
			(id, data, position) => host.FindWindow(id)?.XamlRoot is { } xamlRoot ? new SdlDropSession(xamlRoot, data, position) : null);

		SDL_EventType[] types =
		[
			SDL_EventType.SDL_EVENT_DROP_BEGIN,
			SDL_EventType.SDL_EVENT_DROP_POSITION,
			SDL_EventType.SDL_EVENT_DROP_FILE,
			SDL_EventType.SDL_EVENT_DROP_TEXT,
			SDL_EventType.SDL_EVENT_DROP_COMPLETE,
		];
		foreach (var type in types)
		{
			host.AddEventHandler(type, target.Process);
			SDL_SetEventEnabled(type, true);
		}
	}

	/// <summary>Handles one of SDL's drop events.</summary>
	/// <param name="e">The event.</param>
	internal void Process(SdlInputEvent e)
	{
		var drop = e.Event.drop;
		if (_getUnits(drop.windowID) is not { } toEffective)
		{
			_states.Remove(drop.windowID);
			return;
		}

		if (e.Type == SDL_EventType.SDL_EVENT_DROP_BEGIN || !_states.TryGetValue(drop.windowID, out var state))
		{
			// A session that never got its end is over now.
			if (_states.Remove(drop.windowID, out var stale))
			{
				stale.Hovering?.Abort();
			}

			_states[drop.windowID] = state = new State();
		}

		switch (e.Type)
		{
			case SDL_EventType.SDL_EVENT_DROP_POSITION:
				state.Position = toEffective(drop.x, drop.y);
				if (state.Hovering is null)
				{
					state.Hovering = _startSession(drop.windowID, new DataPackage().GetView(), state.Position);
				}
				else
				{
					_ = state.Hovering.Move(state.Position);
				}

				break;
			case SDL_EventType.SDL_EVENT_DROP_FILE when e.Text is { Length: > 0 } path:
				state.Files.Add(path);
				break;
			case SDL_EventType.SDL_EVENT_DROP_TEXT when e.Text is not null:
				// On Linux SDL sends one event per line, and none for an empty line.
				state.Lines.Add(e.Text);
				break;
			case SDL_EventType.SDL_EVENT_DROP_COMPLETE:
				_states.Remove(drop.windowID);
				state.Hovering?.Abort();
				Complete(drop.windowID, state);
				break;
		}
	}

	private void Complete(SDL_WindowID windowId, State state)
	{
		var package = new DataPackage();
		if (SdlDataFormats.ToStorageItems(state.Files) is { Count: > 0 } items)
		{
			package.SetStorageItems(items);
		}

		if (state.Lines.Count > 0)
		{
			package.SetText(string.Join('\n', state.Lines));
		}

		var data = package.GetView();
		if (data.AvailableFormats.Count == 0)
		{
			// The pointer left the window, or there was nothing usable.
			return;
		}

		if (_startSession(windowId, data, state.Position) is { } session)
		{
			_ = session.Move(state.Position);
			var accepted = session.Drop(state.Position);
			this.LogDebug()?.Debug($"Dropped {string.Join(", ", data.AvailableFormats)} at {state.Position}: {accepted}.");
		}
	}

	private sealed class State
	{
		internal List<string> Files { get; } = new();

		internal List<string> Lines { get; } = new();

		internal ISdlDropSession? Hovering { get; set; }

		internal Point Position { get; set; }
	}
}
