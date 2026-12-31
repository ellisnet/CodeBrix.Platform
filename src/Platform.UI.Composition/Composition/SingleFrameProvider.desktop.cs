#nullable enable

using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Threading;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;

namespace Microsoft.UI.Composition;

internal sealed class SingleFrameProvider : IFrameProvider
{
	private readonly GfxImage _image;
	private readonly int _bytes;
	private bool _disposed;
	private readonly object _lock = new();

	public SingleFrameProvider(GfxImage image)
	{
		_image = image;
		_bytes = _image.Info.BytesSize;
		// https://github.com/unoplatform/uno/issues/20285
		GC.AddMemoryPressure(_bytes);
	}

	public GfxImage? CurrentImage => _image;

	public void Dispose()
	{
		lock (_lock)
		{
			if (!_disposed)
			{
				_disposed = true;
				_image.Dispose();
				GC.RemoveMemoryPressure(_bytes);
			}
		}
	}
}
