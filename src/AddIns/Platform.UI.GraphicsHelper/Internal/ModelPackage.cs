using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.Graphics3D.Gltf2.Schema2;
using CodeBrix.Graphics3D.Gltf2.Validation;

namespace CodeBrix.Platform.UI.Graphics.Internal;

/// <summary>
/// Makes one GLB, with everything inside, of a glTF model and its side files, in memory, with CodeBrix.Graphics3D.Gltf2. A .gltf
/// usually has side files; a .glb may have them too (the models of a kit often share one picture beside them).
/// </summary>
internal static class ModelPackage
{
	/// <summary>A text file without the byte order mark some editors put in front.</summary>
	/// <param name="content">The file.</param>
	/// <returns>The text.</returns>
	internal static ReadOnlyMemory<byte> WithoutByteOrderMark(ReadOnlyMemory<byte> content) =>
		content.Span.StartsWith("\uFEFF"u8) ? content[3..] : content;

	/// <summary>Packs a model. A GLB without side files is returned as it is.</summary>
	/// <param name="model">The model, a stream that can seek, at its beginning. It is returned or disposed.</param>
	/// <param name="name">What to call it in a message.</param>
	/// <param name="readSideFile">Reads a side file by the path the model uses.</param>
	/// <param name="cancellationToken">Cancels it.</param>
	/// <returns>The GLB, at its beginning.</returns>
	/// <exception cref="InvalidDataException">The model cannot be read.</exception>
	internal static async Task<Stream> ToOneGlbAsync(Stream model, string name, Func<RelativePath, Task<byte[]>> readSideFile, CancellationToken cancellationToken)
	{
		var isReturned = false;
		try
		{
			// The library asks for a side file while it reads the model and wants the answer at once, but a package file can only
			// be opened asynchronously. So the side files are read first.
			var (isGlb, json) = await ReadJsonAsync(model, cancellationToken).ConfigureAwait(false);
			var uris = ReadSideFileUris(json, name);
			model.Position = 0;
			if (isGlb && uris.Count == 0)
			{
				isReturned = true;
				return model;
			}

			var sideFiles = new Dictionary<string, ArraySegment<byte>>(StringComparer.Ordinal);
			foreach (var uri in uris)
			{
				if (!sideFiles.ContainsKey(uri))
				{
					cancellationToken.ThrowIfCancellationRequested();
					var path = RelativePath.Parse(Uri.UnescapeDataString(uri))
						?? throw new InvalidDataException($"The glTF model '{name}' names the file '{uri}', which is not a relative path.");
					sideFiles.Add(uri, await readSideFile(path).ConfigureAwait(false));
				}
			}

			return Pack(isGlb ? model : new MemoryStream(json.ToArray(), writable: false), name, sideFiles);
		}
		finally
		{
			if (!isReturned)
			{
				await model.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	private static MemoryStream Pack(Stream model, string name, Dictionary<string, ArraySegment<byte>> sideFiles)
	{
		try
		{
			// Neither step validates: the library validates the GLB when it loads it, as the caller's options say.
			var context = ReadContext.Create(uri => uri is not null && sideFiles.TryGetValue(uri, out var content)
				? content
				: throw new InvalidDataException(uri is null ? "a buffer has no data." : $"the file '{uri}' was not read."));
			context.Validation = ValidationMode.Skip;
			var root = context.ReadSchema2(model);

			var glb = new MemoryStream();
			root.WriteGLB(glb, new WriteSettings { Validation = ValidationMode.Skip });
			glb.Position = 0;
			return glb;
		}
		catch (Exception e) when (e is ModelException or JsonException or InvalidDataException or ArgumentException or InvalidOperationException or FormatException)
		{
			throw new InvalidDataException($"The glTF model '{name}' could not be read: {e.Message}", e);
		}
	}

	// The JSON of a model: the whole of a .gltf; of a GLB the first chunk (magic, version, length; then the chunk's length, its
	// type and its content). A GLB that is cut short gives what there is, which is then refused as JSON.
	private static async Task<(bool IsGlb, ReadOnlyMemory<byte> Json)> ReadJsonAsync(Stream model, CancellationToken cancellationToken)
	{
		var header = new byte[20];
		var length = await model.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
		if (!header.AsSpan(0, length).StartsWith("glTF"u8))
		{
			model.Position = 0;
			using var text = await AssetStreams.CopyToMemoryAsync(model, cancellationToken).ConfigureAwait(false);
			return (false, WithoutByteOrderMark(text.ToArray()));
		}

		var json = new byte[Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12)), (ulong)(model.Length - model.Position))];
		await model.ReadExactlyAsync(json, cancellationToken).ConfigureAwait(false);
		return (true, json);
	}

	private static List<string> ReadSideFileUris(ReadOnlyMemory<byte> json, string name)
	{
		var uris = new List<string>();
		try
		{
			using var document = JsonDocument.Parse(json);
			if (document.RootElement.ValueKind != JsonValueKind.Object)
			{
				throw new InvalidDataException($"The glTF model '{name}' could not be read: it is not a JSON object.");
			}

			foreach (var kind in new[] { "buffers", "images" })
			{
				if (!document.RootElement.TryGetProperty(kind, out var items) || items.ValueKind != JsonValueKind.Array)
				{
					continue;
				}

				foreach (var item in items.EnumerateArray())
				{
					if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("uri", out var uri) && uri.ValueKind == JsonValueKind.String
						&& uri.GetString() is { } text && !text.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
					{
						uris.Add(text);
					}
				}
			}
		}
		catch (JsonException e)
		{
			throw new InvalidDataException($"The glTF model '{name}' could not be read: {e.Message}", e);
		}

		return uris;
	}
}
