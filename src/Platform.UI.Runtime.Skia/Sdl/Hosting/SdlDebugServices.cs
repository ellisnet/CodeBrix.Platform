#if DEBUG
using System.Globalization;
using System.Runtime.InteropServices;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.Helpers.Theming;
using CodeBrix.Sdl3;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// The script commands of <see cref="SdlDebugHooks"/> for the services: clipboard, drops, pickers, theme, launcher, text
/// input, touch, pen and OpenGL. In Debug builds only.
/// </summary>
internal static class SdlDebugServices
{
	/// <summary>Runs a command.</summary>
	/// <param name="command">Its name.</param>
	/// <param name="arguments">What follows the name.</param>
	/// <param name="window">The newest window.</param>
	/// <param name="log">Writes a line.</param>
	/// <returns>False for a name that is not one of these.</returns>
	internal static unsafe bool TryExecute(string command, string arguments, SdlWindow window, Action<string> log)
	{
		var words = arguments.Split(' ', 2);
		var rest = words.Length > 1 ? words[1] : "";
		var numbers = arguments.Split(' ').Select(static word => float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : 0).ToArray();
		switch (command)
		{
			case "copy": // text, uri, html, rtf, png, files (separated by |), custom; then the value
				Copy(words[0], rest);
				break;
			case "clear":
				Clipboard.Clear();
				break;
			case "paste": // writes what the clipboard has
				_ = DescribeAsync("clipboard", Clipboard.GetContent()!, log);
				break;
			case "clipboard": // from now on, ContentChanged
				Clipboard.ContentChanged += (_, _) => log("clipboard: changed");
				break;
			case "theme":
				log($"theme: SDL {SDL_GetSystemTheme()}, framework {SystemThemeHelper.GetSystemTheme()}, application {Application.Current.RequestedTheme}");
				break;
			case "acceptdrops": // the whole page takes drops; with "never" it refuses them
				AcceptDrops((UIElement)window.XamlRoot!.Content!, arguments != "never", log);
				break;
			case "dropevents": // SDL's own drop events, on a head that has them off
				SdlDropTarget.Attach(window.Host);
				break;
			case "drop": // x y file|text value, as SDL reports it
				Drop(window, numbers[0], numbers[1], arguments.Split(' ', 4)[2], arguments.Split(' ', 4)[3]);
				break;
			case "pick": // file, files, folder or save, then the milliseconds after which it is cancelled
				_ = PickAsync(words[0], numbers[1], log);
				break;
			case "canlaunch": // a URI
				_ = CanLaunchAsync(arguments, log);
				break;
			case "area": // the text input area SDL has
				SDL_Rect area;
				int cursor;
				_ = SDL_GetTextInputArea(window.Handle, &area, &cursor);
				log($"area: {area.x},{area.y} {area.w}x{area.h}, caret {cursor}, active {(bool)SDL_TextInputActive(window.Handle)}");
				break;
			case "compose": // text an input method has not committed; nothing for the end
				SDL_Event editing = default;
				editing.type = (uint)SDL_EventType.SDL_EVENT_TEXT_EDITING;
				editing.edit.windowID = window.WindowId;
				editing.edit.text = Native(arguments);
				editing.edit.start = editing.edit.length = -1;
				_ = SDL_PushEvent(&editing);
				break;
			case "typed": // writes the text of the focused text box
				var typed = (FocusManager.GetFocusedElement(window.XamlRoot!) as TextBox)?.Text;
				log($"typed: '{typed}' ({string.Join(' ', (typed ?? "").Select(static c => ((int)c).ToString("X4", CultureInfo.InvariantCulture)))})");
				break;
			case "focustextbox": // the first one in the page
				log($"focustextbox: {Find<TextBox>(window.XamlRoot!.Content!)?.Focus(FocusState.Programmatic)}");
				break;
			case "tap": // x y, in effective pixels, with a finger. No device sends it, so it does not come through SDL's queue
				Finger(window, SDL_EventType.SDL_EVENT_FINGER_DOWN, numbers[0], numbers[1]);
				Finger(window, SDL_EventType.SDL_EVENT_FINGER_UP, numbers[0], numbers[1]);
				break;
			case "swipe": // x y dx dy, in effective pixels, with a finger
				_ = SwipeAsync(window, numbers[0], numbers[1], numbers[2], numbers[3]);
				break;
			case "pentap": // x y, in SDL window coordinates
				Pen(window, numbers[0], numbers[1]);
				break;
			case "gl": // an off-screen OpenGL context
				DescribeOpenGL(window, log);
				break;
			default:
				return false;
		}

		return true;
	}

