#nullable enable

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using CodeBrix.Platform.UI.VideoPlay.Internal;
using CodeBrix.VideoPlayback;
using CodeBrix.VideoPlayback.Playback;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.VideoPlayer.Tests;

/// <summary>Who keeps whom: an element that is forgotten takes its playback session with it, threads and all.</summary>
public class VideoSessionOwnerTests
{
	[Fact]
	public void a_forgotten_element_is_collected_and_its_session_closed()
	{
		//Arrange
		var (element, session) = PlayAndForget();

		//Act
		var clock = Stopwatch.StartNew();
		while ((element.IsAlive || session.IsAlive) && clock.Elapsed < TimeSpan.FromSeconds(15))
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			Thread.Sleep(50);
		}

		//Assert
		element.IsAlive.Should().BeFalse();
		session.IsAlive.Should().BeFalse("its threads keep a session that is not closed");
	}

	[Fact]
	public void the_element_hears_its_session_until_it_closes_it()
	{
		//Arrange
		var element = new Element();
		element.Owner.Session.Open(Clip);
		var opened = element.Opened;

		//Act
		element.Owner.Dispose();
		element.Owner.Dispose();

		//Assert
		opened.Should().Be(1);
		element.Owner.Session.Invoking(session => session.Open(Clip)).Should().Throw<ObjectDisposedException>();
	}

	[Fact]
	public void the_element_hears_nothing_after_it_stopped_listening()
	{
		//Arrange
		var element = new Element();

		//Act
		element.Owner.StopListening();
		element.Owner.Session.Open(Clip);
		var opened = element.Opened;
		element.Owner.Dispose();

		//Assert
		opened.Should().Be(0);
	}

	private static string Clip => Path.Combine(AppContext.BaseDirectory, "Assets", "twocolour_raw_videoonly.mkv");

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static (WeakReference Element, WeakReference Session) PlayAndForget()
	{
		var element = new Element();
		element.Owner.Session.Open(Clip);
		element.Owner.Session.Play();
		Thread.Sleep(100);
		element.Owner.Session.Pause();
		return (new WeakReference(element), new WeakReference(element.Owner.Session));
	}

	/// <summary>Holds its session as the VideoPlayer does.</summary>
	private sealed class Element : IVideoSessionListener
	{
		internal Element() => Owner = new VideoSessionOwner(this);

		internal VideoSessionOwner Owner { get; }

		internal int Opened { get; private set; }

		public void OnSessionMediaOpened() => Opened++;

		public void OnSessionPlaybackEnded()
		{
		}

		public void OnSessionMediaFailed(MediaFailedEventArgs e)
		{
		}

		public void OnSessionCaptionCuesChanged()
		{
		}

		public void OnSessionChapterChanged(ChapterChangedEventArgs e)
		{
		}
	}
}
