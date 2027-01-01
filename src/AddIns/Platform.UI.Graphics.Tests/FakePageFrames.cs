using System;
using CodeBrix.Platform.UI.Graphics.Internal;

namespace CodeBrix.Platform.UI.Graphics.Tests;

/// <summary>A page the test draws by hand: it records what the scheduler asked for and has a frame only when told.</summary>
internal sealed class FakePageFrames : IWebGpuPageFrames
{
	private Action? _onPageFrame;

	/// <summary>Whether the scheduler follows the page.</summary>
	internal bool IsFollowed => _onPageFrame is not null;

	/// <summary>Whether a frame was asked for since the last one.</summary>
	internal bool IsRequested { get; private set; }

	/// <summary>How many times the scheduler began to follow.</summary>
	internal int StartCalls { get; private set; }

	/// <summary>How many times the page was told to record at once.</summary>
	internal int RecordCalls { get; private set; }

	public void Start(Action onPageFrame)
	{
		StartCalls++;
		_onPageFrame = onPageFrame;
	}

	public void Stop() => _onPageFrame = null;

	public void Request() => IsRequested = true;

	public void Record() => RecordCalls++;

	/// <summary>The page has a frame, asked for by the scheduler or by something else in the page.</summary>
	internal void Draw()
	{
		IsRequested = false;
		_onPageFrame?.Invoke();
	}
}