	private static void Copy(string kind, string value)
	{
		var package = new DataPackage();
		switch (kind)
		{
			case "text":
				package.SetText(value.Replace("\\n", "\n"));
				break;
			case "uri":
				package.SetWebLink(new Uri(value));
				break;
			case "html":
				package.SetHtmlFormat(value);
				break;
			case "rtf":
				package.SetRtf(value);
				break;
			case "png":
				package.SetBitmap(Windows.Storage.Streams.RandomAccessStreamReference.CreateFromFile(StorageFile.GetFileFromPath(value)));
				break;
			case "files":
				package.SetStorageItems(SdlDataFormats.ToStorageItems(value.Split('|')));
				break;
			case "custom":
				package.SetData("application/x-codebrix-test", value);
				break;
		}

		Clipboard.SetContent(package);
	}

	private static async Task DescribeAsync(string what, DataPackageView data, Action<string> log)
	{
		try
		{
			log($"{what}: formats [{string.Join(", ", data.AvailableFormats.Order(StringComparer.Ordinal))}]");
			if (data.Contains(StandardDataFormats.Text))
			{
				log($"{what}: text '{(await data.GetTextAsync()).Replace("\n", "\\n")}'");
			}

			if (data.Contains(StandardDataFormats.Html))
			{
				log($"{what}: html '{await data.GetHtmlFormatAsync()}'");
			}

			if (data.Contains(StandardDataFormats.StorageItems))
			{
				log($"{what}: files [{string.Join(", ", (await data.GetStorageItemsAsync()).Select(static item => $"{item.GetType().Name} {item.Path}"))}]");
			}

			if (data.Contains(StandardDataFormats.Bitmap))
			{
				using var stream = await (await data.GetBitmapAsync()).OpenReadAsync();
				using var bytes = new MemoryStream();
				await stream.AsStreamForRead().CopyToAsync(bytes);
				using var bitmap = CodeBrix.GraphicsCore.Skia.GfxBitmap.Decode(bytes.ToArray());
				log($"{what}: bitmap of {bytes.Length} bytes, {bitmap?.Width}x{bitmap?.Height}");
			}

			if (data.Contains("application/x-codebrix-test"))
			{
				var custom = await data.GetDataAsync("application/x-codebrix-test");
				log($"{what}: custom {custom.GetType().Name} '{(custom is byte[] raw ? System.Text.Encoding.UTF8.GetString(raw) : custom)}'");
			}
		}
		catch (Exception e)
		{
			log($"{what}: {e}");
		}
	}

	private static void AcceptDrops(UIElement element, bool accepts, Action<string> log)
	{
		element.AllowDrop = true;
		element.DragEnter += (_, e) => Report("enter", e);
		element.DragOver += (_, e) =>
		{
			// As applications do it: look at the data first.
			e.AcceptedOperation = accepts && e.DataView.AvailableFormats.Count > 0 ? DataPackageOperation.Copy : DataPackageOperation.None;
			Report("over", e);
		};
		element.DragLeave += (_, e) => Report("leave", e);
		element.Drop += (_, e) =>
		{
			Report("drop", e);
			_ = DescribeAsync("dropped", e.DataView, log);
		};

		void Report(string what, DragEventArgs e) => log($"drag {what}: at {e.GetPosition(element)}, {e.DataView.AvailableFormats.Count} formats, accepts {e.AcceptedOperation}");
	}

	private static unsafe void Drop(SdlWindow window, float x, float y, string kind, string value)
	{
		Push(SDL_EventType.SDL_EVENT_DROP_BEGIN, null);
		Push(SDL_EventType.SDL_EVENT_DROP_POSITION, null);
		Push(kind == "file" ? SDL_EventType.SDL_EVENT_DROP_FILE : SDL_EventType.SDL_EVENT_DROP_TEXT, value);
		Push(SDL_EventType.SDL_EVENT_DROP_COMPLETE, null);

		void Push(SDL_EventType type, string? data)
		{
			SDL_Event e = default;
			e.drop.type = type;
			e.drop.windowID = window.WindowId;
			e.drop.x = x;
			e.drop.y = y;
			e.drop.data = data is null ? null : Native(data);
			_ = SDL_PushEvent(&e);
		}
	}

	private static async Task PickAsync(string kind, float cancelAfterMs, Action<string> log)
	{
		try
		{
			using var cancellation = new CancellationTokenSource((int)cancelAfterMs);
			var watch = System.Diagnostics.Stopwatch.StartNew();
			object? result;
			switch (kind)
			{
				case "folder":
					var folders = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
					folders.FileTypeFilter.Add("*");
					result = await folders.PickSingleFolderAsync().AsTask(cancellation.Token);
					break;
				case "save":
					var save = new FileSavePicker { SuggestedFileName = "My Document", CommitButtonText = "Keep it" };
					save.FileTypeChoices.Add("Text", [".txt", ".md"]);
					result = await save.PickSaveFileAsync().AsTask(cancellation.Token);
					break;
				default:
					var open = new FileOpenPicker { CommitButtonText = "Take it" };
					open.FileTypeFilter.Add(".png");
					open.FileTypeFilter.Add(".txt");
					result = kind == "files"
						? (await open.PickMultipleFilesAsync().AsTask(cancellation.Token)).Count
						: await open.PickSingleFileAsync().AsTask(cancellation.Token);
					break;
			}

			log($"pick {kind}: {(result as IStorageItem)?.Path ?? result ?? "nothing"} after {watch.ElapsedMilliseconds} ms");
		}
		catch (Exception e)
		{
			log($"pick {kind}: {e.GetType().Name}: {e.Message}");
		}
	}

