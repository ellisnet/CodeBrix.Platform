using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Imaging;
using CodeBrix.Imaging.Drawing;
using CodeBrix.Platform.UI.Core.UIReqs.Canvas;
using CodeBrix.Platform.UI.Core.UIReqs.Hosting;
using CodeBrix.Platform.UI.Core.UIReqs.Support;
using CodeBrix.Platform.UI.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Reqnroll;
using SilverAssertions;
using Color = CodeBrix.Imaging.Color;
using DeviceRenderPath = CodeBrix.GraphicsCore.WebGpu.Native.WebGpuRenderPath;

namespace CodeBrix.Platform.UI.AddIn.Graphics.WebGpu.UIReqs.Steps;

/// <summary>
/// The vocabulary of the Graphics add-in's two elements, <see cref="ModelView"/> and <see cref="DrawingView"/>: a page written
/// in XAML, what the elements show, a finger dragged across them, and a drawing's time.
/// </summary>
/// <param name="scenarioContext">The current scenario.</param>
[Binding]
public sealed class GraphicsHelperSteps(ScenarioContext scenarioContext)
{
	private const int DragSteps = 10;

	private static readonly string[] ViewNames = { "view", "model" };

	private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

	private readonly List<DrawingSession> _sessions = new();

	/// <summary>Disposes the drawings of the scenario; the page was emptied before.</summary>
	[AfterScenario(Order = 200)]
	public void Dispose_the_drawings()
	{
		foreach (var session in _sessions)
		{
			session.Dispose();
		}
	}

	// ------------------------------------------------------------ the page

	/// <summary>Shows a page that is written in XAML. Its views use the software adapter, as every view here.</summary>
	/// <param name="xaml">The page.</param>
	/// <returns>A task that completes once the page is laid out.</returns>
	[Given("the application shows this page:")]
	public async Task Given_the_application_shows_this_page(string xaml)
	{
		UIElement page = null!;
		await TestTargetFixture.RunOnUIThreadAsync(() =>
		{
			page = (UIElement)XamlReader.Load(xaml);
			foreach (var name in ViewNames)
			{
				var element = ((FrameworkElement)page).Name == name ? page : ((FrameworkElement)page).FindName(name);
				var view = element switch { ModelView model => Prepare(model), WebGpuRenderView renderView => renderView, _ => null };
				if (view is not null)
				{
					view.DeviceOptions = new WebGpuDeviceOptions { RenderPath = DeviceRenderPath.Cpu };
				}
			}
		}).ConfigureAwait(false);
		await TestTargetFixture.SetContentAsync(page).ConfigureAwait(false);
		await TestTargetFixture.WaitForIdleAsync().ConfigureAwait(false);

		static WebGpuRenderView Prepare(ModelView model)
		{
			model.ModelLoaded += (_, _) => EventRecorder.Record(model.Name, nameof(ModelView.ModelLoaded));
			model.ModelFailed += (_, e) => EventRecorder.Record(model.Name, $"{nameof(ModelView.ModelFailed)}: {e.Error.Message}");
			return model.RenderView;
		}
	}

	/// <summary>Gives a ModelView the panel as its source, and nothing else: it shows over its clear colour.</summary>
	/// <param name="name">The Gherkin name of the element.</param>
	/// <returns>A task that completes when it is set.</returns>
	[Given("{string} shows the panel")]
	public async Task Given_shows_the_panel(string name)
	{
		var view = Resolve<ModelView>(name);
		await TestTargetFixture.RunOnUIThreadAsync(() =>
			view.Source = new Uri($"embedded://{typeof(GraphicsHelperSteps).Assembly.GetName().Name}/(assembly).Assets.models.panel.panel.gltf")).ConfigureAwait(false);
	}

	/// <summary>Gives a DrawingView a drawing: a square that is red on its left half until second 1, and lime from then on, with a
	/// layer that takes white strokes.</summary>
	/// <param name="name">The Gherkin name of the element.</param>
	/// <returns>A task that completes when it is shown.</returns>
	[Given("{string} shows a drawing that is red on its left half")]
	public async Task Given_shows_a_drawing(string name)
	{
		var view = Resolve<DrawingView>(name);
		await TestTargetFixture.RunOnUIThreadAsync(() =>
		{
			var session = new DrawingSession(new DrawingSessionOptions { CalibrationSize = new Size(100, 100), LayerOpacity = 255, ActiveStrokeOpacity = 255, StrokeWidth = 10 });
			_sessions.Add(session);
			session.AddLayer("shapes", Color.White);
			session.DrawRectangle(0, 0, 50, 100, color: Color.FromRgb(255, 0, 0), filled: true).EndTime = 1;
			session.DrawRectangle(0, 0, 50, 100, color: Color.FromRgb(0, 255, 0), filled: true).StartTime = 1;
			view.Session = session;
		}).ConfigureAwait(false);
		await TestTargetFixture.WaitForIdleAsync().ConfigureAwait(false);
	}

