using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace CodeBrix.Platform.UI.Graphics.Tests.Helpers;

/// <summary>The assets of the helper tests: the URIs of the files under Assets/, which are resources of this assembly and files
/// beside it.</summary>
internal static class TestAssets
{
	internal const string AssemblyName = "CodeBrix.Platform.UI.Graphics.Tests";
	internal const string Root = AssemblyName + ".Assets.";

	internal static Assembly Assembly => typeof(TestAssets).Assembly;

	/// <summary>A model with a buffer, a picture and its clips in files beside it, in folders whose names the build changes.</summary>
	internal static Uri EmbeddedPanel { get; } = Embedded("models.panel.panel.gltf");

	/// <summary>The same model as a file of the package.</summary>
	internal static Uri PackagePanel { get; } = new("ms-appx:///Assets/models/panel/panel.gltf");

	/// <summary>A .gltfjson for a model whose files are somewhere else.</summary>
	internal static Uri EmbeddedScatteredList { get; } = Embedded("models.scattered.scattered.gltfjson");

	/// <summary>A panorama of one colour, green.</summary>
	internal static Uri EmbeddedGreenSky { get; } = Embedded("pictures.green sky.png");

	/// <summary>The URI of a resource below Assets.</summary>
	/// <param name="name">Its name after the root namespace and "Assets.".</param>
	/// <returns>The URI.</returns>
	internal static Uri Embedded(string name) => new($"embedded://{AssemblyName}/(assembly).Assets.{name}");

	/// <summary>Whether a stream begins as a GLB, read from its beginning.</summary>
	/// <param name="stream">The stream.</param>
	/// <returns>True for a GLB.</returns>
	internal static bool IsGlb(Stream stream)
	{
		stream.Position = 0;
		var start = new byte[4];
		stream.ReadExactly(start);
		stream.Position = 0;
		return start.AsSpan().SequenceEqual("glTF"u8);
	}

	/// <summary>Serves package files as a platform does whose package is not a folder on disk: with streams that cannot
	/// seek.</summary>
	/// <returns>Dispose it to go back.</returns>
	internal static IDisposable ServePackageFilesWithoutSeeking()
	{
		var before = GraphicsAssets.PackageFileOpener;
		GraphicsAssets.PackageFileOpener = async (uri, token) => new ForwardOnlyStream(await before(uri, token));
		return new Undo(() => GraphicsAssets.PackageFileOpener = before);
	}

	private sealed class Undo(Action action) : IDisposable
	{
		public void Dispose() => action();
	}
}

/// <summary>A stream that can only be read forwards and does not know its length, like one over a compressed file.</summary>
internal sealed class ForwardOnlyStream(Stream inner) : Stream
{
	internal bool IsDisposed { get; private set; }

	public override bool CanRead => true;

	public override bool CanSeek => false;

	public override bool CanWrite => false;

	public override long Length => throw new NotSupportedException();

	public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

	// A few bytes at a time, as a decompressor may give them.
	public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, Math.Min(count, 3));

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		Task.FromResult(Read(buffer, offset, count));

	public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
		inner.ReadAsync(buffer[..Math.Min(buffer.Length, 3)], cancellationToken);

	public override void Flush()
	{
	}

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	protected override void Dispose(bool disposing)
	{
		IsDisposed = true;
		inner.Dispose();
		base.Dispose(disposing);
	}
}
