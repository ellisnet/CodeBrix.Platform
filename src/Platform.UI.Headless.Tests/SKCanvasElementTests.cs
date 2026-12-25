#nullable enable

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.UI.Composition.Skia;
using CodeBrix.Platform.UI.Extensions;
using CodeBrix.Platform.UI.Graphics;
using CodeBrix.Platform.UI.Helpers;
using CodeBrix.Platform.UI.Xaml.Core;
using Microsoft.UI.Xaml;
using SilverAssertions;
using Windows.Foundation;
using Xunit;

namespace CodeBrix.Platform.UI.Headless.Tests;

/// <summary>
/// <see cref="SKCanvasElement"/> with no head: what it hands its subclass to draw on, and the Graphite recorder it
/// exposes, which it reads from the head's GPU device of the element's window. The pixels it puts on a window are the
/// requirements of the UIReqs Graphics2DSK suite.
/// </summary>
public class SKCanvasElementTests
{
	static SKCanvasElementTests()
	{
		//The Application type registers the canvas visual when it is first used; no application starts here.
		RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);

		//What a head with a GPU device registers at start-up. The registry is process-wide and a type can be registered
		//once, so the builder answers from what the running test arranged.
		ApiExtensibility.Register(typeof(IHeadGraphiteDevice), owner => _devices.GetValueOrDefault(owner)!);
	}

	private static readonly Dictionary<object, FakeGraphiteDevice> _devices = new();

	//The visual gives its callback to the platform visual that derives from it only.
	private static readonly PropertyInfo _renderCallback =
		typeof(SKCanvasVisualBase).GetProperty("RenderCallback", BindingFlags.NonPublic | BindingFlags.Instance)
		?? throw new InvalidOperationException("SKCanvasVisualBase no longer has a RenderCallback.");

	public SKCanvasElementTests() => _devices.Clear();

	[Fact]
	public void When_A_Platform_Registered_The_Canvas_Visual_Then_The_Element_Is_Supported()
	{
		//Assert
		SKCanvasElement.IsSupportedOnCurrentPlatform().Should().BeTrue();
	}

	[Fact]
	public void When_The_Element_Is_Painted_Then_RenderOverride_Draws_On_The_Canvas_It_Is_Given()
	{
		//Arrange
		var element = new ProbeElement();
		using var bitmap = new SKBitmap(8, 8);
		using var canvas = new SKCanvas(bitmap);

		//Act
		Paint(element, canvas, new Size(4, 8));

		//Assert
		element.LastArea.Should().Be(new Size(4, 8));
		bitmap.GetPixel(1, 1).Should().Be(SKColors.Red);
		bitmap.GetPixel(6, 1).Alpha.Should().Be(0);
	}

	[Fact]
	public void When_The_Head_Draws_On_The_Cpu_Then_The_Recorder_Is_Null()
	{
		//Arrange
		var element = new ProbeElement();
		PutInWindow(element);

		//Act
		Paint(element);

		//Assert
		element.Paints.Should().Be(1);
		element.LastRecorder.Should().BeNull();
	}

	[Fact]
	public void When_The_Element_Is_In_No_Window_Then_The_Recorder_Is_Null()
	{
		//Arrange
		var element = new ProbeElement();

		//Act
		Paint(element);

		//Assert
		element.Paints.Should().Be(1);
		element.LastRecorder.Should().BeNull();
	}

	[Fact]
	public void When_The_Head_Has_A_Gpu_Device_Then_The_Recorder_Is_The_Heads_And_Only_While_Painting()
	{
		//Arrange
		var element = new ProbeElement();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder() };
		_devices[PutInWindow(element)] = device;

		//Act
		Paint(element);

		//Assert
		element.LastRecorder.Should().BeSameAs(device.Recorder);
		element.CurrentRecorder.Should().BeNull();
	}

	[Fact]
	public void When_The_Head_Has_A_Gpu_Device_Then_The_Context_Is_The_Heads_And_Only_While_Painting()
	{
		//Arrange
		var element = new ProbeElement();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = NewContext() };
		_devices[PutInWindow(element)] = device;

		//Act
		Paint(element);

		//Assert
		element.LastContext.Should().BeSameAs(device.GraphiteContext);
		element.CurrentContext.Should().BeNull();
	}

	[Fact]
	public void When_The_Head_Draws_On_The_Cpu_Then_The_Context_Is_Null()
	{
		//Arrange
		var element = new ProbeElement();
		PutInWindow(element);

		//Act
		Paint(element);

		//Assert
		element.Paints.Should().Be(1);
		element.LastContext.Should().BeNull();
	}

	[Fact]
	public void When_The_Device_Is_Lost_And_Recreated_Then_The_Context_Becomes_Null_And_Then_A_Different_One()
	{
		//Arrange
		var element = new ProbeElement();
		var first = NewContext();
		var second = NewContext();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = first };
		_devices[PutInWindow(element)] = device;

		//Act
		Paint(element);
		var beforeTheLoss = element.LastContext;
		device.Recorder = null;
		device.GraphiteContext = null;
		Paint(element);
		var whileLost = element.LastContext;
		device.Recorder = NewRecorder();
		device.GraphiteContext = second;
		Paint(element);
		var afterwards = element.LastContext;

		//Assert
		beforeTheLoss.Should().BeSameAs(first);
		whileLost.Should().BeNull();
		afterwards.Should().BeSameAs(second);
	}

	[Fact]
	public void When_The_Head_Registers_Its_Device_After_The_First_Paint_Then_The_Next_Paint_Sees_It()
	{
		//Arrange
		var element = new ProbeElement();
		var window = PutInWindow(element);
		Paint(element);
		var device = new FakeGraphiteDevice { Recorder = NewRecorder() };
		_devices[window] = device;

		//Act
		Paint(element);

		//Assert
		element.LastRecorder.Should().BeSameAs(device.Recorder);
	}

	[Fact]
	public void When_The_Device_Is_Lost_And_Recreated_Then_The_Recorder_Becomes_Null_And_Then_A_Different_One()
	{
		//Arrange
		var element = new ProbeElement();
		var first = NewRecorder();
		var second = NewRecorder();
		var device = new FakeGraphiteDevice { Recorder = first };
		_devices[PutInWindow(element)] = device;

		//Act
		Paint(element);
		var beforeTheLoss = element.LastRecorder;
		device.Recorder = null;
		Paint(element);
		var whileLost = element.LastRecorder;
		device.Recorder = second;
		Paint(element);
		var afterwards = element.LastRecorder;

		//Assert
		beforeTheLoss.Should().BeSameAs(first);
		whileLost.Should().BeNull();
		afterwards.Should().BeSameAs(second);
	}

	[Fact]
	public void When_The_Element_Moves_To_Another_Window_Then_The_Recorder_Is_That_Windows()
	{
		//Arrange
		var element = new ProbeElement();
		var first = new FakeGraphiteDevice { Recorder = NewRecorder() };
		var second = new FakeGraphiteDevice { Recorder = NewRecorder() };
		_devices[PutInWindow(element)] = first;
		Paint(element);
		_devices[PutInWindow(element)] = second;

		//Act
		Paint(element);

		//Assert
		element.LastRecorder.Should().BeSameAs(second.Recorder);
	}

	[Fact]
	public void When_RenderOverride_Throws_Then_The_Recorder_Is_Not_Left_Readable()
	{
		//Arrange
		var element = new ProbeElement { Failure = new InvalidOperationException("from RenderOverride") };
		_devices[PutInWindow(element)] = new FakeGraphiteDevice { Recorder = NewRecorder() };

		//Act
		var paint = () => Paint(element);

		//Assert
		paint.Should().Throw<InvalidOperationException>().WithMessage("from RenderOverride");
		element.CurrentRecorder.Should().BeNull();
	}

	[Fact]
	public void When_All_Recordings_Are_Discarded_Then_An_Unchanged_Element_Is_Painted_Again()
	{
		//Arrange: the framework paints an element once and replays the recording from then on
		var element = new ProbeElement();
		element.Visual.Size = new System.Numerics.Vector2(8, 8);
		Record(element);
		Record(element);
		var before = element.Paints;

		//Act: what a head does after it replaced a lost graphics device
		VisualSkiaPlatform.DiscardAllRecordings();
		Record(element);
		Record(element);

		//Assert
		before.Should().Be(1);
		element.Paints.Should().Be(2);
	}

	/// <summary>Records a frame whose root is the element, as a composition target does.</summary>
	private static void Record(UIElement element)
	{
		var (picture, _, _) = SkiaRenderHelper.RecordPictureAndReturnPath(8, 8, element.Visual, invertPath: false);
		CodeBrixSkiaApi.sk_refcnt_safe_unref(picture);
	}

	/// <summary>Puts the element in a window of its own: only the window's identity matters to these tests.</summary>
	private static XamlRoot PutInWindow(UIElement element)
	{
		var visualTree = (VisualTree)RuntimeHelpers.GetUninitializedObject(typeof(VisualTree));
		element.SetVisualTree(visualTree);
		return visualTree.GetOrCreateXamlRoot();
	}

	private static void Paint(ProbeElement element)
	{
		using var bitmap = new SKBitmap(8, 8);
		using var canvas = new SKCanvas(bitmap);
		Paint(element, canvas, new Size(8, 8));
	}

	/// <summary>Paints the element the way its canvas visual does: through the callback the element gave the visual.</summary>
	private static void Paint(ProbeElement element, SKCanvas canvas, Size area)
	{
		var paint = (Action<object, Size>)_renderCallback.GetValue((SKCanvasVisualBase)element.Visual)!;
		paint(canvas, area);
	}

	/// <summary>A recorder without a native one behind it: the tests compare references and never call it.</summary>
	private static SKGraphiteRecorder NewRecorder()
	{
		var recorder = (SKGraphiteRecorder)RuntimeHelpers.GetUninitializedObject(typeof(SKGraphiteRecorder));
		GC.SuppressFinalize(recorder);
		return recorder;
	}

	/// <summary>A context without a native one behind it: the tests compare references and never call it.</summary>
	private static SKGraphiteContext NewContext()
	{
		var context = (SKGraphiteContext)RuntimeHelpers.GetUninitializedObject(typeof(SKGraphiteContext));
		GC.SuppressFinalize(context);
		return context;
	}

	private sealed partial class ProbeElement : SKCanvasElement
	{
		internal Exception? Failure { get; init; }

		internal int Paints { get; private set; }

		internal Size LastArea { get; private set; }

		internal SKGraphiteRecorder? LastRecorder { get; private set; }

		internal SKGraphiteRecorder? CurrentRecorder => GraphiteRecorder;

		internal SKGraphiteContext? LastContext { get; private set; }

		internal SKGraphiteContext? CurrentContext => GraphiteContext;

		protected override void RenderOverride(SKCanvas canvas, Size area)
		{
			Paints++;
			LastArea = area;
			LastRecorder = GraphiteRecorder;
			LastContext = GraphiteContext;
			if (Failure is not null)
			{
				throw Failure;
			}

			using var paint = new SKPaint { Color = SKColors.Red };
			canvas.DrawRect(new SKRect(0, 0, (float)area.Width, (float)area.Height), paint);
		}
	}

	private sealed class FakeGraphiteDevice : IHeadGraphiteDevice
	{
		public bool IsAvailable => Recorder is not null;

		public string? UnavailableReason => IsAvailable ? null : "The device was lost.";

		public SKGraphiteContext? GraphiteContext { get; set; }

		public SKGraphiteRecorder? Recorder { get; set; }

		public Instance Instance => default;

		public Adapter Adapter => default;

		public Device Device => default;

		public Queue Queue => default;

		public BackendType Backend => BackendType.Undefined;

		public bool HasUncapturedErrorHandler => false;

		public event Action<SKGraphiteContext>? DeviceGoingAway
		{
			add { }
			remove { }
		}
	}
}
