#nullable enable

using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Headless.Tests;

/// <summary>
/// The compositor calls a few functions of the native Skia library directly. They must bind to the very library the
/// managed drawing API loaded - never to a second copy, and never depend on anything having used WebGPU, which nothing
/// in this suite does. Reflection is used for the same reason as in <see cref="DispatcherInitializer"/>.
/// </summary>
public class CompositorNativeSkiaTests
{
	[Fact]
	public void When_The_Compositor_Calls_Skia_Directly_Then_The_Calls_Work_On_Objects_Of_The_Drawing_Api()
	{
		//Arrange
		using var recorder = new GfxPictureRecorder();
		recorder.BeginRecording(new GfxRect(0, 0, 10, 10)).Clear(GfxColors.Red);

		//Act
		var picture = (IntPtr)InvokeNativeApi("sk_picture_recorder_end_recording", recorder.Handle)!;

		//Assert
		picture.Should().NotBe(IntPtr.Zero);
		InvokeNativeApi("sk_refcnt_safe_unref", picture);
	}

	[Fact]
	public void When_The_Skia_Library_Is_Resolved_Then_It_Is_The_One_The_Drawing_Api_Loaded()
	{
		//Act
		var resolved = (IntPtr)InvokeNativeApi("ResolveSkiaLibrary")!;

		//Assert
		resolved.Should().NotBe(IntPtr.Zero);
		File.Exists(CodeBrixWebGpuNative.LoadedPath).Should().BeTrue();
		NativeLibrary.Load(CodeBrixWebGpuNative.LoadedPath).Should().Be(resolved);
	}

	private static object? InvokeNativeApi(string method, params object[] arguments)
	{
		var type = Type.GetType("CodeBrix.GraphicsCore.Skia.CodeBrixSkiaApi, CodeBrix.Platform.UI.Composition", throwOnError: true)!;
		var target = type.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)
			?? throw new InvalidOperationException($"CodeBrixSkiaApi has no method {method}.");
		return target.Invoke(null, arguments);
	}
}
