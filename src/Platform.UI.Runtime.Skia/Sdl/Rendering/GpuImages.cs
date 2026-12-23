using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Uploads the raster images a frame draws, each once, and keeps them on the GPU within a budget. Graphite does not do
/// that by itself: it leaves out every raster image when its recorder has no provider.
/// </summary>
/// <param name="budgetBytes">The memory the images may take.</param>
internal sealed class GpuImages(long budgetBytes = GpuImageBudget.DefaultBytes) : IDisposable
{
	private readonly GpuImageBudget _budget = new(budgetBytes);
	private SKGraphiteImageCache _cache = new();

	/// <summary>How often the images were dropped.</summary>
	internal int FlushCount { get; private set; }

	/// <summary>The estimated memory of the images, in bytes.</summary>
	internal long Bytes => _budget.Bytes;

	/// <summary>The recorder's image provider. Called by Skia while a frame is drawn.</summary>
	/// <param name="recorder">The recorder.</param>
	/// <param name="image">The raster image.</param>
	/// <param name="isMipmapped">Whether the smaller versions are needed too.</param>
	/// <returns>The image on the GPU, or null; Skia then leaves it out.</returns>
	internal SKImage Provide(SKGraphiteRecorder recorder, SKImage image, bool isMipmapped)
	{
		try
		{
			GpuImageSource.KeepAlive(image);
			_budget.Add(image.UniqueId, image.Width, image.Height, isMipmapped);
			if (_cache.FindOrCreate(recorder, image, isMipmapped) is { } uploaded)
			{
				return uploaded;
			}

			this.LogDebug()?.Debug($"An image of {image.Width} x {image.Height} pixels could not be put on the GPU.");
		}
		catch (Exception e)
		{
			// Skia called this, and an exception must not cross its code.
			this.LogError()?.Error("Putting an image on the GPU failed.", e);
		}

		return null!;
	}

	/// <summary>
	/// Drops the images when they take more than they may. Called between two frames; the next frame uploads what it draws.
	/// </summary>
	internal void Trim()
	{
		if (_budget.IsExceeded)
		{
			Flush();
		}
	}

	/// <summary>Drops the images. What a submitted frame still draws lives until the GPU is done with it.</summary>
	internal void Flush()
	{
		var old = _cache;
		_cache = new SKGraphiteImageCache();
		old.Dispose();
		FlushCount++;
		this.LogDebug()?.Debug($"Dropped the images on the GPU, about {_budget.Bytes / (1024 * 1024)} MB.");
		_budget.Clear();
	}

	/// <inheritdoc />
	public void Dispose()
	{
		_cache.Dispose();
		_budget.Clear();
	}
}
