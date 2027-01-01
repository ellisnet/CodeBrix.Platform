using System;

namespace CodeBrix.Platform.UI.Graphics.Internal;

/// <summary>
/// The frames of the page a view is in, as the PagePaced driver of the frame scheduler
/// (<see cref="WebGpuFrameScheduler"/>) needs them. Every member is called on the owner's thread.
/// </summary>
internal interface IWebGpuPageFrames
{
	/// <summary>
	/// From now on <paramref name="onPageFrame"/> runs, on the owner's thread, for each frame of the page: the page has
	/// drawn one, and the next is to be prepared. Following asks for no frame.
	/// </summary>
	/// <param name="onPageFrame">What to run. It must be quick: the page is in the middle of its frame.</param>
	void Start(Action onPageFrame);

	/// <summary>Stops following the page.</summary>
	void Stop();

	/// <summary>Asks the page for one more frame, at the page's own rate; several calls make one frame.</summary>
	void Request();

	/// <summary>
	/// Lets the page record its next frame at once, with the picture just presented, instead of after it has drawn once
	/// more: the picture is on the screen one frame of the page earlier. The page still records and draws once per frame.
	/// Runs the paint of the page's elements.
	/// </summary>
	void Record();
}
