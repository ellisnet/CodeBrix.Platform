// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.
//
// Base interactions with the Linux framebuffer derived from https://github.com/AvaloniaUI/Avalonia

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Runtime.Skia.Native;
using Windows.ApplicationModel.Activation;
using Windows.Foundation;

namespace CodeBrix.Platform.UI.Runtime.Skia //Was previously: Uno.UI.Runtime.Skia
{
	/// <summary>
	/// The system's <c>ioctl</c>, by which the device's driver is asked and told things.
	/// </summary>
	/// <param name="fd">The open device.</param>
	/// <param name="code">What is asked for.</param>
	/// <param name="arg">What the call reads or fills.</param>
	/// <returns>-1 for an error, which is then the last P/Invoke error.</returns>
	unsafe delegate int FrameBufferIoctl(int fd, FbIoCtl code, void* arg);

	/// <summary>
	/// Linux FrameBuffer device support
	/// </summary>
	unsafe class FrameBufferDevice : IDisposable
	{
		private const string DefaultDevice = "/dev/fb0";

		private readonly string _fileName;
		private readonly FrameBufferIoctl _ioctl;

		private int _fd;
		private fb_fix_screeninfo _fixedInfo;
		private fb_var_screeninfo _screenInfo;
		private IntPtr _mappedLength;
		private IntPtr _mappedAddress;

		/// <summary>
		/// Size of the screen in pixels
		/// </summary>
		public Size ScreenSize { get; private set; }

		/// <summary>
		/// Number of bytes for an individual row
		/// </summary>
		public int RowBytes => (int)_fixedInfo.line_length;

		/// <summary>
		/// Pixel format information
		/// </summary>
		public GfxColorType PixelFormat =>
			_screenInfo.bits_per_pixel switch
			{
				// 32 bits
				//
				// Sample: (RPi 4b 64bits w/ disabled 3d acceleration)
				//		red
				//		  red.offset = 16
				//		  red.length = 8
				//		  red.msb_right = 0
				//		green
				//		  green.offset = 8
				//		  green.length = 8
				//		  green.msb_right = 0
				//		blue
				//		  blue.offset = 0
				//		  blue.length = 8
				//		  blue.msb_right = 0
				//		transp
				//		  transp.offset = 24
				//		  transp.length = 8
				//		  transp.msb_right = 0
				32 => _screenInfo.blue.offset switch
				{
					0 => GfxColorType.Bgra8888,
					16 => GfxColorType.Rgba8888,
					_ => throw new NotSupportedException($"Framebuffer configuration with blue offset of {_screenInfo.blue.offset} is not yet supported")
				},

				// 16 bits
				//
				//  Sample: (RPi 4b 64bits w/ 3d acceleration)
				//  red
				//	  red.offset = 11
				//	  red.length = 5
				//	  red.msb_right = 0
				//	green
				//	  green.offset = 5
				//	  green.length = 6
				//	  green.msb_right = 0
				//	blue
				//	  blue.offset = 0
				//	  blue.length = 5
				//	  blue.msb_right = 0
				//	transp
				//	  transp.offset = 0
				//	  transp.length = 0
				//	  transp.msb_right = 0

				16 => _screenInfo.red.offset == 11
					? GfxColorType.Rgb565
					: throw new NotSupportedException($"RGB555 is not supported by CodeBrix Platform"),

				_ => throw new NotSupportedException($"{_screenInfo.bits_per_pixel} bpp framebuffer is not supported"),
			};

		/// <summary>
		/// Screen physical size in millimeters
		/// </summary>
		public Size ScreenPhysicalDimensions
			=> new((int)_screenInfo.width, (int)_screenInfo.height);

		/// <summary>
		/// Opens the FrameBuffer device and makes it ready to be drawn on.
		/// </summary>
		/// <param name="fileName">The name of the FrameBuffer device, otherwise uses the FRAMEBUFFER environment variable</param>
		/// <param name="ioctl">How to talk to the device's driver; the system's own <c>ioctl</c> unless a test stands in for it</param>
		/// <returns>The device.</returns>
		/// <exception cref="FrameBufferDeviceException">The device is missing or cannot be used.</exception>
		public static FrameBufferDevice Open(string? fileName = null, FrameBufferIoctl? ioctl = null)
		{
			var device = new FrameBufferDevice(fileName, ioctl ?? Libc.ioctl);
			try
			{
				device.Init();
				return device;
			}
			catch
			{
				device.Dispose();
				throw;
			}
		}

		private FrameBufferDevice(string? fileName, FrameBufferIoctl ioctl)
		{
			fileName ??=
				Environment.GetEnvironmentVariable("FRAMEBUFFER")
				?? DefaultDevice;

			_fileName = fileName;
			_ioctl = ioctl;

			_fd = Libc.open(fileName, Libc.O_RDWR, 0);
			if (_fd <= 0)
			{
				throw SystemError("it could not be opened");
			}
			else
			{
				this.LogInfo()?.Info($"Successfully opened a framebuffer device at {fileName}");
			}
		}

