using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Xaml.Controls;
using CodeBrix.Sdl3;
using Windows.Foundation;
using Windows.Graphics;
using Windows.UI.ViewManagement;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

internal sealed unsafe partial class SdlWindow
{
	// The launch size in effective pixels, until the window is shown or the application sets a size itself.
	private Size? _launchSize;

	// Set by Resize while the frame around the window is not known yet; applied once when it is.
	private SizeInt32? _pendingFramedSize;

	private (int? MinWidth, int? MinHeight, int? MaxWidth, int? MaxHeight) _sizeConstraints;

	/// <summary>The window's units.</summary>
	internal SdlUnits Units { get; private set; } = SdlUnits.Default;

	/// <summary>The refresh rate of the display the window is on, or 0 when unknown.</summary>
	internal double DisplayRefreshRate { get; private set; }

	/// <inheritdoc />
	public override void Move(PointInt32 position)
	{
		if (IsClosed)
		{
			return;
		}

		if (!Host.Platform.SupportsWindowPosition)
		{
			Host.Platform.ReportUnsupported("AppWindow.Move", "the windowing system does not let an application place its windows.");
			return;
		}

		// The position is that of the frame, in raw pixels; SDL's is that of the client area.
		var (left, top, _, _) = GetFrame();
		if (!SDL_SetWindowPosition(_handle, Units.RawToWindow((double)position.X) + left, Units.RawToWindow((double)position.Y) + top))
		{
			this.LogError()?.Error($"SDL_SetWindowPosition failed: {SDL_GetError()}");
		}
	}

	/// <summary>
	/// Sets the framed size, in raw pixels: the size <see cref="NativeWindowWrapperBase.Size"/> reports, so
	/// <c>Resize(Size)</c> changes nothing. Before the window manager has framed the window the frame is not known; the
	/// request is then remembered and corrected once.
	/// </summary>
	/// <param name="size">The size.</param>
	public override void Resize(SizeInt32 size)
	{
		if (IsClosed)
		{
			return;
		}

		_launchSize = null;
		_pendingFramedSize = size;
		SetClientSize(ToClientSize(size));
	}

	/// <summary>Sets the client size, in effective pixels: the size <c>Window.Bounds</c> reports.</summary>
	/// <param name="size">The size.</param>
	public override void ResizeClient(SizeInt32 size) => _ = TryResizeClient(new Size(size.Width, size.Height));

	/// <summary>Sets the client size, in effective pixels.</summary>
	/// <param name="size">The size.</param>
	/// <returns>True when SDL took the request.</returns>
	internal bool TryResizeClient(Size size)
	{
		if (IsClosed)
		{
			return false;
		}

		_launchSize = null;

		// A framed Resize that still waits for the frame would correct this size away.
		_pendingFramedSize = null;
		return SetWindowSize(Units.EffectiveToWindow(size));
	}

	private void SetClientSize(SizeInt32 rawSize) => _ = SetWindowSize(Units.RawToWindow(rawSize));

	private bool SetWindowSize(SizeInt32 size)
	{
		if (SDL_SetWindowSize(_handle, size.Width, size.Height))
		{
			return true;
		}

		this.LogError()?.Error($"SDL_SetWindowSize failed: {SDL_GetError()}");
		return false;
	}

	/// <summary>The launch size in SDL window coordinates, for a window that does not exist yet.</summary>
	private SizeInt32 GetLaunchSize()
	{
		var size = ApplicationView.PreferredLaunchViewSize;
		if (size.IsEmpty || size.Width <= 0 || size.Height <= 0)
		{
			size = new Size(InitialWidth, InitialHeight);
		}

		_launchSize = size;
		return SdlUnits.OfPrimaryDisplay().EffectiveToWindow(size);
	}

	/// <summary>
	/// Makes the launch size right for the units the window really has: it may have landed on a display with another
	/// scale, and on some systems a launch size includes the frame.
	/// </summary>
	private void CorrectLaunchSize()
	{
		if (_launchSize is not { } launchSize)
		{
			return;
		}

		var wanted = Units.EffectiveToWindow(launchSize);
		var frame = Host.Platform.LaunchSizeFrame(this);
		wanted = new SizeInt32(Math.Max(1, wanted.Width - frame.Width), Math.Max(1, wanted.Height - frame.Height));

		int width, height;
		if (SDL_GetWindowSize(_handle, &width, &height) && (width != wanted.Width || height != wanted.Height))
		{
			_ = SetWindowSize(wanted);
		}
	}

