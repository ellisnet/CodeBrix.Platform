using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.Platform.UI.AddIn.MediaPlayer.UIReqs.Support;
using CodeBrix.Platform.UI.Core.UIReqs.Hosting;
using CodeBrix.Platform.UI.Core.UIReqs.Support;
using Microsoft.UI.Xaml.Controls;
using Reqnroll;
using SilverAssertions;
using Windows.Media.Core;
using Windows.Media.Playback;
using MediaPlayerEngine = Windows.Media.Playback.MediaPlayer;

namespace CodeBrix.Platform.UI.AddIn.MediaPlayer.UIReqs.Steps;

/// <summary>
/// The vocabulary for playlists: a list of silent sounds, the ways to move in it, and which of its items have ended. A
/// scenario plays one player.
/// </summary>
[Binding]
public sealed class PlaylistSteps : IDisposable
{
	/// <summary>The word for an item whose file is not there.</summary>
	private const string MissingItem = "missing";

	/// <summary>How much longer than its items a playlist may take.</summary>
	private static readonly TimeSpan Slack = TimeSpan.FromSeconds(8);

	private readonly SilentSounds _sounds = new();
	private readonly object _gate = new();
	private readonly Stopwatch _clock = Stopwatch.StartNew();

	/// <summary>The media that have ended: the length the player reported, and when it was.</summary>
	private readonly List<(int Length, TimeSpan Time)> _ended = [];

	/// <summary>How many of them a step has asked for already.</summary>
	private int _endedSeen;

	private int _failures;
	private int _sourceChanges;

	/// <summary>Gives a player its media: a list, or the media itself when it is only one.</summary>
	/// <param name="items">The lengths of the sounds in milliseconds, or "missing", separated by commas.</param>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <returns>A task that completes once the first media has been loaded, or has failed.</returns>
	[Given("the playlist {string} is given to {string}")]
	[When("the playlist {string} is given to {string}")]
	public async Task Given_the_playlist_is_given_to(string items, string elementName)
	{
		await TestTargetFixture.RunOnUIThreadAsync(() =>
		{
			var player = PlayerOf(elementName);
			player.MediaEnded += (_, _) =>
			{
				lock (_gate)
				{
					_ended.Add(((int)Math.Round(player.PlaybackSession.NaturalDuration.TotalMilliseconds), _clock.Elapsed));
				}
			};
			player.MediaFailed += (_, _) => Interlocked.Increment(ref _failures);

			var sources = items.Split(", ").Select(item => MediaSource.CreateFromUri(
				item == MissingItem ? _sounds.Missing : _sounds.Of(int.Parse(item, CultureInfo.InvariantCulture)))).ToArray();
			if (sources.Length == 1)
			{
				player.Source = sources[0];
			}
			else
			{
				var list = new MediaPlaybackList();
				foreach (var source in sources)
				{
					list.Items.Add(new MediaPlaybackItem(source));
				}

				player.Source = list;
			}

			player.SourceChanged += (_, _) => Interlocked.Increment(ref _sourceChanges);
		}).ConfigureAwait(false);

		(await UntilAsync(() => PlayerWatch.OpenedCount(elementName) > 0 || Volatile.Read(ref _failures) > 0, Slack)
			.ConfigureAwait(false)).Should().BeTrue("the first media must be loaded or fail");
	}

	/// <summary>Sets what a player repeats.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <param name="what">"one" media, or "all" of the list.</param>
	/// <returns>A task that completes once the player knows.</returns>
	[Given("{string} repeats {string}")]
	[When("{string} repeats {string}")]
	public static Task Given_repeats(string elementName, string what) => TestTargetFixture.RunOnUIThreadAsync(() =>
	{
		PlayerOf(elementName).IsLoopingEnabled = what == "one";
		PlayerOf(elementName).IsLoopingAllEnabled = what == "all";
	});

	/// <summary>Makes the application move on by itself when a media has ended.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <returns>A task that completes once the handler is attached.</returns>
	[Given("the application moves {string} to its next item each time a media ends")]
	public static Task Given_the_application_moves_on_each_time_a_media_ends(string elementName)
		=> TestTargetFixture.RunOnUIThreadAsync(() => PlayerOf(elementName).MediaEnded += (player, _) => player.NextTrack());

	/// <summary>Moves to the next item.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <returns>A task that completes once the player has been asked.</returns>
	[When("{string} moves to its next item")]
	public static Task When_moves_to_its_next_item(string elementName)
		=> TestTargetFixture.RunOnUIThreadAsync(() => PlayerOf(elementName).NextTrack());

	/// <summary>Moves to the previous item.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <returns>A task that completes once the player has been asked.</returns>
	[When("{string} moves to its previous item")]
	public static Task When_moves_to_its_previous_item(string elementName)
		=> TestTargetFixture.RunOnUIThreadAsync(() => PlayerOf(elementName).PreviousTrack());

	/// <summary>Keeps the UI thread busy and moves to the next item at the end of that.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <param name="milliseconds">How long the UI thread is kept busy.</param>
	/// <returns>A task that completes once the player has been asked.</returns>
	[When("{string} moves to its next item in a piece of work that began {int} milliseconds earlier")]
	public static Task When_moves_to_its_next_item_after_being_busy(string elementName, int milliseconds)
		=> TestTargetFixture.RunOnUIThreadAsync(() =>
		{
			Thread.Sleep(milliseconds);
			PlayerOf(elementName).NextTrack();
		});

