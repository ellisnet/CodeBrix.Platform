#nullable enable

using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Media;
using SilverAssertions;
using Windows.Foundation;
using Windows.Storage;
using Xunit;

namespace CodeBrix.Platform.UI.Headless.Tests;

/// <summary>
/// LoadedImageSurface: a picture in the application data folders, the one LoadCompleted of a load, and the arguments it
/// refuses. Its embedded:// source is tested in EmbeddedImageSourceTests. That a handler attached after the load has ended
/// still gets the event needs a running dispatcher; it is a scenario of the Core UIReqs (Image.feature).
/// </summary>
public class LoadedImageSurfaceTests
{
	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

	//How long a second LoadCompleted is waited for after the first; the two came directly after each other.
	private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(250);

	[Theory]
	[InlineData("local")]
	[InlineData("roaming")]
	[InlineData("temp")]
	public async Task When_The_Picture_Is_In_An_Application_Data_Folder_Then_It_Loads(string root)
	{
		//Arrange
		var folder = root switch
		{
			"local" => ApplicationData.Current.LocalFolder.Path,
			"roaming" => ApplicationData.Current.RoamingFolder.Path,
			_ => ApplicationData.Current.TemporaryFolder.Path,
		};
		Directory.CreateDirectory(Path.Combine(folder, "pictures"));
		await File.WriteAllBytesAsync(Path.Combine(folder, "pictures", $"in {root}.png"), ReadPicture(), TestContext.Current.CancellationToken);
		var deadline = DateTime.UtcNow + Timeout;

		//Act
		//LoadCompleted can be raised before a caller has subscribed to it, so the size is watched instead.
		using var surface = LoadedImageSurface.StartLoadFromUri(new Uri($"ms-appdata:///{root}/pictures/in%20{root}.png"));
		while (surface.DecodedSize == default && DateTime.UtcNow < deadline)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		//Assert
		surface.DecodedSize.Should().Be(new Size(4, 2));
	}

	[Theory]
	[InlineData("file:///no/such/folder/{0}.png")]
	[InlineData("ms-appx:///Assets/{0}.png")]
	[InlineData("ms-appdata:///local/{0}.png")]
	[InlineData("embedded://CodeBrix.Platform.UI.Headless.Tests/(assembly).Assets.{0}.png")]
	public async Task When_The_Source_Is_Missing_Then_LoadCompleted_Is_Raised_Once_With_NetworkError(string uriFormat)
	{
		//Arrange
		var missing = $"missing-{Guid.NewGuid():N}";
		using var subscribed = new ManualResetEventSlim();
		//The load starts at once on another thread; the exception that names the missing picture holds it there until
		//LoadCompleted has its handler.
		void Hold(object? sender, FirstChanceExceptionEventArgs args)
		{
			if (args.Exception.Message.Contains(missing, StringComparison.OrdinalIgnoreCase))
			{
				subscribed.Wait(Timeout);
			}
		}

		AppDomain.CurrentDomain.FirstChanceException += Hold;
		try
		{
			//Act
			var statuses = await LoadAsync(() => LoadedImageSurface.StartLoadFromUri(new Uri(string.Format(null, uriFormat, missing))), subscribed.Set);

			//Assert
			statuses.Should().Equal(LoadedImageSourceLoadStatus.NetworkError);
		}
		finally
		{
			AppDomain.CurrentDomain.FirstChanceException -= Hold;
		}
	}

	[Theory]
	[InlineData("200/picture", LoadedImageSourceLoadStatus.Success)]
	[InlineData("redirect/200/picture", LoadedImageSourceLoadStatus.Success)]
	[InlineData("200/page", LoadedImageSourceLoadStatus.InvalidFormat)]
	[InlineData("404/page", LoadedImageSourceLoadStatus.NetworkError)]
	[InlineData("500/page", LoadedImageSourceLoadStatus.NetworkError)]
	[InlineData("404/picture", LoadedImageSourceLoadStatus.NetworkError)]
	[InlineData("redirect/404/picture", LoadedImageSourceLoadStatus.NetworkError)]
	[InlineData("no-http", LoadedImageSourceLoadStatus.NetworkError)]
	public async Task When_A_Web_Server_Answers_Then_LoadCompleted_Is_Raised_Once_With_The_Status_Of_The_Answer(string answer, LoadedImageSourceLoadStatus expected)
	{
		//Act
		var statuses = await LoadFromWebServerAsync(answer, LoadedImageSurface.StartLoadFromUri);

		//Assert
		statuses.Should().Equal(expected);
	}

