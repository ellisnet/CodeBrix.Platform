#nullable enable

using System;
using System.Threading;
using CodeBrix.VideoPlayback;
using CodeBrix.VideoPlayback.Chapters;
using CodeBrix.VideoPlayback.Playback;

namespace CodeBrix.Platform.UI.VideoPlay.Internal;

/// <summary>What a playback session reports to the element that plays it, on whichever of its threads noticed it.</summary>
internal interface IVideoSessionListener
{
	/// <summary>The media is open.</summary>
	void OnSessionMediaOpened();

	/// <summary>The end was reached.</summary>
	void OnSessionPlaybackEnded();

	/// <summary>The media could not be played.</summary>
	/// <param name="e">What the session says about it.</param>
	void OnSessionMediaFailed(MediaFailedEventArgs e);

	/// <summary>Other captions are showing.</summary>
	void OnSessionCaptionCuesChanged();

	/// <summary>Another chapter is playing.</summary>
	/// <param name="e">The chapters.</param>
	void OnSessionChapterChanged(ChapterChangedEventArgs e);
}

/// <summary>
/// The playback session of one element, closed at the latest when the element is collected. An open session has threads
/// that run until it is closed, so it is never collected by itself, and its event handlers would keep the element and the
/// page around it. The session therefore knows its listener only weakly, and this object, which nothing but the element
/// refers to, closes the session in its finalizer.
/// </summary>
internal sealed class VideoSessionOwner : IDisposable
{
	private readonly Relay _relay;
	private int _isClosed;

	/// <summary>Creates a session that reports to a listener.</summary>
	/// <param name="listener">The element; it must be the only one to hold this object.</param>
	internal VideoSessionOwner(IVideoSessionListener listener)
	{
		Session = new VideoPlaybackSession();
		_relay = new Relay(Session, listener);
	}

	/// <summary>Closes the session of an element that was left without a call of its Close.</summary>
	~VideoSessionOwner()
	{
		if (Session is { } session && Interlocked.Exchange(ref _isClosed, 1) == 0)
		{
			// Closing waits for the session's threads, and the finalizer thread must not wait.
			ThreadPool.UnsafeQueueUserWorkItem(static abandoned => Close(abandoned), session, preferLocal: false);
		}
	}

	/// <summary>The session.</summary>
	internal VideoPlaybackSession Session { get; }

	/// <summary>The listener hears nothing more; the session stays as it is.</summary>
	internal void StopListening() => _relay.Detach();

	/// <summary>Closes the session now. Its listener hears nothing more.</summary>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _isClosed, 1) != 0)
		{
			return;
		}

		GC.SuppressFinalize(this);
		_relay.Detach();
		Session.Dispose();
	}

	private static void Close(VideoPlaybackSession session)
	{
		try
		{
			session.Dispose();
		}
		catch (Exception e) when (e is not OutOfMemoryException)
		{
			// Nobody is left who could be told.
		}
	}

	private sealed class Relay
	{
		private readonly VideoPlaybackSession _session;
		private readonly WeakReference<IVideoSessionListener> _listener;

		internal Relay(VideoPlaybackSession session, IVideoSessionListener listener)
		{
			_session = session;
			_listener = new WeakReference<IVideoSessionListener>(listener);
			session.MediaOpened += OnMediaOpened;
			session.PlaybackEnded += OnPlaybackEnded;
			session.MediaFailed += OnMediaFailed;
			session.CaptionCuesChanged += OnCaptionCuesChanged;
			session.ChapterChanged += OnChapterChanged;
		}

		internal void Detach()
		{
			_session.MediaOpened -= OnMediaOpened;
			_session.PlaybackEnded -= OnPlaybackEnded;
			_session.MediaFailed -= OnMediaFailed;
			_session.CaptionCuesChanged -= OnCaptionCuesChanged;
			_session.ChapterChanged -= OnChapterChanged;
		}

		private IVideoSessionListener? Listener => _listener.TryGetTarget(out var listener) ? listener : null;

		private void OnMediaOpened(object? sender, EventArgs e) => Listener?.OnSessionMediaOpened();

		private void OnPlaybackEnded(object? sender, EventArgs e) => Listener?.OnSessionPlaybackEnded();

		private void OnMediaFailed(object? sender, MediaFailedEventArgs e) => Listener?.OnSessionMediaFailed(e);

		private void OnCaptionCuesChanged(object? sender, EventArgs e) => Listener?.OnSessionCaptionCuesChanged();

		private void OnChapterChanged(object? sender, ChapterChangedEventArgs e) => Listener?.OnSessionChapterChanged(e);
	}
}
