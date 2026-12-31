#if !__NETSTD_REFERENCE__
#nullable enable

using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Storage.Streams;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Media.Imaging;
using CodeBrix.Platform.UI.Composition;
using CodeBrix.Platform.UI.Contracts;
using Windows.Graphics.Display;
using CodeBrix.Platform.UI.Dispatching;
using CodeBrix.Platform.Extensions;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.Helpers;
using System.Threading;

namespace Microsoft.UI.Xaml.Media
{
	public partial class LoadedImageSurface : IDisposable, ICompositionSurface, IPlatformCompositionSurfaceProvider
	{
		private double _dpi = DisplayInformation.GetForCurrentView().RawPixelsPerViewPixel;

		internal PlatformCompositionSurface? InternalSurface;

		PlatformCompositionSurface? IPlatformCompositionSurfaceProvider.PlatformCompositionSurface => InternalSurface;

		// True when the load was started by work of the dispatcher. LoadCompleted then waits its turn behind that work.
		private readonly bool _isStartedOnDispatcher = SynchronizationContext.Current is NativeDispatcherSynchronizationContext;

		/// <summary>
		/// Starts a load on another thread and raises <see cref="LoadCompleted"/> once, with the status it returns.
		/// </summary>
		/// <remarks>
		/// This is the one place where a load that throws ends: it is logged and reported as
		/// <see cref="LoadedImageSourceLoadStatus.Other"/>, so it does not escape the background work. An exception from a
		/// stream that the native decoder is reading does not get here: it cannot cross the native code.
		/// </remarks>
		private LoadedImageSurface(Func<LoadedImageSurface, Task<LoadedImageSourceLoadStatus>> loadAsync)
		{
			_ = Task.Run(async () =>
			{
				LoadedImageSourceLoadStatus status;
				try
				{
					status = await loadAsync(this);
				}
				catch (Exception e)
				{
					typeof(LoadedImageSurface).LogError()?.Error($"Loading an image surface failed: {e}");
					status = LoadedImageSourceLoadStatus.Other;
				}

				RaiseLoadCompleted(status);
			});
		}

		public static LoadedImageSurface StartLoadFromUri(Uri uri) => StartLoadFromUri(uri, null, null);
		public static LoadedImageSurface StartLoadFromUri(Uri uri, Size desiredMaxSize) => StartLoadFromUri(uri, (int)desiredMaxSize.Width, (int)desiredMaxSize.Height);

		private void RaiseLoadCompleted(LoadedImageSourceLoadStatus status)
		{
			// The dispatcher runs this after the work that started the load, so a handler that work attached after
			// StartLoadFrom... returned is seen, however fast the load was. A load started elsewhere has no such order.
			if (_isStartedOnDispatcher || LoadCompleted is not null)
			{
				NativeDispatcher.Main.Enqueue(() => LoadCompleted?.Invoke(this, new(status)));
			}
		}

		private static LoadedImageSurface StartLoadFromUri(Uri uri, int? width, int? height)
		{
			ArgumentNullException.ThrowIfNull(uri);
			if (!uri.IsAbsoluteUri)
			{
				throw new ArgumentException("The URI must be absolute.", nameof(uri));
			}

			var retVal = new LoadedImageSurface(async (LoadedImageSurface imgSurf) =>
			{
				Stream? stream = null;

				try
				{
					if (uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
						uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ||
						uri.IsFile ||
						uri.IsAppData() ||
						EmbeddedResourceScheme.IsResourceUri(uri))
					{
						stream = await AppDataUriEvaluator.ToStream(uri, CancellationToken.None);
					}
					else if (uri.Scheme.Equals("ms-appx", StringComparison.OrdinalIgnoreCase))
					{
						var path = uri.PathAndQuery;

						if (uri.Host is { Length: > 0 })
						{
							// WPE1-14: the host as written when that path exists, else lower-cased as before.
							var host = ApplicationPackageFiles.Platform is null
								? InstalledPackagePath.ResolveHost(uri, global::Windows.ApplicationModel.Package.Current.InstalledPath, path)
								: uri.Host;
							path = host + "/" + path.TrimStart('/');
						}

						if (ApplicationPackageFiles.Platform is { } packageFiles)
						{
							// WPE1-13: the package's files are streams on this platform (Android's APK assets).
							var scale = (int)DisplayInformation.GetForCurrentView().ResolutionScale;
							stream = ApplicationPackageFiles.OpenSeekable(
								packageFiles,
								ApplicationPackageFiles.FindScaledPath(packageFiles, ApplicationPackageFiles.GetRelativePath(uri), scale, BitmapImage.ScaleQualifiers));
						}
						else
						{
							var filePath = BitmapImage.GetScaledPath(path);
							stream = File.OpenRead(filePath);
						}
					}
				}
				catch
				{
					return LoadedImageSourceLoadStatus.NetworkError;
				}

				if (stream is null)
				{
					return LoadedImageSourceLoadStatus.Other;
				}

				using (stream)
				{
					var surface = new PlatformCompositionSurface();
					var result = surface.LoadFromStream(width, height, stream);

					if (result.success)
					{
						imgSurf.InternalSurface = surface;

						imgSurf._decodedSize = GetDecodedSize(surface);
						imgSurf._decodedPhysicalSize = new Size(imgSurf._decodedSize.Width * imgSurf._dpi, imgSurf._decodedSize.Height * imgSurf._dpi);
						imgSurf._naturalPhysicalSize = imgSurf._decodedPhysicalSize;
					}

					return result.success ? LoadedImageSourceLoadStatus.Success : LoadedImageSourceLoadStatus.InvalidFormat;
				}
			});

			return retVal;
		}

		public static LoadedImageSurface StartLoadFromStream(IRandomAccessStream stream) => StartLoadFromStream(stream, null, null);
		public static LoadedImageSurface StartLoadFromStream(IRandomAccessStream stream, Size desiredMaxSize) => StartLoadFromStream(stream, (int)desiredMaxSize.Width, (int)desiredMaxSize.Height);

		private static LoadedImageSurface StartLoadFromStream(IRandomAccessStream stream, int? width, int? height)
		{
			ArgumentNullException.ThrowIfNull(stream);

			var retVal = new LoadedImageSurface((LoadedImageSurface imgSurf) =>
			{
				var surface = new PlatformCompositionSurface();
				var result = surface.LoadFromStream(width, height, stream.AsStream());

				if (result.success)
				{
					imgSurf.InternalSurface = surface;

					imgSurf._decodedSize = GetDecodedSize(surface);
					imgSurf._decodedPhysicalSize = new Size(imgSurf._decodedSize.Width * imgSurf._dpi, imgSurf._decodedSize.Height * imgSurf._dpi);
					imgSurf._naturalPhysicalSize = imgSurf._decodedPhysicalSize;
				}

				return Task.FromResult(result.success ? LoadedImageSourceLoadStatus.Success : LoadedImageSourceLoadStatus.InvalidFormat);
			});

			return retVal;
		}

		private static Size GetDecodedSize(PlatformCompositionSurface surface)
			=> PlatformServices.Imaging.TryGetImageSize(surface, out var width, out var height) ? new Size(width, height) : new Size(0, 0);

		public void Dispose()
		{
			if (InternalSurface is { } surface)
			{
				PlatformServices.Imaging.DisposeImage(surface);
			}
		}
	}
}
#endif
