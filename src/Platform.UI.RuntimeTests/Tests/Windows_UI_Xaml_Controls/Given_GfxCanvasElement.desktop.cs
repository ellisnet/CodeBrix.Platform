using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Graphics;
using CodeBrix.Platform.UI.RuntimeTests.Helpers;
using Size = Windows.Foundation.Size;
namespace CodeBrix.Platform.UI.RuntimeTests.Tests.Windows_UI_Xaml_Controls; //Was previously: Uno.UI.RuntimeTests.Tests.Windows_UI_Xaml_Controls

[TestClass]
[RunsOnUIThread]
public class Given_GfxCanvasElement
{
	[TestMethod]
	public async Task When_Clipped_Inside_ScrollViewer()
	{
		var SUT = new BlueFillGfxCanvasElement
		{
			Height = 400,
			Width = 400
		};

		var border = new Border
		{
			BorderBrush = Microsoft.UI.Colors.Green,
			Height = 400,
			Child = new ScrollViewer
			{
				VerticalAlignment = VerticalAlignment.Top,
				Height = 100,
				Background = Microsoft.UI.Colors.Red,
				Content = SUT
			}
		};

		await UITestHelper.Load(border);

		var bitmap = await UITestHelper.ScreenShot(border);

		ImageAssert.HasColorInRectangle(bitmap, new Rectangle(0, 0, 400, 300), Microsoft.UI.Colors.Blue);
		ImageAssert.DoesNotHaveColorInRectangle(bitmap, new Rectangle(0, 101, 400, 299), Microsoft.UI.Colors.Blue);
	}

	[TestMethod]
	[GitHubWorkItem("https://github.com/unoplatform/brain-products-private/issues/14")]
	public async Task When_Waiting_For_Another_Thread()
	{
		if (OperatingSystem.IsBrowser())
		{
			Assert.Inconclusive("This test on WASM throws an Uncaught ManagedError: Cannot wait on monitors on this runtime.");
		}
		var SUT = new TaskWaitingGfxCanvasElement() { Width = 400, Height = 400 };
		await UITestHelper.Load(SUT);
		await Task.Delay(3000);
		Assert.IsFalse(SUT.RenderOverrideCalledNestedly);
	}

	[TestMethod]
	[GitHubWorkItem("https://github.com/unoplatform/brain-products-private/issues/14")]
	public async Task When_Waiting_For_Another_Thread2()
	{
		if (OperatingSystem.IsBrowser())
		{
			Assert.Inconclusive("This test requires a multithreaded environment.");
		}
		var gate = new object();
		var SUT = new LockWaitingGfxCanvasElement(gate) { Width = 400, Height = 400 };
		await UITestHelper.Load(SUT);
		_ = Task.Run(() =>
		{
			while (SUT.IsLoaded)
			{
				lock (gate)
				{
					Thread.Sleep(200);
				}
				// On Android, we need this additional delay because otherwise, this thread will reacquire the lock
				// after releasing it before the UI thread has a chance to acquire the lock in
				// LockWaitingGfxCanvasElement.RenderOverride.
				Thread.Sleep(200);
			}
		});
		await Task.Delay(3000);
		Assert.IsFalse(SUT.RenderOverrideCalledNestedly);
	}

	[TestMethod]
	public async Task When_A_Subclass_Is_Named_In_Xaml()
	{
		var SUT = new GfxCanvasElement_In_Xaml();

		await UITestHelper.Load(SUT);

		Assert.AreEqual(40, SUT.NamedCanvas.ActualWidth);
		Assert.AreEqual(30, SUT.NamedCanvas.ActualHeight);
		var bitmap = await UITestHelper.ScreenShot(SUT.NamedCanvas);
		ImageAssert.HasColorInRectangle(bitmap, new Rectangle(0, 0, 40, 30), Microsoft.UI.Colors.Blue);
	}

	private class BlueFillGfxCanvasElement : GfxCanvasElement
	{
		protected override void RenderOverride(GfxCanvas canvas, Size area)
		{
			canvas.DrawRect(new GfxRect(0, 0, (float)area.Width, (float)area.Height), new GfxPaint { Color = GfxColors.Blue });
		}
	}

	public class TaskWaitingGfxCanvasElement : GfxCanvasElement
	{
		private bool _insideRenderOverride;
		public bool RenderOverrideCalledNestedly { get; private set; }
		protected override void RenderOverride(GfxCanvas canvas, Size area)
		{
			Invalidate(); // We need to invalidate before the Task.Wait() call
			RenderOverrideCalledNestedly |= _insideRenderOverride;
			_insideRenderOverride = true;
			var tcs = new TaskCompletionSource();
			_ = Task.Run(async () =>
			{
				await Task.Delay(20);
				tcs.SetResult();
			});
			tcs.Task.Wait();
			_insideRenderOverride = false;
		}
	}

	public class LockWaitingGfxCanvasElement(object gate) : GfxCanvasElement
	{
		private bool _insideRenderOverride;
		public bool RenderOverrideCalledNestedly { get; private set; }
		protected override void RenderOverride(GfxCanvas canvas, Size area)
		{
			Invalidate(); // We need to invalidate before the lock statement
			RenderOverrideCalledNestedly |= _insideRenderOverride;
			_insideRenderOverride = true;
			Monitor.Enter(gate);
			Monitor.Exit(gate);
			_insideRenderOverride = false;
		}
	}
}