	/// <summary>Makes the ModelView ask for a kind of device this platform does not have.</summary>
	/// <param name="name">The Gherkin name of the element.</param>
	/// <returns>A task that completes when it is set.</returns>
	[Given("{string} finds no GPU device")]
	public Task Given_finds_no_GPU_device(string name)
	{
		var view = Resolve<ModelView>(name);
		return TestTargetFixture.RunOnUIThreadAsync(() => view.RenderView.DeviceOptions = new WebGpuDeviceOptions { Backends = InstanceBackend.Metal });
	}

	/// <summary>Takes an element out of the panel it is in, and puts it back.</summary>
	/// <param name="name">The Gherkin name of the element.</param>
	/// <returns>A task that completes once the UI thread is idle again.</returns>
	[When("{string} leaves its page and returns")]
	public async Task When_leaves_its_page_and_returns(string name)
	{
		var view = Resolve<ModelView>(name);
		Panel parent = null!;
		var loaded = true;
		await TestTargetFixture.RunOnUIThreadAsync(() =>
		{
			parent = (Panel)VisualTreeHelper.GetParent(view);
			parent.Children.Remove(view);
		}).ConfigureAwait(false);
		await TestTargetFixture.WaitForIdleAsync().ConfigureAwait(false);
		await TestTargetFixture.RunOnUIThreadAsync(() =>
		{
			loaded = view.IsModelLoaded;
			parent.Children.Add(view);
		}).ConfigureAwait(false);
		await TestTargetFixture.WaitForIdleAsync().ConfigureAwait(false);
		loaded.Should().BeFalse("a view that left its page has no device, so no model");
	}

	// ------------------------------------------------------------ the pointer

	/// <summary>Drags one finger across an element, from its centre.</summary>
	/// <param name="right">How many device pixels to the right.</param>
	/// <param name="up">How many device pixels up.</param>
	/// <param name="name">The Gherkin name of the element.</param>
	/// <returns>A task that completes once the finger is lifted and the UI thread is idle.</returns>
	[When("a finger is dragged {int} pixels to the right and {int} up across {string}")]
	public async Task When_a_finger_is_dragged(int right, int up, string name)
	{
		var element = ElementRegistry.Resolve(name);
		scenarioContext["yaw"] = element is ModelView model ? await ReadAsync(() => model.Scene.Orbit.Orbit.Yaw).ConfigureAwait(false) : 0f;
		var (x, y) = (await DeviceRect.OfAsync(element).ConfigureAwait(false)).Center;
		TestTargetFixture.Session.TouchPress(Finger.PointerId, x, y);
		await TestTargetFixture.WaitForIdleAsync().ConfigureAwait(false);
		for (var step = 1; step <= DragSteps; step++)
		{
			TestTargetFixture.Session.TouchMove(Finger.PointerId, x + right * step / DragSteps, y - up * step / DragSteps);
			await TestTargetFixture.WaitForIdleAsync().ConfigureAwait(false);
		}

		TestTargetFixture.Session.TouchRelease(Finger.PointerId, x + right, y - up);
		await TestTargetFixture.WaitForIdleAsync().ConfigureAwait(false);
	}

	/// <summary>Asserts that the drag to the right turned the camera the way that moves the model right.</summary>
	/// <param name="name">The Gherkin name of the element.</param>
	/// <returns>A task that completes when the assertion has been made.</returns>
	[Then("the camera of {string} has turned")]
	public async Task Then_the_camera_of_has_turned(string name)
	{
		var view = Resolve<ModelView>(name);
		var yaw = await ReadAsync(() => view.Scene.Orbit.Orbit.Yaw).ConfigureAwait(false);
		yaw.Should().BeLessThan((float)scenarioContext["yaw"] - 0.2f);
		(await ReadAsync(() => view.Scene.Orbit.PressedPointerCount).ConfigureAwait(false)).Should().Be(0);
	}

	/// <summary>Asserts how many strokes were drawn, beside the two shapes the drawing has.</summary>
	/// <param name="name">The Gherkin name of the element.</param>
	/// <param name="count">How many.</param>
	/// <returns>A task that completes when the assertion has been made.</returns>
	[Then("the drawing of {string} has {int} stroke(s)")]
	public async Task Then_the_drawing_of_has_strokes(string name, int count)
	{
		var view = Resolve<DrawingView>(name);
		(await ReadAsync(() => view.Session.Layers.Sum(layer => layer.GetStrokes().Length)).ConfigureAwait(false)).Should().Be(count);
	}

	// ------------------------------------------------------------ time, events, text

	/// <summary>Starts a DrawingView's clock.</summary>
	/// <param name="name">The Gherkin name of the element.</param>
	/// <param name="rate">The playback rate.</param>
	/// <returns>A task that completes when it is set.</returns>
	[When("{string} is told to play at the rate {float}")]
	public Task When_is_told_to_play(string name, float rate)
	{
		var view = Resolve<DrawingView>(name);
		return TestTargetFixture.RunOnUIThreadAsync(() =>
		{
			view.PlaybackRate = rate;
			view.IsPlaying = true;
		});
	}

