#if __CROSSRUNTIME__ && !__NETSTD_REFERENCE__
#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.Platform.Extensions;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Contracts;
using CodeBrix.Platform.UI.Xaml.Media;
using CodeBrix.Platform.UI.Xaml.Media.Imaging.Svg;
using Microsoft.UI.Composition;
using Windows.Foundation;

namespace Microsoft.UI.Xaml.Media.Imaging;

partial class SvgImageSource
{
	// The published package id of the Svg add-in (the names this line used to print, CodeBrix.Platform.WinUI.Svg /
	// CodeBrix.Platform.UI.Svg, are not packages).
	private const string SvgPackageName = "CodeBrix.Platform.Svg.ApacheLicenseForever";

	private static int _svgPackageMissingReports;

	/// <summary>
	/// Gets how many times this process reported that no SVG provider is registered (at most once: the report is not
	/// repeated per image).
	/// </summary>
	internal static int SvgPackageMissingReports => Volatile.Read(ref _svgPackageMissingReports);

	private Task<ImageData>? _currentOpenTask;

	// Cancelled when the source gets another document or is unloaded, and by nothing else: a new subscriber makes the
	// base class open the source again, and has to get the load that is already running.
	private CancellationTokenSource? _currentOpenCancellation;

	private ISvgProvider? _svgProvider;

	// Held while a surface is made from the provider's picture, which happens on a pool thread, and while the provider
	// disposes that picture. Without it the surface can get a picture whose native object is being freed, and releases it
	// a second time later: that corrupts memory, and the process can end at any point after it.
	private readonly object _pictureGate = new();

	internal event EventHandler? SourceLoaded;

	private void InitSvgProvider()
	{
		if (!ApiExtensibility.CreateInstance(this, out _svgProvider))
		{
			LogSvgPackageError();
		}

		if (_svgProvider is not null)
		{
			_svgProvider.SourceLoaded += OnSourceLoaded;
		}
	}

	private bool TryOpenSvgImageData(out Task<ImageData> asyncImage)
	{
		if (_currentOpenTask is null)
		{
			_currentOpenCancellation = new CancellationTokenSource();
			_currentOpenTask = LoadSvgImageAsync(_currentOpenCancellation.Token);
		}

		asyncImage = _currentOpenTask;
		return true;
	}

	private async Task<ImageData> LoadSvgImageAsync(CancellationToken ct)
	{
		if (_svgProvider is null)
		{
			LogSvgPackageError();
			return ImageData.Empty;
		}

		var imageData = await GetSvgImageDataAsync(ct);
		if (ct.IsCancellationRequested)
		{
			return ImageData.Empty;
		}

		if (imageData.Kind == ImageDataKind.ByteArray &&
			imageData.ByteArray is not null)
		{
			if (await _svgProvider.TryLoadSvgDataAsync(imageData.ByteArray))
			{
				return imageData;
			}

			// The provider has raised the event. The error tells an ImageBrush that its picture failed.
			return ct.IsCancellationRequested
				? ImageData.Empty
				: ImageData.FromError(new InvalidOperationException("The SVG document could not be parsed."));
		}

		if (imageData.Kind == ImageDataKind.Error && HasUriToFetch)
		{
			// A fetch can fail before the caller that set the URI goes on. The event comes later, as the events of a
			// successful load do, so that a handler attached after the URI was set gets it.
			await Task.Yield();
			if (ct.IsCancellationRequested)
			{
				return ImageData.Empty;
			}

			RaiseImageFailed(SvgImageSourceLoadStatus.NetworkError);
			return imageData;
		}

		return ImageData.Empty;
	}

	// An empty URI is no source. It has become the application's folder by now, or, set in XAML, the folder of the page.
	private bool HasUriToFetch
		=> _stream is null && AbsoluteUri is { } uri && !(uri.IsLocalResource() && uri.AbsolutePath.EndsWith('/'));

	internal UIElement? GetCanvas() => _svgProvider?.GetCanvas();

	internal bool IsParsed => _svgProvider?.IsParsed ?? false;

	internal Size SourceSize => _svgProvider?.SourceSize ?? default;

	private void OnSourceLoaded(object? sender, EventArgs e) => SourceLoaded?.Invoke(this, EventArgs.Empty);

	private void Unload()
	{
		lock (_pictureGate)
		{
			_svgProvider?.Unload();
		}
	}

	private PlatformCompositionSurface? CreateSurfaceFromLoadedPicture()
	{
		lock (_pictureGate)
		{
			return _svgProvider?.TryGetLoadedDataAsPictureAsync() is { } picture
				? PlatformServices.Imaging.CreateSurfaceFromPicture(picture, _svgProvider.SourceSize)
				: null;
		}
	}

	private protected override void UnloadImageSourceData()
	{
		_currentOpenCancellation?.Cancel();
		_currentOpenCancellation = null;
		_currentOpenTask = null;
		Unload();
	}

	private void LogSvgPackageError()
	{
		// Once per process, as a warning: an app without the Svg add-in (or a platform whose Svg flavor is not
		// registered yet) used to get one ERROR per SvgImageSource, naming a package that does not exist.
		if (Interlocked.Exchange(ref _svgPackageMissingReports, 1) != 0)
		{
			return;
		}

		if (this.Log().IsEnabled(LogLevel.Warning))
		{
			this.Log().LogWarning($"SvgImageSource: no SVG provider is registered, SVG images stay empty. To use SVG on this platform, install the {SvgPackageName} package.");
		}
	}
}
#endif
