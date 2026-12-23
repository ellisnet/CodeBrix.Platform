using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CodeBrix.Platform.ApplicationModel.DataTransfer;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Dispatching;
using CodeBrix.Sdl3;
using Windows.ApplicationModel.DataTransfer;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// The system's clipboard, through SDL.
/// </summary>
/// <remarks>
/// What this application copied is handed back to it as it is, so custom data keeps its type; other applications get the
/// formats of <see cref="SdlDataFormats"/>. SDL allows the clipboard on the main thread only.
/// </remarks>
internal sealed class SdlClipboard : IClipboardExtension
{
	private readonly SdlHost _host;

	// What this application put on the clipboard, until another application takes it over.
	private DataPackageView? _ownContent;
	private int _setCount;
	private bool _raisesContentChanged;

	/// <summary>Creates the clipboard. There is one per process.</summary>
	/// <param name="host">The host.</param>
	internal SdlClipboard(SdlHost host)
	{
		_host = host;
		host.AddEventHandler(SDL_EventType.SDL_EVENT_CLIPBOARD_UPDATE, OnUpdate);
	}

	/// <inheritdoc />
	public event EventHandler<object>? ContentChanged;

	/// <inheritdoc />
	public void StartContentChanged() => _raisesContentChanged = true;

	/// <inheritdoc />
	public void StopContentChanged() => _raisesContentChanged = false;

	/// <inheritdoc />
	public void Clear() => SetContent(new DataPackage());

	// The data lives in this process and goes with it, unless the desktop has a clipboard manager that keeps a copy.
	/// <inheritdoc />
	public void Flush()
	{
	}

	/// <inheritdoc />
	public void SetContent(DataPackage content) => _ = OnMainThread(() =>
	{
		var view = content.GetView();
		_ownContent = view.AvailableFormats.Count > 0 ? view : null;
		_ = OfferAsync(view, ++_setCount);
		return true;
	});

	/// <inheritdoc />
	public DataPackageView GetContent() => OnMainThread(() => _ownContent ?? ReadContent()).GetAwaiter().GetResult();

	private DataPackageView ReadContent()
		=> SdlDataFormats.CreatePackage(GetMimeTypes(), Read, mimeType => OnMainThread(() => Read(mimeType))).GetView();

	private void OnUpdate(SdlInputEvent e)
	{
		this.LogTrace()?.Trace($"The clipboard changed; its owner is {(e.Event.clipboard.owner ? "this application" : "another application")}.");

		if (!e.Event.clipboard.owner)
		{
			_ownContent = null;
		}

		if (_raisesContentChanged)
		{
			ContentChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	private async Task OfferAsync(DataPackageView view, int number)
	{
		try
		{
			// Done at once, unless the application gives its data through a provider that takes its time.
			var entries = await SdlDataFormats.CreateOfferAsync(view);
			if (number != _setCount)
			{
				return;
			}

			if (!(entries.Count == 0 ? (bool)SDL_ClearClipboardData() : SetData(entries)))
			{
				this.LogError()?.Error($"The clipboard could not be set: {SDL_GetError()}");
			}
		}
		catch (Exception e)
		{
			this.LogError()?.Error("The clipboard could not be set.", e);
		}
	}

	private static unsafe bool SetData(IReadOnlyList<SdlDataEntry> entries)
	{
		// SDL frees it through FreeOffer, also when it refuses the offer.
		var offer = GCHandle.Alloc(new Offer(entries));
		return SDL_SetClipboardData(&GetOfferedData, &FreeOffer, GCHandle.ToIntPtr(offer), [.. entries.Select(static entry => entry.MimeType).Distinct()]);
	}

	private static unsafe string[] GetMimeTypes()
	{
		nuint count;
		var types = SDL_GetClipboardMimeTypes(&count);
		if (types is null)
		{
			return [];
		}

		var result = new string[(int)count];
		for (var i = 0; i < result.Length; i++)
		{
			result[i] = Marshal.PtrToStringUTF8((nint)types[i]) ?? "";
		}

		SDL_free(types);
		return result;
	}

	private unsafe byte[]? Read(string mimeType)
	{
		nuint size;
		var data = SDL_GetClipboardData(mimeType, &size);
		if (data == 0)
		{
			this.LogDebug()?.Debug($"The clipboard has no data for '{mimeType}': {SDL_GetError()}");
			return null;
		}

		var bytes = new ReadOnlySpan<byte>((void*)data, checked((int)size)).ToArray();
		SDL_free(data);
		return bytes;
	}

	private Task<T> OnMainThread<T>(Func<T> action)
	{
		if (NativeDispatcher.Main.HasThreadAccess)
		{
			return Task.FromResult(action());
		}

		var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
		_host.Post(() =>
		{
			try
			{
				result.SetResult(action());
			}
			catch (Exception e)
			{
				result.SetException(e);
			}
		});
		return result.Task;
	}

	// SDL calls these two on the main thread, while it handles events.
	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static unsafe nint GetOfferedData(nint offer, byte* mimeType, nuint* size)
	{
		try
		{
			var (data, length) = ((Offer)GCHandle.FromIntPtr(offer).Target!).Get(Marshal.PtrToStringUTF8((nint)mimeType) ?? "");
			*size = length;
			return data;
		}
		catch (Exception e)
		{
			typeof(SdlClipboard).LogError()?.Error("Another application asked for the clipboard's data and it could not be made.", e);
			*size = 0;
			return 0;
		}
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static unsafe void FreeOffer(nint offer)
	{
		try
		{
			var handle = GCHandle.FromIntPtr(offer);
			((Offer)handle.Target!).Free();
			handle.Free();
		}
		catch (Exception e)
		{
			typeof(SdlClipboard).LogError()?.Error("The old clipboard data could not be freed.", e);
		}
	}

	/// <summary>The data SDL was promised, and the native copies of what was asked for already.</summary>
	private sealed unsafe class Offer(IReadOnlyList<SdlDataEntry> entries)
	{
		private readonly Dictionary<string, (nint Data, nuint Size)> _copies = new();

		internal (nint Data, nuint Size) Get(string mimeType)
		{
			if (_copies.TryGetValue(mimeType, out var copy))
			{
				return copy;
			}

			if (entries.FirstOrDefault(entry => entry.MimeType == mimeType) is not { } entry)
			{
				return default;
			}

			// SDL reads the pointer after the callback returns, so the copy lives as long as the offer.
			var bytes = entry.Bytes;
			var data = NativeMemory.Alloc((nuint)Math.Max(1, bytes.Length));
			bytes.CopyTo(new Span<byte>(data, bytes.Length));
			return _copies[mimeType] = ((nint)data, (nuint)bytes.Length);
		}

		internal void Free()
		{
			foreach (var (data, _) in _copies.Values)
			{
				NativeMemory.Free((void*)data);
			}

			_copies.Clear();
		}
	}
}
