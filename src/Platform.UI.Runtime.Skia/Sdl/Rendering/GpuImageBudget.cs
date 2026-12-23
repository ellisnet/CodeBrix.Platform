namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Adds up the GPU memory of the raster images uploaded for drawing. The cache that holds them counts entries, not bytes:
/// 256 large photographs would be gigabytes. Pure arithmetic.
/// </summary>
/// <param name="budgetBytes">The memory the images may take.</param>
internal sealed class GpuImageBudget(long budgetBytes)
{
	/// <summary>The budget of a head.</summary>
	internal const long DefaultBytes = 256L * 1024 * 1024;

	private readonly HashSet<(uint Id, bool IsMipmapped)> _images = [];

	/// <summary>
	/// The estimate, in bytes. It still counts what the cache dropped by itself, which only makes the next flush come early.
	/// </summary>
	internal long Bytes { get; private set; }

	/// <summary>Whether the images take more than they may.</summary>
	internal bool IsExceeded => Bytes > budgetBytes;

	/// <summary>Counts an image that is drawn. One that was counted already costs nothing.</summary>
	/// <param name="id">Skia's id of the image.</param>
	/// <param name="width">Its width in pixels.</param>
	/// <param name="height">Its height in pixels.</param>
	/// <param name="isMipmapped">Whether it is uploaded with its smaller versions, which take a third more.</param>
	internal void Add(uint id, int width, int height, bool isMipmapped)
	{
		if (_images.Add((id, isMipmapped)))
		{
			var bytes = (long)width * height * 4;
			Bytes += isMipmapped ? bytes * 4 / 3 : bytes;
		}
	}

	/// <summary>Starts again: the cache was emptied.</summary>
	internal void Clear()
	{
		_images.Clear();
		Bytes = 0;
	}
}