		private void Init()
		{
			fixed (void* pScreenInfo = &_screenInfo)
			{
				if (_ioctl(_fd, FbIoCtl.FBIOGET_VSCREENINFO, pScreenInfo) == -1)
				{
					throw SystemError("it does not tell its screen information (FBIOGET_VSCREENINFO)");
				}

				Set32BitsPixelFormat();

				if (_ioctl(_fd, FbIoCtl.FBIOPUT_VSCREENINFO, pScreenInfo) == -1)
				{
					_screenInfo.transp = new fb_bitfield();
				}

#pragma warning disable CA1806 // Do not ignore method results
				_ioctl(_fd, FbIoCtl.FBIOPUT_VSCREENINFO, pScreenInfo);
#pragma warning restore CA1806 // Do not ignore method results

				if (_ioctl(_fd, FbIoCtl.FBIOGET_VSCREENINFO, pScreenInfo) == -1)
				{
					throw SystemError("it does not tell its screen information (FBIOGET_VSCREENINFO)");
				}
			}

			try
			{
				// A format that cannot be drawn must end the start, not every single frame.
				_ = PixelFormat;
			}
			catch (NotSupportedException e)
			{
				throw new FrameBufferDeviceException(_fileName, e.Message);
			}

			ScreenSize = new Size((int)_screenInfo.xres, (int)_screenInfo.yres);

			fixed (void* pFixedInfo = &_fixedInfo)
			{
				if (_ioctl(_fd, FbIoCtl.FBIOGET_FSCREENINFO, pFixedInfo) == -1)
				{
					throw SystemError("it does not tell its memory layout (FBIOGET_FSCREENINFO)");
				}
			}

			_mappedLength = new IntPtr(GetMappedLength(_fixedInfo, _screenInfo));
			if (!IsVisiblePartInMemory(_screenInfo))
			{
				throw new FrameBufferDeviceException(_fileName, $"its visible part ({_screenInfo.xres}x{_screenInfo.yres} at {_screenInfo.xoffset},{_screenInfo.yoffset}) does not fit in its lines of {_fixedInfo.line_length} bytes");
			}

			_mappedAddress = Libc.mmap(
				IntPtr.Zero,
				_mappedLength,
				Libc.PROT_READ | Libc.PROT_WRITE,
				Libc.MAP_SHARED,
				_fd,
				IntPtr.Zero);

			if (_mappedAddress == new IntPtr(-1))
			{
				_mappedAddress = IntPtr.Zero;
				throw SystemError($"{_mappedLength} bytes of its memory could not be mapped");
			}

			LogFramebufferInformation();
		}

		void Set32BitsPixelFormat()
		{
			_screenInfo.bits_per_pixel = 32;
			_screenInfo.grayscale = 0;
			_screenInfo.red = new fb_bitfield { length = 8 };
			_screenInfo.blue = new fb_bitfield { length = 8 };
			_screenInfo.green = new fb_bitfield { length = 8 };
			_screenInfo.transp = new fb_bitfield { length = 8 };
			_screenInfo.green.offset = 8;
			_screenInfo.blue.offset = 16;
			_screenInfo.transp.offset = 24;
		}

		/// <summary>
		/// How much of the device's memory to map: all of it that the visible part can be in, and never less than the visible
		/// part needs where it is now.
		/// </summary>
		/// <param name="fixedInfo">The device's memory layout</param>
		/// <param name="screenInfo">The device's screen information</param>
		/// <returns>The number of bytes, from the start of the memory.</returns>
		internal static long GetMappedLength(in fb_fix_screeninfo fixedInfo, in fb_var_screeninfo screenInfo)
			=> Math.Max(
				GetVisibleEnd(fixedInfo, screenInfo),
				Math.Min((long)screenInfo.yres_virtual * fixedInfo.line_length, fixedInfo.smem_len));

		// The end of the last line of the visible part, in bytes from the start of the memory.
		private static long GetVisibleEnd(in fb_fix_screeninfo fixedInfo, in fb_var_screeninfo screenInfo)
			=> ((long)screenInfo.yoffset + screenInfo.yres) * fixedInfo.line_length;

		// The first pixel of the visible part, in bytes from the start of the memory.
		private static long GetVisibleStart(in fb_fix_screeninfo fixedInfo, in fb_var_screeninfo screenInfo)
			=> (long)screenInfo.yoffset * fixedInfo.line_length + (long)screenInfo.xoffset * screenInfo.bits_per_pixel / 8;

		/// <summary>
		/// Copies a picture of the screen's size into the visible part of the device's memory.
		/// </summary>
		/// <param name="surface">The picture</param>
		public void Show(GfxSurface surface)
		{
			if (_fd <= 0)
			{
				throw new ObjectDisposedException("FrameBufferDevice");
			}

			UpdateVisiblePart();
			surface.ReadPixels(
				new GfxImageInfo((int)ScreenSize.Width, (int)ScreenSize.Height, PixelFormat, GfxAlphaType.Premul),
				new IntPtr(_mappedAddress + GetVisibleStart(_fixedInfo, _screenInfo)),
				RowBytes,
				0,
				0);
		}

