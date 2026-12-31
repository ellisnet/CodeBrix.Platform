using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace CodeBrix.Platform.UI.Graphics.Internal;

/// <summary>Streams the glTF and picture readers can work with: they seek, which a file of an application package need not.</summary>
internal static class AssetStreams
{
	/// <summary>The stream itself when it can seek; otherwise a copy of it in memory, and the stream is disposed.</summary>
	/// <param name="stream">The stream, at its beginning.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>A stream that can seek, at its beginning.</returns>
	internal static async Task<Stream> ToSeekableAsync(Stream stream, CancellationToken cancellationToken)
	{
		if (stream.CanSeek)
		{
			return stream;
		}

		using (stream)
		{
			return await CopyToMemoryAsync(stream, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>The rest of a stream, in memory.</summary>
	/// <param name="stream">The stream; it is not disposed.</param>
	/// <param name="cancellationToken">Cancels the copy.</param>
	/// <returns>The copy, at its beginning.</returns>
	internal static async Task<MemoryStream> CopyToMemoryAsync(Stream stream, CancellationToken cancellationToken)
	{
		var memory = new MemoryStream();
		await stream.CopyToAsync(memory, cancellationToken).ConfigureAwait(false);
		memory.Position = 0;
		return memory;
	}
}
