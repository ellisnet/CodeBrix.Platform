using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Platform.UI.NativeElementHosting;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// Shows a native window (<see cref="Win32NativeWindow"/>) inside the page, as a child of the SDL window. It lies above
/// what the framework draws, so it is cut to the outline the framework leaves free for it: XAML content that overlaps it,
/// a flyout for one, stays visible.
/// </summary>
/// <param name="presenter">The element that has the native window as its content.</param>
internal sealed class WindowsNativeElementHostingExtension(ContentPresenter presenter) : ContentPresenter.INativeElementHostingExtension
{
	private WindowsWindowSubclass? _window;
	private HWND _attached;

	// In raw pixels of the client area.
	private Rect _rectangle;

	// What the native window is cut to now, relative to itself. Null forces the next cut.
	private string? _appliedClip;

	/// <inheritdoc />
	public bool IsNativeElement(object content) => content is Win32NativeWindow;

	/// <inheritdoc />
	public void AttachNativeElement(object content)
	{
		var hwnd = GetHandle(content);
		var window = XamlRootMap.GetHostForRoot(presenter.XamlRoot!) is SdlWindow sdlWindow ? WindowsWindowSubclass.For(sdlWindow) : null;
		if (window is null)
		{
			throw new InvalidOperationException("The element is not in an open window.");
		}

		// Layered for the opacity; without its own title bar and border.
		var exStyle = PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
		var style = PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
		_ = PInvoke.SetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, exStyle | (int)WINDOW_EX_STYLE.WS_EX_LAYERED);
		_ = PInvoke.SetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE, (style | (int)WINDOW_STYLE.WS_CLIPSIBLINGS) & ~(int)WINDOW_STYLE.WS_CAPTION);

		_ = PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_SHOWNORMAL);

		if (PInvoke.SetParent(hwnd, window.Hwnd).IsNull && Marshal.GetLastWin32Error() is var error and not 0)
		{
			this.LogError()?.Error($"{nameof(PInvoke.SetParent)} failed: {WindowsHelper.GetErrorMessage((uint)error)}");
			return;
		}

		_window = window;
		_attached = hwnd;
		_appliedClip = null;
		window.NativeElementClipChanged += UpdateClip;
	}

	/// <inheritdoc />
	public void DetachNativeElement(object content)
	{
		var hwnd = GetHandle(content);
		_ = PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_HIDE);

		if (PInvoke.SetParent(hwnd, HWND.Null).IsNull && Marshal.GetLastWin32Error() is var error and not 0)
		{
			this.LogError()?.Error($"{nameof(PInvoke.SetParent)} failed: {WindowsHelper.GetErrorMessage((uint)error)}");
		}

		if (_window is { } window)
		{
			window.NativeElementClipChanged -= UpdateClip;
		}

		_window = null;
		_attached = default;
	}

	/// <inheritdoc />
	public void ArrangeNativeElement(object content, Rect arrangeRect)
	{
		var hwnd = GetHandle(content);
		var scale = presenter.XamlRoot?.RasterizationScale ?? 1;
		_rectangle = new Rect(ToRaw(arrangeRect.X), ToRaw(arrangeRect.Y), ToRaw(arrangeRect.Width), ToRaw(arrangeRect.Height));

		if (!PInvoke.SetWindowPos(
			hwnd,
			HWND.Null,
			(int)_rectangle.X,
			(int)_rectangle.Y,
			(int)_rectangle.Width,
			(int)_rectangle.Height,
			SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE))
		{
			this.LogError()?.Error($"{nameof(PInvoke.SetWindowPos)} failed: {WindowsHelper.GetErrorMessage()}");
		}

		_appliedClip = null;
		UpdateClip();

		double ToRaw(double value) => double.IsFinite(value * scale) ? value * scale : 0;
	}

	/// <inheritdoc />
	public Size MeasureNativeElement(object content, Size childMeasuredSize, Size availableSize)
		=> new(
			double.IsFinite(availableSize.Width) ? availableSize.Width : 0,
			double.IsFinite(availableSize.Height) ? availableSize.Height : 0);

	/// <inheritdoc />
	public void ChangeNativeElementOpacity(object content, double opacity)
	{
		if (!PInvoke.SetLayeredWindowAttributes(GetHandle(content), new COLORREF(0), (byte)Math.Round(opacity * 255), LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA))
		{
			this.LogError()?.Error($"{nameof(PInvoke.SetLayeredWindowAttributes)} failed: {WindowsHelper.GetErrorMessage()}");
		}
	}

	/// <inheritdoc />
	public object CreateSampleComponent(string text)
	{
		var title = Random.Shared.NextInt64().ToString(CultureInfo.InvariantCulture);
		using var process = Process.Start(new ProcessStartInfo
		{
			FileName = "powershell.exe",
			Arguments = $"-NoExit -Command \"$Host.UI.RawUI.WindowTitle = '{title}'\"",
			UseShellExecute = true,
		});

		HWND hwnd = default;
		return SpinWait.SpinUntil(() => !(hwnd = PInvoke.FindWindow(null, title)).IsNull, TimeSpan.FromSeconds(50))
			? new Win32NativeWindow(hwnd)
			: throw new InvalidOperationException("Could not find the window of the created process.");
	}

	private static HWND GetHandle(object content)
		=> content is Win32NativeWindow window
			? (HWND)window.Hwnd
			: throw new ArgumentException($"content is not a {nameof(Win32NativeWindow)} instance.", nameof(content));

	/// <summary>Cuts the native window to the part of it that no XAML content covers.</summary>
	private void UpdateClip()
	{
		if (_window is not { } window)
		{
			return;
		}

		using var bounds = new GfxPathBuilder();
		bounds.AddRect(new GfxRect((float)_rectangle.Left, (float)_rectangle.Top, (float)_rectangle.Right, (float)_rectangle.Bottom));
		using var boundsPath = bounds.Snapshot();

		using var clip = new GfxPath();
		_ = window.NativeElementClip.Op(boundsPath, GfxPathOp.Intersect, clip);
		clip.Transform(GfxMatrix.CreateTranslation((float)-_rectangle.X, (float)-_rectangle.Y));

		// Most frames change nothing here.
		var description = clip.ToSvgPathData();
		if (description == _appliedClip)
		{
			return;
		}

		using var region = WindowsRegion.Create(clip, window.Hwnd);
		if (region is null)
		{
			return;
		}

		if (region.ApplyTo(_attached))
		{
			_appliedClip = description;
		}
	}
}
