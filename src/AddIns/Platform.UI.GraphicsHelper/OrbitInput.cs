using System;
using System.Collections.Generic;
using System.Numerics;
using CodeBrix.GraphicsCore.Graphics3D;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace CodeBrix.Platform.UI.Graphics;

/// <summary>
/// Drives an <see cref="OrbitController"/> with an element's pointer input: a drag turns the camera; a drag with the right or
/// middle button, or with Shift, moves it sideways; the wheel zooms; two fingers zoom and move. The element is usually the
/// <see cref="WebGpuRenderView"/> the camera is for, whose pixels the controller works in.
/// </summary>
/// <remarks>
/// Create it, use it and dispose it on the user-interface thread. It moves the controller there, so it is made for a view whose
/// frames run on that thread. It marks the input it uses as handled.
/// </remarks>
public sealed class OrbitInput : IDisposable
{
	// One notch of a mouse wheel.
	private const float WheelNotch = 120f;

	private readonly HashSet<uint> _pressed = new();
	private bool _isEnabled = true;
	private bool _isDisposed;

	/// <summary>Starts listening to the element.</summary>
	/// <param name="element">The element whose pointer input is used.</param>
	/// <param name="controller">The controller it moves.</param>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> or <paramref name="controller"/> is null.</exception>
	public OrbitInput(UIElement element, OrbitController controller)
	{
		ArgumentNullException.ThrowIfNull(element);
		ArgumentNullException.ThrowIfNull(controller);
		Element = element;
		Controller = controller;

		element.PointerPressed += OnPointerPressed;
		element.PointerMoved += OnPointerMoved;
		element.PointerReleased += OnPointerEnded;
		element.PointerCanceled += OnPointerEnded;
		element.PointerCaptureLost += OnPointerEnded;
		element.PointerWheelChanged += OnPointerWheelChanged;
	}

	/// <summary>The element whose pointer input is used.</summary>
	public UIElement Element { get; }

	/// <summary>The controller it moves.</summary>
	public OrbitController Controller { get; }

	/// <summary>Whether input moves the camera; the default is true. Setting it to false ends a drag that is under way.</summary>
	public bool IsEnabled
	{
		get => _isEnabled;
		set
		{
			_isEnabled = value;
			if (!value)
			{
				ReleaseAll();
			}
		}
	}

	/// <summary>Input moved the camera. A view whose driver is OnDemand needs an <see cref="WebGpuRenderView.Invalidate"/> to show
	/// it.</summary>
	public event EventHandler Changed;

	/// <summary>Stops listening. A drag that is under way ends.</summary>
	public void Dispose()
	{
		if (_isDisposed)
		{
			return;
		}

		_isDisposed = true;
		Element.PointerPressed -= OnPointerPressed;
		Element.PointerMoved -= OnPointerMoved;
		Element.PointerReleased -= OnPointerEnded;
		Element.PointerCanceled -= OnPointerEnded;
		Element.PointerCaptureLost -= OnPointerEnded;
		Element.PointerWheelChanged -= OnPointerWheelChanged;
		ReleaseAll();
	}

	/// <summary>A pointer went down on the element.</summary>
	/// <param name="pointerId">The pointer.</param>
	/// <param name="position">Where, in the element's pixels.</param>
	internal void Press(uint pointerId, Vector2 position)
	{
		if (_isEnabled)
		{
			_pressed.Add(pointerId);
			Controller.PointerDown((int)pointerId, position);
		}
	}

	/// <summary>A pointer moved.</summary>
	/// <param name="pointerId">The pointer.</param>
	/// <param name="position">Where to, in the element's pixels.</param>
	/// <param name="mode">What a drag with one pointer does.</param>
	/// <returns>True when the pointer is one that was pressed here.</returns>
	internal bool Move(uint pointerId, Vector2 position, OrbitDragMode mode)
	{
		// The controller would take a pointer it does not know as pressed; one that only passes over must not count.
		if (!_pressed.Contains(pointerId))
		{
			return false;
		}

		if (Controller.PointerMove((int)pointerId, position, mode))
		{
			Changed?.Invoke(this, EventArgs.Empty);
		}

		return true;
	}

	/// <summary>A pointer went up, or was taken away.</summary>
	/// <param name="pointerId">The pointer.</param>
	/// <returns>True when the pointer is one that was pressed here.</returns>
	internal bool Release(uint pointerId)
	{
		if (!_pressed.Remove(pointerId))
		{
			return false;
		}

		Controller.PointerUp((int)pointerId);
		return true;
	}

	/// <summary>The wheel turned.</summary>
	/// <param name="delta">How far, in the platform's units: positive away from the user, 120 for one notch.</param>
	/// <returns>True when the input was used.</returns>
	internal bool Wheel(int delta)
	{
		if (!_isEnabled || delta == 0)
		{
			return false;
		}

		// One notch is one step of the controller's own wheel; a touch pad sends many small parts of one.
		var step = delta > 0 ? Controller.WheelZoomIn : Controller.WheelZoomOut;
		if (Controller.Zoom(MathF.Pow(step, Math.Abs(delta) / WheelNotch)))
		{
			Changed?.Invoke(this, EventArgs.Empty);
		}

		return true;
	}

	private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
	{
		if (!_isEnabled)
		{
			return;
		}

		Press(e.Pointer.PointerId, PixelsOf(e.GetCurrentPoint(Element)));
		Element.CapturePointer(e.Pointer);
		e.Handled = true;
	}

	private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
	{
		var point = e.GetCurrentPoint(Element);
		var pan = point.Properties.IsRightButtonPressed || point.Properties.IsMiddleButtonPressed
			|| (e.KeyModifiers & VirtualKeyModifiers.Shift) != 0;
		if (Move(e.Pointer.PointerId, PixelsOf(point), pan ? OrbitDragMode.Pan : OrbitDragMode.Orbit))
		{
			// A ScrollViewer around the element would otherwise take a finger over once it has moved a little. It signs up while
			// the press goes up the tree, after this element saw it, so the press is too early to refuse.
			Element.CancelDirectManipulations();
			e.Handled = true;
		}
	}

	private void OnPointerEnded(object sender, PointerRoutedEventArgs e)
	{
		if (Release(e.Pointer.PointerId))
		{
			Element.ReleasePointerCapture(e.Pointer);
			e.Handled = true;
		}
	}

	private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
	{
		var properties = e.GetCurrentPoint(Element).Properties;
		if (!properties.IsHorizontalMouseWheel && Wheel(properties.MouseWheelDelta))
		{
			e.Handled = true;
		}
	}

	private void ReleaseAll()
	{
		foreach (var pointerId in _pressed)
		{
			Controller.PointerUp((int)pointerId);
		}

		if (_pressed.Count > 0)
		{
			_pressed.Clear();
			Element.ReleasePointerCaptures();
		}
	}

	private Vector2 PixelsOf(PointerPoint point)
	{
		var scale = Element.XamlRoot?.RasterizationScale ?? 1.0;
		return new Vector2((float)(point.Position.X * scale), (float)(point.Position.Y * scale));
	}
}
