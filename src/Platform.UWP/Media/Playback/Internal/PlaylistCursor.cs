#if __CROSSRUNTIME__ && !__NETSTD_REFERENCE__
#nullable enable

using Windows.Media.Playback;

namespace CodeBrix.Platform.Media.Playback;

/// <summary>
/// Which item of a <see cref="MediaPlaybackList"/> is the current one, and which comes next. The playback engines share it.
/// </summary>
/// <remarks>
/// It holds on to the item, not only to its place, because an application may add and remove items while the list plays.
/// </remarks>
internal sealed class PlaylistCursor
{
	private readonly MediaPlaybackList _list;

	// The place of the current item when it was last looked up; -1 before the first item.
	private int _index;
	private int _failuresInARow;

	/// <summary>Creates a cursor at the first item.</summary>
	/// <param name="list">The list.</param>
	internal PlaylistCursor(MediaPlaybackList list)
	{
		_list = list;
		_index = -1;
		MoveNext(wrap: false);
	}

	/// <summary>Gets the current item, or null when the list had none yet.</summary>
	internal MediaPlaybackItem? Current { get; private set; }

	/// <summary>Moves to the item after the current one.</summary>
	/// <param name="wrap">Whether the first item comes after the last one.</param>
	/// <returns>False, and the current item stays, when no item comes next.</returns>
	internal bool MoveNext(bool wrap)
	{
		_failuresInARow = 0;
		return MoveNextCore(wrap);
	}

	/// <summary>Moves to the item after the current one, because the current one cannot be played.</summary>
	/// <param name="wrap">Whether the first item comes after the last one.</param>
	/// <returns>
	/// False when no item comes next, or when as many items as the list has have failed one after the other: a list that
	/// repeats and has nothing to play would never stop.
	/// </returns>
	internal bool MoveNextAfterFailure(bool wrap)
	{
		_failuresInARow++;
		return _failuresInARow < _list.Items.Count && MoveNextCore(wrap);
	}

	/// <summary>Moves to the item before the current one.</summary>
	/// <returns>False, and the current item stays, when it is the first.</returns>
	internal bool MovePrevious()
	{
		_failuresInARow = 0;
		FindCurrent();
		return MoveTo(_index - 1);
	}

	private bool MoveNextCore(bool wrap)
	{
		// The item that followed a removed one has taken its place.
		var next = FindCurrent() ? _index + 1 : _index;
		return MoveTo(wrap && next >= _list.Items.Count ? 0 : next);
	}

	private bool MoveTo(int index)
	{
		if (index < 0 || index >= _list.Items.Count)
		{
			return false;
		}

		_index = index;
		Current = _list.Items[index];
		return true;
	}

	/// <summary>Finds the place the current item has now. Returns false when the item is not in the list any more.</summary>
	private bool FindCurrent()
	{
		if (Current is null)
		{
			_index = 0;
			return false;
		}

		// An item can be in the list more than once, so its last place comes first.
		if (_index < _list.Items.Count && ReferenceEquals(_list.Items[_index], Current))
		{
			return true;
		}

		var index = _list.Items.IndexOf(Current);
		if (index >= 0)
		{
			_index = index;
		}

		return index >= 0;
	}
}
#endif