	private void OnDisplayChanged()
	{
		// The scale first, then the sizes that depend on it: the other way round the first layout is at a wrong size.
		UpdateDisplay();
		if (!WasShown)
		{
			CorrectLaunchSize();
		}

		UpdateMetrics();
	}

	/// <summary>Reads the window's units and display, and tells the framework what changed.</summary>
	internal void UpdateDisplay()
	{
		if (IsClosed)
		{
			return;
		}

		var units = SdlUnits.OfWindow(_handle);
		var changed = units != Units;
		if (changed)
		{
			this.LogInfo()?.Info($"Window {(uint)WindowId}: scale {Units.Scale} -> {units.Scale}, density {Units.Density} -> {units.Density}.");
		}

		Units = units;

		var mode = SDL_GetCurrentDisplayMode(SDL_GetDisplayForWindow(_handle));
		DisplayRefreshRate = mode is null ? 0 : mode->refresh_rate;

		Host.RefreshDisplayInformation(this);
		RasterizationScale = (float)units.Scale;

		if (changed)
		{
			ApplySizeConstraints();
		}
	}

	/// <summary>Reads the window's size and position, tells the framework, and has the window drawn again.</summary>
	private void UpdateMetrics()
	{
		int width, height;
		if (!SDL_GetWindowSizeInPixels(_handle, &width, &height))
		{
			this.LogError()?.Error($"SDL_GetWindowSizeInPixels failed: {SDL_GetError()}");
			return;
		}

		var (left, top, right, bottom) = GetFrame();
		var clientSize = new SizeInt32(width, height);
		var framedSize = new SizeInt32(width + Units.WindowToRaw(left + right), height + Units.WindowToRaw(top + bottom));

		int x = 0, y = 0;
		Position = Host.Platform.SupportsWindowPosition && SDL_GetWindowPosition(_handle, &x, &y)
			? new PointInt32(Units.WindowToRaw(x - left), Units.WindowToRaw(y - top))
			: default;

		var sizeChanged = !clientSize.Equals(ClientSize);
		SetSizes(framedSize, clientSize);

		// The layout expects both to start at (0, 0) and to be equal.
		var bounds = new Rect(default, Units.RawToEffective(clientSize));
		SetBoundsAndVisibleBounds(bounds, bounds);

		if (IsClosed)
		{
			// Closed by a handler of one of the events above.
			return;
		}

		ApplyPendingFramedSize(framedSize, clientSize);

		// Always, not only when the layout asks: a window that got smaller, with nothing in the page that moves, would
		// otherwise keep the picture of the old size.
		if (sizeChanged)
		{
			RequestFrameNow();
		}
		else
		{
			RequestFrame();
		}
	}

	// Exactly one correction per Resize, so a window manager that refuses the size cannot start a loop.
	private void ApplyPendingFramedSize(SizeInt32 framedSize, SizeInt32 clientSize)
	{
		if (_pendingFramedSize is not { } pending || !HasNonClientFrame(framedSize, clientSize))
		{
			return;
		}

		_pendingFramedSize = null;
		if (!framedSize.Equals(pending))
		{
			SetClientSize(ToClientSize(pending, framedSize, clientSize));
		}
	}

	/// <summary>The frame the system draws around the window, in SDL window coordinates; zero when it is not known.</summary>
	private (int Left, int Top, int Right, int Bottom) GetFrame()
	{
		int left = 0, top = 0, right = 0, bottom = 0;
		return SDL_GetWindowBordersSize(_handle, &top, &left, &bottom, &right) ? (left, top, right, bottom) : default;
	}

	private void ApplySizeConstraints()
	{
		var frame = Host.Platform.SizeLimitFrame(this);
		var limits = new SdlSizeLimits(
			Units.LimitToWindow(_sizeConstraints.MinWidth, frame.Width),
			Units.LimitToWindow(_sizeConstraints.MinHeight, frame.Height),
			Units.LimitToWindow(_sizeConstraints.MaxWidth, frame.Width),
			Units.LimitToWindow(_sizeConstraints.MaxHeight, frame.Height)).Normalize();

		// SDL checks each pair against the other, so the old maximum goes before the new minimum comes.
		if (!SDL_SetWindowMaximumSize(_handle, 0, 0)
			|| !SDL_SetWindowMinimumSize(_handle, limits.MinWidth, limits.MinHeight)
			|| !SDL_SetWindowMaximumSize(_handle, limits.MaxWidth, limits.MaxHeight))
		{
			this.LogError()?.Error($"The size limits {limits} were refused: {SDL_GetError()}");
		}
	}
}
