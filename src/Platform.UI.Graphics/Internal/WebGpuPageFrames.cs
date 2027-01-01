using System;
using CodeBrix.Platform.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace CodeBrix.Platform.UI.Graphics.Internal;

/// <summary>
/// The frames of the page an element is in: those of the composition target of its own window, so a second window neither
/// adds frames to this one nor gets any from it.
/// </summary>
/// <remarks>
/// It follows the target's own frames, not <c>CompositionTarget.Rendering</c>: that event is one for all windows, keeps all
/// of them drawing, and is raised before the window's picture is on the screen, which a renderer's work would then delay.
/// On a platform whose native views draw themselves the target has no frames of its own
/// (<c>ICompositionTargetPlatform.RecordsFrames</c>). There it is that event which follows the display, and it needs no
/// asking: it goes on for as long as somebody listens.
/// </remarks>
/// <param name="owner">The element.</param>
internal sealed class WebGpuPageFrames(FrameworkElement owner) : IWebGpuPageFrames
{
	private CompositionTarget? _target;
	private Action? _onPageFrame;
	private bool _followsRendering;

	/// <inheritdoc/>
	public void Start(Action onPageFrame)
	{
		Stop();
		_onPageFrame = onPageFrame;
		_target = owner.XamlRoot?.VisualTree.ContentRoot.CompositionTarget;
		if (_target is null)
		{
			return;
		}

		if (_target.Platform.RecordsFrames)
		{
			_target.FrameTurn += onPageFrame;
		}
		else
		{
			_followsRendering = true;
			CompositionTarget.Rendering += OnRendering;
		}
	}

	/// <inheritdoc/>
	public void Stop()
	{
		if (_followsRendering)
		{
			_followsRendering = false;
			CompositionTarget.Rendering -= OnRendering;
		}
		else if (_target is not null)
		{
			_target.FrameTurn -= _onPageFrame;
		}

		_target = null;
		_onPageFrame = null;
	}

	/// <inheritdoc/>
	public void Request() => (_target as ICompositionTarget)?.RequestNewFrame();

	/// <inheritdoc/>
	public void Record() => _target?.OnRenderFrameOpportunity();

	private void OnRendering(object? sender, object e) => _onPageFrame?.Invoke();
}