	/// <summary>Stops a DrawingView's clock.</summary>
	/// <param name="name">The Gherkin name of the element.</param>
	/// <returns>A task that completes when it is set.</returns>
	[When("{string} is told to stop")]
	public Task When_is_told_to_stop(string name)
	{
		var view = Resolve<DrawingView>(name);
		return TestTargetFixture.RunOnUIThreadAsync(() => view.IsPlaying = false);
	}

	/// <summary>Asserts that a drawing's time does not move for a period (the claim IS the period).</summary>
	/// <param name="name">The Gherkin name of the element.</param>
	/// <param name="milliseconds">The period.</param>
	/// <returns>A task that completes when the assertion has been made.</returns>
	[Then("the time of {string} stands still for {int} milliseconds")]
	public async Task Then_the_time_of_stands_still(string name, int milliseconds)
	{
		var view = Resolve<DrawingView>(name);
		var before = await ReadAsync(() => view.Time).ConfigureAwait(false);
		await Task.Delay(milliseconds).ConfigureAwait(false);
		(await ReadAsync(() => view.Time).ConfigureAwait(false)).Should().Be(before);
	}

	/// <summary>Asserts that a drawing's time runs with the clock, at a rate, and that the session's time is the same.</summary>
	/// <param name="name">The Gherkin name of the element.</param>
	/// <param name="rate">The rate.</param>
	/// <param name="milliseconds">How long to watch it.</param>
	/// <returns>A task that completes when the assertion has been made.</returns>
	[Then("the time of {string} runs at the rate {float} for {int} milliseconds")]
	public async Task Then_the_time_of_runs(string name, float rate, int milliseconds)
	{
		var view = Resolve<DrawingView>(name);
		var (firstTime, firstClock) = await ReadAsync(() => (view.Time, Stopwatch.GetTimestamp())).ConfigureAwait(false);
		await Task.Delay(milliseconds).ConfigureAwait(false);
		var (time, sessionTime, clock) = await ReadAsync(() => (view.Time, view.Session.Time, Stopwatch.GetTimestamp())).ConfigureAwait(false);

		sessionTime.Should().Be(time);

		// The time moves with the frames, so it may be a few of them behind the clock.
		var expected = Stopwatch.GetElapsedTime(firstClock, clock).TotalSeconds * rate;
		(time - firstTime).Should().BeInRange(expected - 0.4 * rate, expected + 0.4 * rate);
		time.Should().BeGreaterThan(firstTime);
	}

	/// <summary>Asserts how often a ModelView has said that its model is loaded.</summary>
	/// <param name="name">The Gherkin name of the element.</param>
	/// <param name="count">How often.</param>
	[Then("{string} has loaded its model {int} times")]
	public void Then_has_loaded_its_model(string name, int count) =>
		EventRecorder.Count(name, nameof(ModelView.ModelLoaded)).Should().Be(count, "the scenario recorded [{0}]", string.Join(", ", EventRecorder.Recorded));

	/// <summary>Asserts that a ModelView shows a text in place of its model.</summary>
	/// <param name="name">The Gherkin name of the element.</param>
	/// <param name="text">The text.</param>
	/// <param name="milliseconds">The budget.</param>
	/// <returns>A task that completes when the assertion has been made.</returns>
	[Then("{string} shows the text {string} within {int} milliseconds")]
	public async Task Then_shows_the_text(string name, string text, int milliseconds)
	{
		var view = Resolve<ModelView>(name);
		var shown = string.Empty;
		var reached = await Poll.UntilAsync(
			async () =>
			{
				shown = await ReadAsync(() => VisibleText(view)).ConfigureAwait(false);
				return shown == text;
			},
			TimeSpan.FromMilliseconds(milliseconds), PollInterval).ConfigureAwait(false);
		reached.Should().BeTrue(string.Create(CultureInfo.InvariantCulture, $"\"{name}\" must show \"{text}\"; it shows \"{shown}\""));
	}

	private static string VisibleText(DependencyObject element)
	{
		if (element is TextBlock { Visibility: Visibility.Visible, ActualWidth: > 0 } text)
		{
			return text.Text;
		}

		for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
		{
			if (VisibleText(VisualTreeHelper.GetChild(element, i)) is { Length: > 0 } found)
			{
				return found;
			}
		}

		return string.Empty;
	}

	private static TElement Resolve<TElement>(string name)
		where TElement : FrameworkElement =>
		ElementRegistry.Resolve(name) as TElement ?? throw new NotSupportedException($"\"{name}\" is not a {typeof(TElement).Name}.");

	private static async Task<TValue> ReadAsync<TValue>(Func<TValue> read)
	{
		var value = default(TValue)!;
		await TestTargetFixture.RunOnUIThreadAsync(() => value = read()).ConfigureAwait(false);
		return value;
	}
}
