using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.Platform.UI.AddIn.Svg.UIReqs.Support;
using CodeBrix.Platform.UI.Core.UIReqs.Hosting;
using CodeBrix.Platform.UI.Core.UIReqs.Support;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Reqnroll;
using SilverAssertions;

namespace CodeBrix.Platform.UI.AddIn.Svg.UIReqs.Steps;

/// <summary>
/// The vocabulary for a source that is still fetching its document when it is given to the elements that show it: an
/// Image, or a Border whose Background becomes an ImageBrush.
/// </summary>
[Binding]
public sealed class SvgFetchSteps
{
	/// <summary>How long a document may take to arrive, or a failure to be reported.</summary>
	private static readonly TimeSpan FetchTimeout = TimeSpan.FromSeconds(30);

	/// <summary>What the source raised, and with a name in front what the elements raised.</summary>
	private readonly ConcurrentQueue<string> _events = new();

	/// <summary>Gives elements a source that has asked for its document and has no answer yet; then the answer comes.</summary>
	/// <param name="elementNames">The Gherkin names of the elements, separated by commas.</param>
	/// <param name="documentName">The name of the document in <see cref="TestSvg"/>.</param>
	/// <param name="answer">What the server answers; <see cref="LoopbackWebServer"/> says how it is written.</param>
	/// <returns>A task that completes once every element has reported the end of the load.</returns>
	[When("{string} gets the SVG {string} while a web server is about to answer {string}")]
	public Task When_elements_get_the_SVG_while_it_loads(string elementNames, string documentName, string answer)
		=> ShowWhileLoadingAsync(elementNames, documentName, answer, _ => Task.CompletedTask);

	/// <summary>The same, and the element is taken out of its panel and put back before the answer comes.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <param name="documentName">The name of the document in <see cref="TestSvg"/>.</param>
	/// <param name="answer">What the server answers.</param>
	/// <returns>A task that completes once the element has reported the end of the load.</returns>
	[When("{string} gets the SVG {string}, leaves the tree and comes back, while a web server is about to answer {string}")]
	public Task When_an_element_leaves_the_tree_while_it_loads(string elementName, string documentName, string answer)
		=> ShowWhileLoadingAsync(elementName, documentName, answer, LeaveAndComeBackAsync);

	/// <summary>Takes an element out of its panel, waits until it is unloaded, and puts it back.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <returns>A task that completes once the element is back.</returns>
	[Given("{string} leaves the tree and comes back")]
	public async Task Given_an_element_leaves_the_tree_and_comes_back(string elementName)
	{
		await TestTargetFixture.RunOnUIThreadAsync(() => LeaveAndComeBackAsync(ElementRegistry.Resolve(elementName))).ConfigureAwait(false);
		await TestTargetFixture.WaitForIdleAsync().ConfigureAwait(false);
	}

	private static async Task LeaveAndComeBackAsync(FrameworkElement element)
	{
		var panel = (Panel)VisualTreeHelper.GetParent(element);
		var unloaded = NewSignal();
		element.Unloaded += (_, _) => unloaded.TrySetResult();
		panel.Children.Remove(element);
		await unloaded.Task.WaitAsync(FetchTimeout);
		panel.Children.Add(element);
	}

	/// <summary>Makes a source and keeps the UI thread busy before the handlers are attached.</summary>
	/// <param name="uri">The document's address.</param>
	/// <param name="milliseconds">How long the UI thread is kept busy.</param>
	/// <returns>A task that completes once the source has reported the end of the load.</returns>
	[When("the application makes an SvgImageSource of {string} and attaches its handlers {int} milliseconds later, in the same piece of work")]
	public async Task When_the_handlers_are_attached_later(string uri, int milliseconds)
	{
		var ended = NewSignal();
		await TestTargetFixture.RunOnUIThreadAsync(() =>
		{
			var source = new SvgImageSource(new Uri(uri));
			Thread.Sleep(milliseconds);
			Record(source, ended);
		}).ConfigureAwait(false);

		await ended.Task.WaitAsync(FetchTimeout).ConfigureAwait(false);
		await TestTargetFixture.WaitForIdleAsync().ConfigureAwait(false);
	}

	/// <summary>Asserts every event of the load: these, once each, on the UI thread, and no others.</summary>
	/// <param name="events">The names, in any order, separated by commas.</param>
	[Then("the source and the elements raised once each, on the UI thread, {string}")]
	public void Then_the_source_and_the_elements_raised(string events)
		=> _events.Should().BeEquivalentTo(events.Split(", "));

	private async Task ShowWhileLoadingAsync(string elementNames, string documentName, string answer, Func<FrameworkElement, Task> beforeTheAnswer)
	{
		var mayAnswer = NewSignal();
		using var server = new LoopbackWebServer(TestSvg.Bytes(documentName), mayAnswer.Task);
		var names = elementNames.Split(", ");
		var ended = names.Select(_ => NewSignal()).ToArray();
		SvgImageSource source = null!;

		await TestTargetFixture.RunOnUIThreadAsync(() =>
		{
			source = new SvgImageSource(server.UriOf(answer));
			Record(source, NewSignal());
		}).ConfigureAwait(false);
		await server.Asked.WaitAsync(FetchTimeout).ConfigureAwait(false);

		await TestTargetFixture.RunOnUIThreadAsync(async () =>
		{
			for (var i = 0; i < names.Length; i++)
			{
				var element = ElementRegistry.Resolve(names[i]);
				Show(source, element, names[i], ended[i]);
				await beforeTheAnswer(element);
			}
		}).ConfigureAwait(false);

		mayAnswer.SetResult();
		await Task.WhenAll(ended.Select(signal => signal.Task)).WaitAsync(FetchTimeout).ConfigureAwait(false);
		await TestTargetFixture.WaitForIdleAsync().ConfigureAwait(false);
	}

	private void Show(SvgImageSource source, FrameworkElement element, string name, TaskCompletionSource ended)
	{
		switch (element)
		{
			case Image image:
				image.ImageOpened += (_, _) => Record(element, $"{name}.ImageOpened", ended);
				image.ImageFailed += (_, _) => Record(element, $"{name}.ImageFailed", ended);
				image.Source = source;
				break;
			case Border border:
				var brush = new ImageBrush();
				brush.ImageOpened += (_, _) => Record(element, $"{name}.ImageOpened", ended);
				brush.ImageFailed += (_, _) => Record(element, $"{name}.ImageFailed", ended);
				brush.ImageSource = source;
				border.Background = brush;
				break;
			default:
				throw new NotSupportedException($"\"{name}\" is neither an Image nor a Border.");
		}
	}

	private void Record(SvgImageSource source, TaskCompletionSource ended)
	{
		source.Opened += (_, _) => Record(source, "Opened", ended);
		source.OpenFailed += (_, _) => Record(source, "OpenFailed", ended);
	}

	private void Record(DependencyObject sender, string name, TaskCompletionSource ended)
	{
		_events.Enqueue(sender.DispatcherQueue.HasThreadAccess ? name : $"{name} on another thread");
		ended.TrySetResult();
	}

	private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