	//A size no bitmap can have makes the decoding throw; what a load throws is reported and does not leave its thread.
	[Theory]
	[InlineData("200/picture", 4, 2, LoadedImageSourceLoadStatus.Success)]
	[InlineData("200/page", 4, 2, LoadedImageSourceLoadStatus.InvalidFormat)]
	[InlineData("200/picture", int.MaxValue, int.MaxValue, LoadedImageSourceLoadStatus.Other)]
	public async Task When_The_Load_Has_A_Size_Then_LoadCompleted_Is_Raised_Once_With_Its_Status(string answer, int width, int height, LoadedImageSourceLoadStatus expected)
	{
		//Act
		var statuses = await LoadFromWebServerAsync(answer, uri => LoadedImageSurface.StartLoadFromUri(uri, new Size(width, height)));

		//Assert
		statuses.Should().Equal(expected);
	}

	[Fact]
	public void When_The_Uri_Is_Null_Then_The_Caller_Gets_The_Exception()
	{
		//Assert
		Assert.Throws<ArgumentNullException>("uri", () => LoadedImageSurface.StartLoadFromUri(null!));
		Assert.Throws<ArgumentNullException>("uri", () => LoadedImageSurface.StartLoadFromUri(null!, new Size(4, 2)));
	}

	[Fact]
	public void When_The_Uri_Is_Relative_Then_The_Caller_Gets_The_Exception()
	{
		//Arrange
		var relative = new Uri("Assets/picture.png", UriKind.Relative);

		//Assert
		Assert.Throws<ArgumentException>("uri", () => LoadedImageSurface.StartLoadFromUri(relative));
		Assert.Throws<ArgumentException>("uri", () => LoadedImageSurface.StartLoadFromUri(relative, new Size(4, 2)));
	}

	[Fact]
	public void When_The_Stream_Is_Null_Then_The_Caller_Gets_The_Exception()
	{
		//Assert
		Assert.Throws<ArgumentNullException>("stream", () => LoadedImageSurface.StartLoadFromStream(null!));
		Assert.Throws<ArgumentNullException>("stream", () => LoadedImageSurface.StartLoadFromStream(null!, new Size(4, 2)));
	}

	/// <summary>Loads from a web server on this machine that gives the named answer, not before LoadCompleted has its handler.</summary>
	private static async Task<LoadedImageSourceLoadStatus[]> LoadFromWebServerAsync(string answer, Func<Uri, LoadedImageSurface> startLoad)
	{
		var subscribed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		using var server = new LoopbackWebServer(ReadPicture(), subscribed.Task);
		return await LoadAsync(() => startLoad(server.UriOf(answer)), subscribed.SetResult);
	}

	/// <summary>
	/// Starts the load, tells the caller that LoadCompleted has its handler, and returns the status of every LoadCompleted.
	/// </summary>
	private static async Task<LoadedImageSourceLoadStatus[]> LoadAsync(Func<LoadedImageSurface> startLoad, Action onSubscribed)
	{
		var statuses = new ConcurrentQueue<LoadedImageSourceLoadStatus>();
		var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		using var surface = startLoad();
		surface.LoadCompleted += (_, args) =>
		{
			statuses.Enqueue(args.Status);
			completed.TrySetResult();
		};
		onSubscribed();

		await completed.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
		await Task.Delay(Settle, TestContext.Current.CancellationToken);
		return statuses.ToArray();
	}

	//The 4 by 2 pixels picture of EmbeddedImageSourceTests.
	internal static byte[] ReadPicture()
	{
		using var resource = typeof(LoadedImageSurfaceTests).Assembly.GetManifestResourceStream("CodeBrix.Platform.UI.Headless.Tests.Assets.two-colours.png")!;
		using var bytes = new MemoryStream();
		resource.CopyTo(bytes);
		return bytes.ToArray();
	}
}