	private static async Task CanLaunchAsync(string uri, Action<string> log)
		=> log($"canlaunch {uri}: {await Windows.System.Launcher.QueryUriSupportAsync(new Uri(uri), Windows.System.LaunchQuerySupportType.Uri)}");

	private static async Task SwipeAsync(SdlWindow window, float x, float y, float dx, float dy)
	{
		const int steps = 20;
		Finger(window, SDL_EventType.SDL_EVENT_FINGER_DOWN, x, y);
		for (var i = 1; i <= steps; i++)
		{
			await Task.Delay(16);
			Finger(window, SDL_EventType.SDL_EVENT_FINGER_MOTION, x + (dx * i / steps), y + (dy * i / steps));
		}

		Finger(window, SDL_EventType.SDL_EVENT_FINGER_UP, x + dx, y + dy);
	}

	private static void Finger(SdlWindow window, SDL_EventType type, float x, float y)
	{
		var size = window.Units.RawToEffective(window.ClientSize);
		window.Pointer!.RaiseTouch(new SDL_TouchFingerEvent
		{
			type = type,
			timestamp = SDL_GetTicksNS(),
			touchID = (SDL_TouchID)77,
			fingerID = (SDL_FingerID)1,
			windowID = window.WindowId,
			x = (float)(x / size.Width),
			y = (float)(y / size.Height),
		});
	}

	private static unsafe void Pen(SdlWindow window, float x, float y)
	{
		SDL_Event e = default;
		e.pmotion.timestamp = SDL_GetTicksNS();
		e.pmotion.windowID = window.WindowId;
		e.pmotion.which = (SDL_PenID)5;
		e.pmotion.pen_state = SDL_PenInputFlags.SDL_PEN_INPUT_IN_PROXIMITY;
		e.pmotion.x = x;
		e.pmotion.y = y;
		e.pmotion.type = SDL_EventType.SDL_EVENT_PEN_MOTION;
		_ = SDL_PushEvent(&e);

		// The members up to the position are at the same place in the touch event.
		e.ptouch.type = SDL_EventType.SDL_EVENT_PEN_DOWN;
		e.ptouch.pen_state |= SDL_PenInputFlags.SDL_PEN_INPUT_DOWN;
		e.ptouch.down = true;
		_ = SDL_PushEvent(&e);
		e.ptouch.type = SDL_EventType.SDL_EVENT_PEN_UP;
		e.ptouch.pen_state = SDL_PenInputFlags.SDL_PEN_INPUT_IN_PROXIMITY;
		e.ptouch.down = false;
		_ = SDL_PushEvent(&e);

		SDL_Event away = default;
		away.pproximity.type = SDL_EventType.SDL_EVENT_PEN_PROXIMITY_OUT;
		away.pproximity.windowID = window.WindowId;
		away.pproximity.which = (SDL_PenID)5;
		_ = SDL_PushEvent(&away);
	}

	private static unsafe void DescribeOpenGL(SdlWindow window, Action<string> log)
	{
		if (!ApiExtensibility.CreateInstance<INativeOpenGLWrapper>(window.XamlRoot!, out var wrapper))
		{
			log("gl: not registered");
			return;
		}

		using (wrapper)
		{
			using (wrapper.MakeCurrent())
			{
				var getString = (delegate* unmanaged[Cdecl]<uint, byte*>)wrapper.GetProcAddress("glGetString");
				log($"gl: {wrapper.GetType().Name}, ES {wrapper.UsesGles}, version '{Text(0x1F02)}', renderer '{Text(0x1F01)}', shading language '{Text(0x8B8C)}'");

				string? Text(uint name) => Marshal.PtrToStringUTF8((nint)getString(name));
			}
		}
	}

	private static T? Find<T>(DependencyObject parent)
		where T : class, DependencyObject
	{
		for (var i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
		{
			var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, i);
			if ((child as T ?? Find<T>(child)) is { } found)
			{
				return found;
			}
		}

		return null;
	}

	// SDL keeps the pointer until the event is handled, so it is never freed.
	private static unsafe byte* Native(string text)
	{
		var bytes = System.Text.Encoding.UTF8.GetBytes(text + "\0");
		var copy = (byte*)NativeMemory.Alloc((nuint)bytes.Length);
		bytes.CopyTo(new Span<byte>(copy, bytes.Length));
		return copy;
	}
}
#endif
