#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CodeBrix.Platform.Media.Playback;
using SilverAssertions;
using Windows.Media.Core;
using Windows.Media.Playback;
using Xunit;

namespace CodeBrix.Platform.UI.Core.Tests;

/// <summary>
/// Fences the order in which the playback engines (LibVLC and macOS) go through a MediaPlaybackList. That the LibVLC engine
/// moves once at the end of an item is a scenario of the MediaPlayer UIReqs (MediaPlayerPlaylist.feature).
/// </summary>
public class PlaylistCursorTests
{
	[Fact]
	public void When_The_List_Does_Not_Repeat_Then_Each_Item_Comes_Once_And_The_Last_One_Stays()
	{
		//Arrange
		var cursor = new PlaylistCursor(CreateList(4));

		//Act
		var visited = new List<string> { NameOf(cursor) };
		while (cursor.MoveNext(wrap: false))
		{
			visited.Add(NameOf(cursor));
		}

		//Assert
		visited.Should().Equal("0", "1", "2", "3");
		NameOf(cursor).Should().Be("3");
	}

	[Fact]
	public void When_The_List_Repeats_Then_The_First_Item_Comes_After_The_Last()
	{
		//Arrange
		var cursor = new PlaylistCursor(CreateList(3));

		//Act
		var visited = Enumerable.Range(0, 5).Select(_ => cursor.MoveNext(wrap: true) ? NameOf(cursor) : "none").ToArray();

		//Assert
		visited.Should().Equal("1", "2", "0", "1", "2");
	}

	[Fact]
	public void When_The_Current_Item_Is_The_First_Then_There_Is_No_Previous_One()
	{
		//Arrange
		var cursor = new PlaylistCursor(CreateList(3));

		//Assert
		cursor.MovePrevious().Should().BeFalse();
		cursor.MoveNext(wrap: false).Should().BeTrue();
		cursor.MovePrevious().Should().BeTrue();
		NameOf(cursor).Should().Be("0");
	}

	[Theory]
	[InlineData("remove 0", "2", "none")] // an item before the current one
	[InlineData("remove 1", "2", "0")] // the current one
	[InlineData("remove 2", "3", "0")] // the one after it
	[InlineData("insert 0", "2", "0")]
	[InlineData("insert 2", "new", "0")]
	[InlineData("clear", "none", "none")]
	public void When_The_List_Changes_While_Item_1_Is_Current_Then_No_Item_Is_Skipped_Or_Repeated(string change, string next, string previous)
	{
		Move(cursor => cursor.MoveNext(wrap: false)).Should().Be(next);
		Move(cursor => cursor.MovePrevious()).Should().Be(previous);

		string Move(Func<PlaylistCursor, bool> move)
		{
			//Arrange
			var list = CreateList(4);
			var cursor = new PlaylistCursor(list);
			cursor.MoveNext(wrap: false);
			var index = change == "clear" ? 0 : int.Parse(change.Split(' ')[1], CultureInfo.InvariantCulture);
			if (change == "clear")
			{
				list.Items.Clear();
			}
			else if (change.StartsWith("remove", StringComparison.Ordinal))
			{
				list.Items.RemoveAt(index);
			}
			else
			{
				list.Items.Insert(index, CreateItem("new"));
			}

			//Act
			return move(cursor) ? NameOf(cursor) : "none";
		}
	}

	[Fact]
	public void When_An_Item_Is_In_The_List_Twice_Then_Both_Places_Are_Visited()
	{
		//Arrange
		var list = CreateList(2);
		list.Items.Add(list.Items[0]);
		list.Items.Add(CreateItem("3"));
		var cursor = new PlaylistCursor(list);

		//Act
		var visited = new List<string>();
		while (cursor.MoveNext(wrap: false))
		{
			visited.Add(NameOf(cursor));
		}

		//Assert
		visited.Should().Equal("1", "0", "3");
	}

	[Fact]
	public void When_The_List_Was_Empty_Then_The_First_Item_Added_Comes_Next()
	{
		//Arrange
		var list = CreateList(0);
		var cursor = new PlaylistCursor(list);
		cursor.Current.Should().BeNull();
		cursor.MoveNext(wrap: true).Should().BeFalse();

		//Act
		list.Items.Add(CreateItem("first"));

		//Assert
		cursor.MoveNext(wrap: false).Should().BeTrue();
		NameOf(cursor).Should().Be("first");
	}

	[Fact]
	public void When_Every_Item_Fails_Then_A_Repeating_List_Stops()
	{
		//Arrange
		var cursor = new PlaylistCursor(CreateList(3));

		//Assert
		cursor.MoveNextAfterFailure(wrap: true).Should().BeTrue();
		cursor.MoveNextAfterFailure(wrap: true).Should().BeTrue();
		cursor.MoveNextAfterFailure(wrap: true).Should().BeFalse();
	}

	[Fact]
	public void When_An_Item_Plays_Between_Failures_Then_A_Repeating_List_Goes_On()
	{
		//Arrange
		var cursor = new PlaylistCursor(CreateList(2));

		//Assert
		for (var round = 0; round < 5; round++)
		{
			cursor.MoveNext(wrap: true).Should().BeTrue();
			cursor.MoveNextAfterFailure(wrap: true).Should().BeTrue();
			NameOf(cursor).Should().Be("0");
		}
	}

	private static MediaPlaybackList CreateList(int count)
	{
		var list = new MediaPlaybackList();
		for (var i = 0; i < count; i++)
		{
			list.Items.Add(CreateItem(i.ToString(CultureInfo.InvariantCulture)));
		}

		return list;
	}

	private static MediaPlaybackItem CreateItem(string name) => new(MediaSource.CreateFromUri(new Uri($"file:///list/{name}")));

	private static string NameOf(PlaylistCursor cursor) => cursor.Current!.Source.Uri.Segments[^1];
}