		// The visible part can move while the application runs: a console that scrolls moves it, on a driver that can. The
		// head only follows. It stays where it was when the device gives no answer, or one outside of the mapped memory.
		private void UpdateVisiblePart()
		{
			var current = _screenInfo;
			if (_ioctl(_fd, FbIoCtl.FBIOGET_VSCREENINFO, &current) == -1)
			{
				return;
			}

			var moved = _screenInfo;
			moved.xoffset = current.xoffset;
			moved.yoffset = current.yoffset;
			if (IsVisiblePartInMemory(moved))
			{
				_screenInfo = moved;
			}
		}

		private bool IsVisiblePartInMemory(in fb_var_screeninfo screenInfo)
			=> GetVisibleEnd(_fixedInfo, screenInfo) <= _mappedLength
				&& ((long)screenInfo.xoffset + screenInfo.xres) * screenInfo.bits_per_pixel / 8 <= _fixedInfo.line_length;

		// The exception for a system call that has just failed.
		private FrameBufferDeviceException SystemError(string what)
		{
			var errno = Marshal.GetLastWin32Error();
			var reason = Marshal.PtrToStringAnsi(Libc.strerror(errno));
			return new FrameBufferDeviceException(_fileName, $"{what}: {reason}", errno);
		}

		private void Dispose(bool disposing)
		{
			if (_mappedAddress != IntPtr.Zero)
			{
#pragma warning disable CA1806 // Do not ignore method results
				Libc.munmap(_mappedAddress, _mappedLength);
#pragma warning restore CA1806 // Do not ignore method results
				_mappedAddress = IntPtr.Zero;
			}

			if (_fd == 0)
			{
				return;
			}

#pragma warning disable CA1806 // Do not ignore method results
			Libc.close(_fd);
#pragma warning restore CA1806 // Do not ignore method results
			_fd = 0;
		}

		/// <summary>
		/// Waits for the screen's refresh. Returns at once on a device that cannot wait, or may not at the moment.
		/// </summary>
		public void VSync()
		{
			if (_fd <= 0)
			{
				throw new ObjectDisposedException("FrameBufferDevice");
			}

			// The call reads the number of the screen to wait for.
			var screen = 0u;
#pragma warning disable CA1806 // Do not ignore method results
			_ioctl(_fd, FbIoCtl.FBIO_WAITFORVSYNC, &screen);
#pragma warning restore CA1806 // Do not ignore method results
		}

		public void Dispose()
		{
			Dispose(true);
			GC.SuppressFinalize(this);
		}

		~FrameBufferDevice()
		{
			Dispose(false);
		}

		private void LogFramebufferInformation()
		{
			this.LogInfo()?.Info($"Successfully initialized a framebuffer device with size {_screenInfo.xres}x{_screenInfo.yres}");
			if (this.Log().IsEnabled(LogLevel.Trace))
			{
				this.Log().Trace(
					$"""
					Framebuffer information:
						xres = {_screenInfo.xres}
						yres = {_screenInfo.yres}
						xres_virtual = {_screenInfo.xres_virtual}
						yres_virtual = {_screenInfo.yres_virtual}
						xoffset = {_screenInfo.xoffset}
						yoffset = {_screenInfo.yoffset}
						bits_per_pixel = {_screenInfo.bits_per_pixel}
						grayscale = {_screenInfo.grayscale}
						red
						  red.offset = {_screenInfo.red.offset}
						  red.length = {_screenInfo.red.length}
						  red.msb_right = {_screenInfo.red.msb_right}
						green
						  green.offset = {_screenInfo.green.offset}
						  green.length = {_screenInfo.green.length}
						  green.msb_right = {_screenInfo.green.msb_right}
						blue
						  blue.offset = {_screenInfo.blue.offset}
						  blue.length = {_screenInfo.blue.length}
						  blue.msb_right = {_screenInfo.blue.msb_right}
						transp
						  transp.offset = {_screenInfo.transp.offset}
						  transp.length = {_screenInfo.transp.length}
						  transp.msb_right = {_screenInfo.transp.msb_right}
						nonstd = {_screenInfo.nonstd}
						activate = {_screenInfo.activate}
						height = {_screenInfo.height}
						width = {_screenInfo.width}
						accel_flags = {_screenInfo.accel_flags}
						pixclock = {_screenInfo.pixclock}
						left_margin = {_screenInfo.left_margin}
						right_margin = {_screenInfo.right_margin}
						upper_margin = {_screenInfo.upper_margin}
						lower_margin = {_screenInfo.lower_margin}
						hsync_len = {_screenInfo.hsync_len}
						vsync_len = {_screenInfo.vsync_len}
						sync = {_screenInfo.sync}
						vmode = {_screenInfo.vmode}
					""");
			}
		}
	}
}
