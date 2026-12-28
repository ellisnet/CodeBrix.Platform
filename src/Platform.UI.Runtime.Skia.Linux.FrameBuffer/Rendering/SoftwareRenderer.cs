using System;
using System.Threading;
using Windows.Foundation;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Platform.UI.Runtime.Skia.Linux.FrameBuffer.UI;

namespace CodeBrix.Platform.UI.Runtime.Skia //Was previously: Uno.UI.Runtime.Skia
{
	internal class SoftwareRenderer : FrameBufferRenderer
	{
		private FrameBufferDevice _fbDev;
		private readonly AutoResetEvent _renderInvalidationEvent = new(false);

		public SoftwareRenderer(IXamlRootHost host, FrameBufferDevice device, MouseIndicatorOptions mouseIndicatorOptions) : base(host, mouseIndicatorOptions)
		{
			_fbDev = device;
			FrameBufferWindowWrapper.Instance.SetSize(new Size(_fbDev.ScreenSize.Width, _fbDev.ScreenSize.Height));

			new Thread(_ =>
			{
				while (true)
				{
					try
					{
						_renderInvalidationEvent.WaitOne();
						Render();
						_fbDev.VSync();
						if (_surface is not null)
						{
							_fbDev.Show(_surface);
						}
					}
					catch (Exception ex)
					{
						this.LogError()?.Error("Error during software rendering", ex);
					}
				}
			})
			{
				IsBackground = true,
				Name = "FrameBuffer software rendering thread"
			}.Start();
		}

		public override void InvalidateRender() => _renderInvalidationEvent.Set();

		protected override GfxSurface UpdateSize(int width, int height)
			=> GfxSurface.Create(new GfxImageInfo(width, height, _fbDev.PixelFormat, GfxAlphaType.Premul));
	}
}
