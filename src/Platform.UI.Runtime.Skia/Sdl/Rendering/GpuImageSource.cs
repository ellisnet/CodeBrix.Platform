using System.Runtime.CompilerServices;
using CodeBrix.GraphicsCore.Skia;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Keeps the native half of a raster image alive for as long as the garbage collector has not taken its managed half.
/// </summary>
/// <remarks>
/// CodeBrix.GraphicsCore (1.0.355.1098) wraps every image it shows an image provider in an <see cref="SKImage"/> that does
/// not own the native image, and leaves that object to the garbage collector. Once the native image is freed, its address
/// can go to a new image; the library then takes the forgotten object for the new image's own and gives the only
/// reference to the new image away. The process ends with a segmentation fault some frames later. An address cannot be
/// used again while the image that has it lives. This class can go when the library disposes that object itself
/// (<c>SKGraphiteContext.InvokeFindOrCreate</c>).
/// </remarks>
internal sealed class GpuImageSource
{
	private static readonly ConditionalWeakTable<SKImage, GpuImageSource> _sources = new();

	// A recorded picture is what can hold a reference of its own to an image. It is freed by its own finalizer.
	private readonly SKPicture _picture;
	private readonly long _bytes;

	private GpuImageSource(SKImage image)
	{
		using var recorder = new SKPictureRecorder();
		recorder.BeginRecording(new SKRect(0, 0, 1, 1)).DrawImage(image, 0, 0, SKSamplingOptions.Default);
		_picture = recorder.EndRecording();

		// The collector does not see native memory, and has to know that there is a reason to run.
		_bytes = Math.Max(1, (long)image.Width * image.Height * 4);
		GC.AddMemoryPressure(_bytes);
	}

	~GpuImageSource() => GC.RemoveMemoryPressure(_bytes);

	/// <summary>Keeps an image alive for as long as the object that stands for it.</summary>
	/// <param name="image">The image, as an image provider gets it.</param>
	internal static void KeepAlive(SKImage image) => _sources.GetValue(image, static image => new GpuImageSource(image));
}