	/// <summary>Removes the first item of the list a player plays.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <returns>A task that completes once the item is gone.</returns>
	[When("the first item is removed from the playlist of {string}")]
	public static Task When_the_first_item_is_removed(string elementName)
		=> TestTargetFixture.RunOnUIThreadAsync(() => ((MediaPlaybackList)PlayerOf(elementName).Source).Items.RemoveAt(0));

	/// <summary>Stops a player.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <returns>A task that completes once the player has been asked.</returns>
	[When("{string} is stopped")]
	public static Task When_is_stopped(string elementName)
		=> TestTargetFixture.RunOnUIThreadAsync(() => PlayerOf(elementName).Stop());

	/// <summary>Waits until as many media have ended as are named, and asserts which they were.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <param name="items">The lengths of the media in milliseconds, in the order in which they must end.</param>
	/// <returns>A task that completes when the assertion has been made.</returns>
	[When("{string} ends {string}")]
	[Then("{string} ends {string}")]
	public async Task Then_ends(string elementName, string items)
	{
		var expected = items.Split(", ").Select(item => int.Parse(item, CultureInfo.InvariantCulture)).ToArray();
		var seen = _endedSeen;
		await UntilAsync(() => EndedCount() >= seen + expected.Length, TimeSpan.FromMilliseconds(expected.Sum()) + Slack)
			.ConfigureAwait(false);

		int[] ended;
		lock (_gate)
		{
			ended = _ended.Skip(seen).Take(expected.Length).Select(end => end.Length).ToArray();
		}

		_endedSeen = seen + ended.Length;
		ended.Should().Equal(expected, "the media \"{0}\" played to their end were asserted", elementName);
	}

	/// <summary>Asserts that no other media ends, and that the player does not play.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <param name="milliseconds">How long to watch: longer than any item of the list.</param>
	/// <returns>A task that completes when the assertion has been made.</returns>
	[Then("{string} ends nothing more for {int} milliseconds")]
	public async Task Then_ends_nothing_more(string elementName, int milliseconds)
	{
		await Task.Delay(milliseconds).ConfigureAwait(false);
		EndedCount().Should().Be(_endedSeen, "\"{0}\" must have stopped", elementName);

		var state = MediaPlaybackState.None;
		await TestTargetFixture.RunOnUIThreadAsync(() => state = PlayerOf(elementName).PlaybackSession.PlaybackState).ConfigureAwait(false);
		state.Should().NotBe(MediaPlaybackState.Playing);
	}

	/// <summary>Asserts how often the player has said that its source changed.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <param name="times">How often, after the playlist was given to it.</param>
	[Then("{string} changed its source {int} times since it was given its playlist")]
	public void Then_changed_its_source(string elementName, int times)
		=> Volatile.Read(ref _sourceChanges).Should().Be(times, "\"{0}\" raises SourceChanged once for each move", elementName);

	/// <summary>Asserts how many failures a player has reported.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <param name="times">How many.</param>
	[Then("{string} has failed {int} time(s)")]
	public void Then_has_failed(string elementName, int times)
		=> Volatile.Read(ref _failures).Should().Be(times, "the failures \"{0}\" reported were asserted", elementName);

	/// <summary>Asserts a limit for the failures a player has reported.</summary>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <param name="times">The most there may be.</param>
	[Then("{string} has failed at most {int} times")]
	public void Then_has_failed_at_most(string elementName, int times)
		=> Volatile.Read(ref _failures).Should().BeInRange(1, times, "the failures \"{0}\" reported were asserted", elementName);

	/// <summary>Asserts that most plays of a repeated sound took as long as the sound is.</summary>
	/// <param name="atLeast">How many must have.</param>
	/// <param name="count">How many plays are looked at.</param>
	/// <param name="elementName">The Gherkin name of the element.</param>
	/// <returns>A task that completes when the assertion has been made.</returns>
	[Then("at least {int} of the first {int} media of {string} play to their end")]
	public async Task Then_most_media_play_to_their_end(int atLeast, int count, string elementName)
	{
		(await UntilAsync(() => EndedCount() > count, TimeSpan.FromSeconds(count * 2) + Slack).ConfigureAwait(false))
			.Should().BeTrue("\"{0}\" must repeat", elementName);

		lock (_gate)
		{
			// From one end to the next. The first play is left out: it began when the scenario asked for it.
			Enumerable.Range(1, count).Count(i => (_ended[i].Time - _ended[i - 1].Time).TotalMilliseconds > _ended[i].Length * 0.6)
				.Should().BeGreaterThanOrEqualTo(atLeast, "\"{0}\" must not cut its media short", elementName);
		}
	}

	/// <inheritdoc />
	public void Dispose() => _sounds.Dispose();

	private int EndedCount()
	{
		lock (_gate)
		{
			return _ended.Count;
		}
	}

	private static Task<bool> UntilAsync(Func<bool> condition, TimeSpan timeout)
		=> Poll.UntilAsync(() => Task.FromResult(condition()), timeout, TimeSpan.FromMilliseconds(20));

	private static MediaPlayerEngine PlayerOf(string elementName) =>
		((MediaPlayerElement)ElementRegistry.Resolve(elementName)).MediaPlayer;
}
