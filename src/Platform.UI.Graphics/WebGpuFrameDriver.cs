namespace CodeBrix.Platform.UI.Graphics;

/// <summary>
/// What decides when a <c>WebGpuRenderView</c> renders a frame. Every driver uses the same frame protocol
/// (<c>BeginFrame</c> / <c>EndFrame</c>); the built-in drivers simply call it for you, on the user-interface
/// thread.
/// </summary>
public enum WebGpuFrameDriver
{
	/// <summary>
	/// The default: the view renders frame after frame at its <c>TargetFrameRate</c>, on the user-interface thread,
	/// raising <c>Render</c> for each one, until <c>IsPaused</c> is set or the view leaves the visual tree. A frame
	/// that runs late is never "caught up": the next one simply starts as soon as possible, so a slow frame costs
	/// frame rate, never a backlog.
	/// </summary>
	Continuous = 0,

	/// <summary>
	/// The view renders one frame for each <c>Invalidate()</c> (several calls before that frame runs make one
	/// frame), plus one when it is loaded, one when its pixel size changes and one after its device was lost, on the
	/// user-interface thread. For pictures that change only when something happens.
	/// </summary>
	OnDemand = 1,

	/// <summary>
	/// The view never renders by itself: the application (or a native module) calls <c>BeginFrame</c> and
	/// <c>EndFrame</c> whenever it likes, from whichever ONE thread it likes - its own render thread included.
	/// </summary>
	Manual = 2,

	/// <summary>
	/// The view keeps time with the page: one frame for each frame the page (the window the view is in) draws, on the
	/// user-interface thread, raising <c>Render</c> for each one, until <c>IsPaused</c> is set or the view leaves the
	/// visual tree. Every frame the page draws then shows a new picture and none is rendered for nothing, whatever the
	/// display's refresh rate - which <see cref="Continuous"/>, with a clock of its own, cannot promise. For motion that
	/// has to look even.
	/// </summary>
	/// <remarks>
	/// <c>TargetFrameRate</c> is a limit here: zero for none, so one frame for every frame of the page. Its default
	/// of 60 is a limit too, on a display with a higher refresh rate. A limit below the
	/// page's rate leaves frames of the page out, and is even when it divides that rate (30 of 60: every second one);
	/// otherwise the distance between two pictures alternates between two whole numbers of frames of the page. The driver
	/// keeps the page drawing at the page's rate, also with a lower limit and when nothing else in the page changes.
	/// </remarks>
	PagePaced = 3,
}
