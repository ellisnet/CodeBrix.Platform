#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.UI.Composition.Desktop;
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
/// <see cref="GfxCanvasElement"/> with no head: what it hands its subclass to draw on, and the Graphite recorder it
/// exposes, which it reads from the head's GPU device of the element's window, and the call before that device goes away.
/// The pixels it puts on a window are the requirements of the Graphics.Canvas UIReqs pair.
/// </summary>
public class GfxCanvasElementTests
{
	static GfxCanvasElementTests()
	{
		//The Application type registers the canvas visual when it is first used; no application starts here.
		RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);

		//What a head with a GPU device registers at start-up. The registry is process-wide and a type can be registered
		//once, so the builder answers from what the running test arranged.
		ApiExtensibility.Register(typeof(IHeadGraphiteDevice), owner =>
		{
			_asked.Add(owner);
			return _devices.GetValueOrDefault(owner)!;
		});
	}

	private static readonly Dictionary<object, FakeGraphiteDevice> _devices = new();

	//The windows whose device was asked for.
	private static readonly HashSet<object> _asked = new();

	//The visual gives its callback to the platform visual that derives from it only.
	private static readonly PropertyInfo _renderCallback =
		typeof(GfxCanvasVisualBase).GetProperty("RenderCallback", BindingFlags.NonPublic | BindingFlags.Instance)
		?? throw new InvalidOperationException("GfxCanvasVisualBase no longer has a RenderCallback.");

	public GfxCanvasElementTests() => _devices.Clear();

	[Fact]
	public void When_The_Framework_Is_Loaded_Then_The_Element_And_The_Device_Seam_Are_In_Their_Own_Core_Assembly_Only()
	{
		//Arrange
		var desktopHalf = typeof(CodeBrix.Platform.UI.Desktop.DesktopPlatformBootstrap).Assembly;

		//Assert
		typeof(GfxCanvasElement).Assembly.GetName().Name.Should().Be("CodeBrix.Platform.UI.Graphics.Core");
		typeof(IHeadGraphiteDevice).Assembly.Should().BeSameAs(typeof(GfxCanvasElement).Assembly);
		desktopHalf.GetName().Name.Should().Be("CodeBrix.Platform.UI");
		desktopHalf.GetType(typeof(GfxCanvasElement).FullName!).Should().BeNull();
		desktopHalf.GetType(typeof(IHeadGraphiteDevice).FullName!).Should().BeNull();
	}

	[Fact]
	public void When_A_Platform_Registered_The_Canvas_Visual_Then_The_Element_Is_Supported()
	{
		//Assert
		GfxCanvasElement.IsSupportedOnCurrentPlatform().Should().BeTrue();
	}

	[Fact]
	public void When_The_Element_Is_Painted_Then_RenderOverride_Draws_On_The_Canvas_It_Is_Given()
	{
		//Arrange
		var element = new ProbeElement();
		using var bitmap = new GfxBitmap(8, 8);
		using var canvas = new GfxCanvas(bitmap);

		//Act
		Paint(element, canvas, new Size(4, 8));

		//Assert
		element.LastArea.Should().Be(new Size(4, 8));
		bitmap.GetPixel(1, 1).Should().Be(GfxColors.Red);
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
	public void When_The_Head_Has_A_Gpu_Device_Then_The_WebGpu_Device_Is_The_Heads_And_Only_While_Painting()
	{
		//Arrange
		var element = new ProbeElement();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder() };
		_devices[PutInWindow(element)] = device;

		//Act
		Paint(element);

		//Assert
		ReferenceEquals(element.LastDevice, device).Should().BeTrue();
		(element.CurrentDevice is null).Should().BeTrue();
	}

	[Fact]
	public void When_The_Head_Draws_On_The_Cpu_Then_The_WebGpu_Device_Is_Null()
	{
		//Arrange
		var element = new ProbeElement();
		PutInWindow(element);

		//Act
		Paint(element);

		//Assert
		element.Paints.Should().Be(1);
		(element.LastDevice is null).Should().BeTrue();
	}

	[Fact]
	public void When_The_Device_Is_Lost_Then_The_WebGpu_Device_Is_Null_Until_There_Is_A_New_One()
	{
		//Arrange
		var element = new ProbeElement();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder() };
		_devices[PutInWindow(element)] = device;

		//Act
		device.Recorder = null;
		Paint(element);
		var whileLost = element.LastDevice;
		device.Recorder = NewRecorder();
		Paint(element);

		//Assert
		(whileLost is null).Should().BeTrue();
		ReferenceEquals(element.LastDevice, device).Should().BeTrue();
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
		VisualDesktopPlatform.DiscardAllRecordings();
		Record(element);
		Record(element);

		//Assert
		before.Should().Be(1);
		element.Paints.Should().Be(2);
	}

	[Fact]
	public void When_The_Device_Goes_Then_The_Loaded_Element_Is_Called_With_Its_Context()
	{
		//Arrange
		var element = new NoticeElement();
		var context = NewContext();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = context };
		_devices[PutInWindow(element)] = device;
		element.RaiseLoaded();

		//Act
		device.AnnounceGoingAway(context);

		//Assert
		element.GoneContexts.Count.Should().Be(1);
		ReferenceEquals(element.GoneContexts[0], context).Should().BeTrue();
	}

	[Fact]
	public void When_An_Element_Painted_Before_It_Was_Loaded_Then_It_Is_Called_Once()
	{
		//Arrange
		var element = new NoticeElement();
		var context = NewContext();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = context };
		_devices[PutInWindow(element)] = device;
		Paint(element);
		element.RaiseLoaded();
		Paint(element);

		//Act
		device.AnnounceGoingAway(context);

		//Assert
		element.GoneContexts.Count.Should().Be(1);
	}

	[Fact]
	public void When_The_Device_Of_Another_Window_Goes_Then_The_Element_Is_Not_Called()
	{
		//Arrange
		var element = new NoticeElement();
		var own = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = NewContext() };
		_devices[PutInWindow(element)] = own;
		var other = new NoticeElement();
		var others = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = NewContext() };
		_devices[PutInWindow(other)] = others;
		element.RaiseLoaded();
		other.RaiseLoaded();

		//Act
		others.AnnounceGoingAway(others.GraphiteContext!);

		//Assert
		element.GoneContexts.Count.Should().Be(0);
		other.GoneContexts.Count.Should().Be(1);
	}

	[Fact]
	public void When_The_Element_Was_Unloaded_Then_It_Is_Not_Called_And_The_Device_Does_Not_Keep_It()
	{
		//Arrange
		var element = new NoticeElement();
		var context = NewContext();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = context };
		_devices[PutInWindow(element)] = device;
		element.RaiseLoaded();
		var whileLoaded = device.Listeners;
		element.OnElementUnloaded();

		//Act: a paint of an element that is on its way out does not bring the notice back
		Paint(element);
		device.AnnounceGoingAway(context);

		//Assert
		whileLoaded.Should().Be(1);
		device.Listeners.Should().Be(0);
		element.GoneContexts.Count.Should().Be(0);
	}

	[Fact]
	public void When_An_Element_Is_Unloaded_By_Another_Ones_Override_Then_It_Is_Not_Called_Any_More()
	{
		//Arrange
		var second = new NoticeElement();
		var first = new NoticeElement { OnGoingAway = second.OnElementUnloaded };
		var context = NewContext();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = context };
		_devices[PutInWindow(first)] = device;
		_devices[PutInWindow(second)] = device;
		first.RaiseLoaded();
		second.RaiseLoaded();

		//Act
		device.AnnounceGoingAway(context);

		//Assert
		first.GoneContexts.Count.Should().Be(1);
		second.GoneContexts.Count.Should().Be(0);
	}

	[Fact]
	public void When_The_Element_Is_Loaded_Again_Without_A_Paint_Then_It_Is_Called_Again()
	{
		//Arrange
		var element = new NoticeElement();
		var context = NewContext();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = context };
		_devices[PutInWindow(element)] = device;
		element.RaiseLoaded();
		element.OnElementUnloaded();
		element.RaiseLoaded();

		//Act
		device.AnnounceGoingAway(context);

		//Assert
		device.Listeners.Should().Be(1);
		element.GoneContexts.Count.Should().Be(1);
	}

	[Fact]
	public void When_The_Element_Moved_To_Another_Window_Then_Only_That_Windows_Device_Counts()
	{
		//Arrange
		var element = new NoticeElement();
		var first = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = NewContext() };
		var second = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = NewContext() };
		_devices[PutInWindow(element)] = first;
		element.RaiseLoaded();
		Paint(element);
		element.OnElementUnloaded();
		_devices[PutInWindow(element)] = second;
		element.RaiseLoaded();

		//Act
		first.AnnounceGoingAway(first.GraphiteContext!);
		second.AnnounceGoingAway(second.GraphiteContext!);

		//Assert
		first.Listeners.Should().Be(0);
		element.GoneContexts.Count.Should().Be(1);
		ReferenceEquals(element.GoneContexts[0], second.GraphiteContext).Should().BeTrue();
	}

	[Fact]
	public void When_The_Head_Registers_Its_Device_After_The_Element_Was_Loaded_Then_The_Paint_That_Uses_It_Is_Enough()
	{
		//Arrange
		var element = new NoticeElement();
		var window = PutInWindow(element);
		element.RaiseLoaded();
		var context = NewContext();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = context };
		_devices[window] = device;
		Paint(element);

		//Act
		device.AnnounceGoingAway(context);

		//Assert
		element.GoneContexts.Count.Should().Be(1);
	}

	[Fact]
	public void When_The_Head_Draws_On_The_Cpu_Then_A_Loaded_Element_Is_Painted_And_Not_Called()
	{
		//Arrange
		var element = new NoticeElement();
		PutInWindow(element);

		//Act
		element.RaiseLoaded();
		Paint(element);
		element.OnElementUnloaded();

		//Assert
		element.Paints.Should().Be(1);
		element.GoneContexts.Count.Should().Be(0);
	}

	[Fact]
	public void When_The_Platform_Registers_No_Device_At_All_Then_The_Element_Draws_With_Neither_Object_And_Is_Not_Called()
	{
		//Arrange
		var element = new NoticeElement();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = NewContext() };
		_devices[PutInWindow(element)] = device;
		using var bitmap = new GfxBitmap(8, 8);
		using var canvas = new GfxCanvas(bitmap);
		var wasRegistered = true;

		//Act: a device exists, but nothing on this platform hands it out
		WithNoDeviceRegistered(() =>
		{
			wasRegistered = ApiExtensibility.IsRegistered<IHeadGraphiteDevice>();
			element.RaiseLoaded();
			Paint(element, canvas, new Size(8, 8));
			device.AnnounceGoingAway(device.GraphiteContext!);
			element.OnElementUnloaded();
		});

		//Assert
		wasRegistered.Should().BeFalse();
		element.Paints.Should().Be(1);
		bitmap.GetPixel(1, 1).Should().Be(GfxColors.Red);
		(element.LastRecorder is null).Should().BeTrue();
		(element.LastContext is null).Should().BeTrue();
		device.Listeners.Should().Be(0);
		element.GoneContexts.Count.Should().Be(0);
	}

	/// <summary>The names of the assemblies on other platforms that host the element. The runtime checks an
	/// InternalsVisibleTo grant by the assembly's name, so an assembly made here under that name has the access the real
	/// one will have.</summary>
	[Theory]
	[InlineData("CodeBrix.Android.UI.Canvas")]
	[InlineData("CodeBrix.Mobile.UI.Canvas")]
	[InlineData("CodeBrix.Android.UI.Graphics")]
	[InlineData("CodeBrix.Mobile.UI.Graphics")]
	public void When_A_Granted_Platform_Assembly_Registers_The_Device_Seam_Then_A_Window_Gets_Its_Device(string assemblyName)
	{
		//Arrange
		var window = PutInWindow(new ProbeElement());
		var wasRegistered = true;
		IHeadGraphiteDevice? device = null;

		//Act
		WithNoDeviceRegistered(() =>
		{
			wasRegistered = ApiExtensibility.IsRegistered<IHeadGraphiteDevice>();
			EmitDeviceProvider(assemblyName).Invoke(null, null);
			ApiExtensibility.CreateInstance(window, out device);
		});

		//Assert
		wasRegistered.Should().BeFalse();
		(device is null).Should().BeFalse();
		device!.GetType().Assembly.GetName().Name.Should().Be(assemblyName);
		device.IsAvailable.Should().BeFalse();
	}

	[Fact]
	public void When_An_Assembly_Without_A_Grant_Implements_The_Device_Seam_Then_The_Runtime_Refuses_It()
	{
		//Act
		var emit = () => EmitDeviceProvider("CodeBrix.Android.UI.CanvasWithoutAGrant");

		//Assert
		emit.Should().Throw<TypeLoadException>();
	}

	[Fact]
	public void When_The_Element_Does_Not_Override_The_Member_Then_It_Neither_Asks_For_The_Device_Nor_Listens()
	{
		//Arrange
		var element = new ProbeElement();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = NewContext() };
		var window = PutInWindow(element);
		_devices[window] = device;
		_asked.Clear();

		//Act
		element.RaiseLoaded();
		var askedWhenLoaded = _asked.Contains(window);
		Paint(element);

		//Assert
		askedWhenLoaded.Should().BeFalse();
		ReferenceEquals(element.LastContext, device.GraphiteContext).Should().BeTrue();
		device.Listeners.Should().Be(0);
	}

	[Fact]
	public void When_The_Device_Goes_Then_The_Element_Does_Not_Hand_Out_Its_Objects_Any_More()
	{
		//Arrange
		var element = new NoticeElement();
		var context = NewContext();
		var device = new FakeGraphiteDevice { Recorder = NewRecorder(), GraphiteContext = context };
		_devices[PutInWindow(element)] = device;
		element.RaiseLoaded();
		Paint(element);
		var before = element.LastContext;
		GfxGpuContext? contextDuring = context;
		GfxGpuRecorder? recorderDuring = device.Recorder;
		element.OnGoingAway = () => (contextDuring, recorderDuring) = (element.CurrentContext, element.CurrentRecorder);

		//Act: the head disposes the device right after the announcement, so it hands out nothing any more
		device.AnnounceGoingAway(context);
		(device.Recorder, device.GraphiteContext) = (null, null);
		Paint(element);

		//Assert
		ReferenceEquals(before, context).Should().BeTrue();
		(contextDuring is null).Should().BeTrue();
		(recorderDuring is null).Should().BeTrue();
		(element.LastContext is null).Should().BeTrue();
		(element.LastRecorder is null).Should().BeTrue();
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

	/// <summary>Runs <paramref name="act"/> as on a platform whose heads register no GPU device. There is no public way to take
	/// a registration back, so this takes the one of this class out of the registry and puts it in again.</summary>
	private static void WithNoDeviceRegistered(Action act)
	{
		var gate = Registry("_gate");
		var registrations = (Dictionary<Type, Func<object, object>>)Registry("_registrations");
		Func<object, object> builder;
		lock (gate)
		{
			builder = registrations[typeof(IHeadGraphiteDevice)];
			registrations.Remove(typeof(IHeadGraphiteDevice));
		}

		try
		{
			act();
		}
		finally
		{
			lock (gate)
			{
				//The test may have registered one of its own meanwhile.
				registrations[typeof(IHeadGraphiteDevice)] = builder;
			}
		}

		static object Registry(string field) =>
			typeof(ApiExtensibility).GetField(field, BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
			?? throw new InvalidOperationException($"ApiExtensibility no longer has a {field}.");
	}

	/// <summary>
	/// Makes an assembly of the given name with a device that is never available, and returns its method that registers the
	/// device seam the way a head does at start-up. All of it, the interface's implementation and the registration, is
	/// that assembly's own code.
	/// </summary>
	private static MethodInfo EmitDeviceProvider(string assemblyName)
	{
		var seam = typeof(IHeadGraphiteDevice);
		var module = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(assemblyName), AssemblyBuilderAccess.Run).DefineDynamicModule(assemblyName);
		var type = module.DefineType("CanvasDevice", TypeAttributes.Public | TypeAttributes.Sealed, typeof(object), new[] { seam });
		var constructor = type.DefineDefaultConstructor(MethodAttributes.Public);

		foreach (var member in seam.GetInterfaces().Append(seam).SelectMany(i => i.GetMethods()))
		{
			var method = type.DefineMethod(member.Name, MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig | MethodAttributes.NewSlot,
				member.ReturnType, member.GetParameters().Select(p => p.ParameterType).ToArray());
			var body = method.GetILGenerator();
			if (member.ReturnType != typeof(void))
			{
				body.Emit(OpCodes.Ldloc, body.DeclareLocal(member.ReturnType));
			}

			body.Emit(OpCodes.Ret);
		}

		//static object Create(object owner) => new CanvasDevice();
		var create = type.DefineMethod("Create", MethodAttributes.Private | MethodAttributes.Static, typeof(object), new[] { typeof(object) });
		var createBody = create.GetILGenerator();
		createBody.Emit(OpCodes.Newobj, constructor);
		createBody.Emit(OpCodes.Ret);

		//public static void Register() => ApiExtensibility.Register(typeof(IHeadGraphiteDevice), Create);
		var register = type.DefineMethod("Register", MethodAttributes.Public | MethodAttributes.Static, typeof(void), Type.EmptyTypes);
		var registerBody = register.GetILGenerator();
		registerBody.Emit(OpCodes.Ldtoken, seam);
		registerBody.Emit(OpCodes.Call, typeof(Type).GetMethod(nameof(Type.GetTypeFromHandle))!);
		registerBody.Emit(OpCodes.Ldnull);
		registerBody.Emit(OpCodes.Ldftn, create);
		registerBody.Emit(OpCodes.Newobj, typeof(Func<object, object>).GetConstructor(new[] { typeof(object), typeof(IntPtr) })!);
		registerBody.Emit(OpCodes.Call, typeof(ApiExtensibility).GetMethod(nameof(ApiExtensibility.Register), new[] { typeof(Type), typeof(Func<object, object>) })!);
		registerBody.Emit(OpCodes.Ret);

		return type.CreateType().GetMethod("Register")!;
	}

	private static void Paint(ProbeElement element)
	{
		using var bitmap = new GfxBitmap(8, 8);
		using var canvas = new GfxCanvas(bitmap);
		Paint(element, canvas, new Size(8, 8));
	}

	/// <summary>Paints the element the way its canvas visual does: through the callback the element gave the visual.</summary>
	private static void Paint(ProbeElement element, GfxCanvas canvas, Size area)
	{
		var paint = (Action<object, Size>)_renderCallback.GetValue((GfxCanvasVisualBase)element.Visual)!;
		paint(canvas, area);
	}

	/// <summary>A recorder without a native one behind it: the tests compare references and never call it.</summary>
	private static GfxGpuRecorder NewRecorder()
	{
		var recorder = (GfxGpuRecorder)RuntimeHelpers.GetUninitializedObject(typeof(GfxGpuRecorder));
		GC.SuppressFinalize(recorder);
		return recorder;
	}

	/// <summary>A context without a native one behind it: the tests compare references and never call it.</summary>
	private static GfxGpuContext NewContext()
	{
		var context = (GfxGpuContext)RuntimeHelpers.GetUninitializedObject(typeof(GfxGpuContext));
		GC.SuppressFinalize(context);
		return context;
	}

	private partial class ProbeElement : GfxCanvasElement
	{
		internal Exception? Failure { get; init; }

		internal int Paints { get; private set; }

		internal Size LastArea { get; private set; }

		internal GfxGpuRecorder? LastRecorder { get; private set; }

		internal GfxGpuRecorder? CurrentRecorder => GraphiteRecorder;

		internal GfxGpuContext? LastContext { get; private set; }

		internal GfxGpuContext? CurrentContext => GraphiteContext;

		internal IWebGpuDeviceSource? LastDevice { get; private set; }

		internal IWebGpuDeviceSource? CurrentDevice => GraphicsDevice;

		protected override void RenderOverride(GfxCanvas canvas, Size area)
		{
			Paints++;
			LastArea = area;
			LastRecorder = GraphiteRecorder;
			LastContext = GraphiteContext;
			LastDevice = GraphicsDevice;
			if (Failure is not null)
			{
				throw Failure;
			}

			using var paint = new GfxPaint { Color = GfxColors.Red };
			canvas.DrawRect(new GfxRect(0, 0, (float)area.Width, (float)area.Height), paint);
		}
	}

	/// <summary>An element that wants to know. The tests on it compare references and counts only: an assertion that fails
	/// describes the object it was given, and the contexts here have nothing native behind them to describe.</summary>
	private sealed partial class NoticeElement : ProbeElement
	{
		internal List<GfxGpuContext> GoneContexts { get; } = new();

		internal Action? OnGoingAway { get; set; }

		protected override void OnGraphiteContextGoingAway(GfxGpuContext context)
		{
			GoneContexts.Add(context);
			OnGoingAway?.Invoke();
		}
	}

	private sealed class FakeGraphiteDevice : IHeadGraphiteDevice
	{
		public bool IsAvailable => Recorder is not null;

		public string? UnavailableReason => IsAvailable ? null : "The device was lost.";

		public GfxGpuContext? GraphiteContext { get; set; }

		public GfxGpuRecorder? Recorder { get; set; }

		public Instance Instance => default;

		public Adapter Adapter => default;

		public Device Device => default;

		public Queue Queue => default;

		public BackendType Backend => BackendType.Undefined;

		public bool HasUncapturedErrorHandler => false;

		public event Action<GfxGpuContext>? DeviceGoingAway;

		internal int Listeners => DeviceGoingAway?.GetInvocationList().Length ?? 0;

		internal void AnnounceGoingAway(GfxGpuContext context) => DeviceGoingAway?.Invoke(context);
	}
}
