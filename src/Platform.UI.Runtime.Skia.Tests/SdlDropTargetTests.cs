using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using SilverAssertions;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Xunit;
using static CodeBrix.Sdl3.SDL_EventType;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences how SDL's drop events become drag and drop sessions of the framework.
/// </summary>
public class SdlDropTargetTests
{
	private readonly List<string> _log = [];
	private readonly SdlDropTarget _target;

	public SdlDropTargetTests()
		// A window at scale 2, on a system whose window coordinates are raw pixels.
		=> _target = new SdlDropTarget(
			id => (uint)id == 1 ? new SdlUnits(2, 1).WindowToEffective : null,
			(id, data, position) => new Session(_log, data, position));

	[Fact]
	public void hovering_data_enters_at_its_first_position_and_moves()
	{
		//Act
		Send(SDL_EVENT_DROP_BEGIN);
		Send(SDL_EVENT_DROP_POSITION, 20, 40);
		Send(SDL_EVENT_DROP_POSITION, 22, 40);

		//Assert
		_log.Should().Equal("enter 10,20 []", "move 11,20");
	}

	[Fact]
	public void data_that_leaves_ends_the_session()
	{
		//Act - SDL's sign for it is an end without data.
		Send(SDL_EVENT_DROP_BEGIN);
		Send(SDL_EVENT_DROP_POSITION, 20, 40);
		Send(SDL_EVENT_DROP_COMPLETE);

		//Assert
		_log.Should().Equal("enter 10,20 []", "abort");
	}

	[Fact]
	public void a_drop_enters_again_with_the_data_so_that_handlers_can_look_at_it()
	{
		//Act
		Send(SDL_EVENT_DROP_BEGIN);
		Send(SDL_EVENT_DROP_POSITION, 20, 40);
		Send(SDL_EVENT_DROP_FILE, data: Path.GetTempPath());
		Send(SDL_EVENT_DROP_COMPLETE);

		//Assert
		_log.Should().Equal("enter 10,20 []", "abort", $"enter 10,20 [{StandardDataFormats.StorageItems}]", "move 10,20", "drop 10,20");
	}

	[Fact]
	public void lines_of_text_are_one_text()
	{
		//Act
		Send(SDL_EVENT_DROP_POSITION, 2, 2);
		Send(SDL_EVENT_DROP_TEXT, data: "one");
		Send(SDL_EVENT_DROP_TEXT, data: "two");
		Send(SDL_EVENT_DROP_COMPLETE);

		//Assert
		_log.Should().Contain($"enter 1,1 [{StandardDataFormats.Text}: one\ntwo]");
	}

	[Fact]
	public void a_new_drag_ends_one_that_never_got_its_end()
	{
		//Act
		Send(SDL_EVENT_DROP_BEGIN);
		Send(SDL_EVENT_DROP_POSITION, 2, 2);
		Send(SDL_EVENT_DROP_BEGIN);
		Send(SDL_EVENT_DROP_POSITION, 4, 4);

		//Assert
		_log.Should().Equal("enter 1,1 []", "abort", "enter 2,2 []");
	}

	[Fact]
	public void nothing_happens_for_a_window_that_is_gone()
	{
		//Act
		Send(SDL_EVENT_DROP_BEGIN, windowId: 9);
		Send(SDL_EVENT_DROP_POSITION, 2, 2, windowId: 9);
		Send(SDL_EVENT_DROP_COMPLETE, windowId: 9);

		//Assert
		_log.Should().BeEmpty();
	}

	private void Send(SDL_EventType type, float x = 0, float y = 0, string? data = null, uint windowId = 1)
	{
		SDL_Event e = default;
		e.drop.type = type;
		e.drop.windowID = (SDL_WindowID)windowId;
		e.drop.x = x;
		e.drop.y = y;
		_target.Process(new SdlInputEvent(e, data));
	}

	private sealed class Session : ISdlDropSession
	{
		private readonly List<string> _log;

		internal Session(List<string> log, DataPackageView data, Point position)
		{
			_log = log;
			var formats = data.AvailableFormats.Select(format => format == StandardDataFormats.Text ? $"{format}: {data.GetTextAsync().GetResults()}" : format);
			log.Add($"enter {position.X},{position.Y} [{string.Join(", ", formats)}]");
		}

		public DataPackageOperation Move(Point position) => Log("move", position);

		public DataPackageOperation Drop(Point position) => Log("drop", position);

		public void Abort() => _log.Add("abort");

		private DataPackageOperation Log(string what, Point position)
		{
			_log.Add($"{what} {position.X},{position.Y}");
			return DataPackageOperation.Copy;
		}
	}
}
