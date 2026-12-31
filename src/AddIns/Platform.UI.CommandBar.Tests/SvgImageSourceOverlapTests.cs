using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.Platform.UI.Svg;
using CodeBrix.Platform.UI.Xaml.Media.Imaging.Svg;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SilverAssertions;
using Windows.Foundation;
using Xunit;

namespace CodeBrix.Platform.UI.CommandBar.Tests;

/// <summary>
/// A source that gets another document while the load before is ending. The provider here is the real one, held at the
/// moment that matters, so that the two loads overlap every time and not once in a while.
/// </summary>
public class SvgImageSourceOverlapTests
{
	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

	[Fact]
	public async Task the_picture_is_not_disposed_while_a_surface_is_made_from_it()
	{
		//Arrange
		var image = new SvgImageSource();
		var provider = HeldProvider.Of(image);
		provider.HoldsSourceSize = true;
		image.UriSource = IconFixtures.FileUri(IconFixtures.MonochromeSvg);
		await provider.SourceSizeRead.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);

		//Act
		//A pool thread has the picture and is reading its size; this disposes the picture.
		image.UriSource = null;

		//Assert
		provider.Unloads.Should().BeGreaterThan(0);
		provider.WasUnloadedDuringSourceSize.Should().BeFalse();
	}

	[Theory]
	[InlineData("This is not a drawing.", SvgImageSourceLoadStatus.InvalidFormat)]
	[InlineData("<svg xmlns='http://www.w3.org/2000/svg' width='9' height='9'/>", SvgImageSourceLoadStatus.Success)]
	public async Task SetSourceAsync_does_not_take_the_end_of_the_load_before_for_its_own(string document, SvgImageSourceLoadStatus expected)
	{
		//Arrange
		var image = new SvgImageSource();
		var provider = HeldProvider.Of(image);
		var mayLoad = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		provider.MayLoad = mayLoad.Task;
		var load = image.SetSourceAsync(new MemoryStream(Encoding.UTF8.GetBytes(document)).AsRandomAccessStream()).AsTask();

		//Act
		//What the opening of the document before does when it ends.
		var onOpened = typeof(ImageSource).GetMethod("OnOpened", BindingFlags.NonPublic | BindingFlags.Instance)!;
		onOpened.Invoke(image, [Activator.CreateInstance(onOpened.GetParameters()[0].ParameterType)]);
		mayLoad.SetResult();
		var status = await load.WaitAsync(Timeout, TestContext.Current.CancellationToken);

		//Assert
		status.Should().Be(expected);
	}

	//The call has to end in this case too, whatever it says.
	[Fact]
	public async Task SetSourceAsync_ends_when_the_source_is_disposed_while_it_loads()
	{
		//Arrange
		var image = new SvgImageSource();
		var provider = HeldProvider.Of(image);
		var mayLoad = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		provider.MayLoad = mayLoad.Task;
		var load = image.SetSourceAsync(new MemoryStream(IconFixtures.Bytes(IconFixtures.MonochromeSvg)).AsRandomAccessStream()).AsTask();

		//Act
		image.Dispose();
		mayLoad.SetResult();
		var ended = await Task.WhenAny(load, Task.Delay(Timeout, TestContext.Current.CancellationToken));

		//Assert
		ended.Should().BeSameAs(load);
	}

	/// <summary>The add-in's provider with two places where a test can hold it.</summary>
	private sealed class HeldProvider(SvgImageSource owner) : SvgProvider(owner), ISvgProvider
	{
		private readonly ManualResetEventSlim _unloaded = new();
		private int _unloads;

		internal bool HoldsSourceSize { get; set; }

		internal TaskCompletionSource SourceSizeRead { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal bool WasUnloadedDuringSourceSize { get; private set; }

		internal int Unloads => Volatile.Read(ref _unloads);

		internal Task MayLoad { get; set; } = Task.CompletedTask;

		/// <summary>Gives a source a held provider in place of the one it has made.</summary>
		internal static HeldProvider Of(SvgImageSource image)
		{
			var provider = new HeldProvider(image);
			typeof(SvgImageSource).GetField("_svgProvider", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(image, provider);
			return provider;
		}

		//The source reads the size between taking the picture and making the surface from it.
		Size ISvgProvider.SourceSize
		{
			get
			{
				if (HoldsSourceSize)
				{
					_unloaded.Reset();
					SourceSizeRead.TrySetResult();
					WasUnloadedDuringSourceSize |= _unloaded.Wait(TimeSpan.FromMilliseconds(500));
				}

				return SourceSize;
			}
		}

		async Task<bool> ISvgProvider.TryLoadSvgDataAsync(byte[] imageData)
		{
			await MayLoad;
			return await TryLoadSvgDataAsync(imageData);
		}

		void ISvgProvider.Unload()
		{
			Unload();
			Interlocked.Increment(ref _unloads);
			_unloaded.Set();
		}
	}
}
