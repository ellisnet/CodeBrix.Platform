using System.Runtime.InteropServices;

using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;

namespace CodeBrix.Platform.UI.Runtime.Skia.MacOS; //Was previously: Uno.UI.Runtime.Skia.MacOS

/// <summary>
/// The functions of <c>libCodeBrixNativeMac.dylib</c>. Its menu functions are in <see cref="NativeMenus"/>.
/// </summary>
internal static partial class NativeCodeBrix
{
	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	[return: MarshalAs(UnmanagedType.I1)]
	internal static partial bool codebrix_application_set_name(string name);

	// Commented out: the native function used non-public macOS API (App Review guideline 2.5.1), and is commented out too.
	// See the note in PlatformNativeMac/PlatformNativeMac/CDBRXApplication.m.
	//[LibraryImport("libCodeBrixNativeMac.dylib")]
	//internal static partial void codebrix_application_update_running_name();

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void codebrix_application_set_badge(string badge);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	[return: MarshalAs(UnmanagedType.I1)]
	internal static partial bool codebrix_application_open_url(string url);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	[return: MarshalAs(UnmanagedType.I1)]
	internal static partial bool codebrix_application_query_url_support(string url);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	[return: MarshalAs(UnmanagedType.I1)]
	internal static partial bool codebrix_application_is_bundled();

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_window_set_maximizable(nint window, [MarshalAs(UnmanagedType.I1)] bool isMaximizable);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_window_set_minimizable(nint window, [MarshalAs(UnmanagedType.I1)] bool isMinimizable);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_window_get_frame_size(nint window, out double width, out double height);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	[return: MarshalAs(UnmanagedType.I1)]
	internal static partial bool codebrix_window_clip_svg(nint window, string? svg);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static unsafe partial void codebrix_set_picker_callback(delegate* unmanaged[Cdecl]<long, sbyte**, int, void> callback);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void codebrix_pick_single_folder(nint window, long context, string? prompt, string? identifier, int suggestedStartLocation);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void codebrix_pick_single_file(nint window, long context, string? prompt, string? identifier, int suggestedStartLocation,
		string[] filters, int filterSize);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void codebrix_pick_multiple_files(nint window, long context, string? prompt, string? identifier, int suggestedStartLocation,
		string[] filters, int filterSize);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void codebrix_pick_save_file(nint window, long context, string? prompt, string? identifier, string? suggestedFileName, int suggestedStartLocation,
		string[] filters, int filterSize);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial nint codebrix_native_create_sample(nint window, string text);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_native_arrange(nint element, double arrangeLeft, double arrangeTop, double arrangeWidth, double arrangeHeight);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_native_attach(nint element);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_native_detach(nint element);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	[return: MarshalAs(UnmanagedType.I1)]
	internal static partial bool codebrix_native_is_attached(nint element);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_native_set_opacity(nint element, double opacity);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_native_measure(nint element, double childWidth, double childHeight, double availableWidth, double availableHeight, out double width, out double height);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_native_dispose(nint element);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	[return: MarshalAs(UnmanagedType.I1)]
	internal static partial bool codebrix_native_has_focus(nint window);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_native_resign_focus(nint window);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static unsafe partial void codebrix_set_execute_callback(delegate* unmanaged[Cdecl]<IntPtr, sbyte*, sbyte*, void> callback);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static unsafe partial void codebrix_set_invoke_callback(delegate* unmanaged[Cdecl]<IntPtr, sbyte*, sbyte*, void> callback);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static unsafe partial void codebrix_set_webview_navigation_callbacks(
		delegate* unmanaged[Cdecl]<IntPtr, sbyte*, int> starting,
		delegate* unmanaged[Cdecl]<IntPtr, sbyte*, void> finishing,
		delegate* unmanaged[Cdecl]<IntPtr, long, void> notification,
		delegate* unmanaged[Cdecl]<IntPtr, sbyte*, void> receiveWebMessage,
		delegate* unmanaged[Cdecl]<IntPtr, sbyte*, CoreWebView2WebErrorStatus, void> failing
		);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static unsafe partial void codebrix_set_webview_new_window_requested_callback(
		delegate* unmanaged[Cdecl]<nint, sbyte*, sbyte*, int> callback
	);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static unsafe partial void codebrix_set_webview_unsupported_scheme_identified_callback(delegate* unmanaged[Cdecl]<IntPtr, sbyte*, int> callback);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static unsafe partial void codebrix_set_webview_download_callbacks(
		delegate* unmanaged[Cdecl]<IntPtr, IntPtr, sbyte*, sbyte*, sbyte*, long, sbyte*, void> starting,
		delegate* unmanaged[Cdecl]<IntPtr, long, long, void> progress,
		delegate* unmanaged[Cdecl]<IntPtr, int, int, sbyte*, void> finished);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void codebrix_webview_download_set_destination(nint download, string path);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_webview_download_cancel(nint download);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial nint codebrix_webview_create(nint window, string ok, string cancel);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial string codebrix_webview_get_title(nint webview);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	[return: MarshalAs(UnmanagedType.I1)]
	internal static partial bool codebrix_webview_can_go_back(nint webview);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	[return: MarshalAs(UnmanagedType.I1)]
	internal static partial bool codebrix_webview_can_go_forward(nint webview);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_webview_go_back(nint webview);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_webview_go_forward(nint webview);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void codebrix_webview_navigate(nint webview, string? url, string? headers);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void codebrix_webview_load_html(nint webview, string? html);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_webview_reload(nint webview);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_webview_stop(nint webview);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void codebrix_webview_execute_script(nint webview, nint handle, string javascript);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void codebrix_webview_invoke_script(nint webview, nint handle, string javascript);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_webview_set_scrolling_enabled(nint webview, [MarshalAs(UnmanagedType.I1)] bool enabled);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void codebrix_webview_set_user_agent(nint webview, string? userAgent);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static unsafe partial void codebrix_mediaplayer_set_callbacks(
		delegate* unmanaged[Cdecl]<IntPtr, double, void> periodicPositionUpdate,
		delegate* unmanaged[Cdecl]<IntPtr, double, void> onRateChanged,
		delegate* unmanaged[Cdecl]<IntPtr, double, double, void> onVideoDimensionChanged,
		delegate* unmanaged[Cdecl]<IntPtr, double, void> onDurationChanged,
		delegate* unmanaged[Cdecl]<IntPtr, double, void> onReadyToPlay,
		delegate* unmanaged[Cdecl]<IntPtr, double, void> onBufferingProgressChanged,
		delegate* unmanaged[Cdecl]<IntPtr, void> onMediaOpened,
		delegate* unmanaged[Cdecl]<IntPtr, void> onMediaEnded,
		delegate* unmanaged[Cdecl]<IntPtr, void> onMediaFailed,
		delegate* unmanaged[Cdecl]<IntPtr, void> onMediaStalled
		);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial nint codebrix_mediaplayer_create();

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_mediaplayer_set_notifications(nint media);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	[return: MarshalAs(UnmanagedType.I1)]
	internal static partial bool codebrix_mediaplayer_is_video(nint media);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial double codebrix_mediaplayer_get_current_time(nint media);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_mediaplayer_set_current_time(nint media, double seconds);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial float codebrix_mediaplayer_get_rate(nint media);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_mediaplayer_set_rate(nint media, float rate);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void codebrix_mediaplayer_set_source_path(nint media, string path);

	[LibraryImport("libCodeBrixNativeMac.dylib", StringMarshalling = StringMarshalling.Utf8)]
	internal static partial void codebrix_mediaplayer_set_source_uri(nint media, string uri);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_mediaplayer_set_stretch(nint media, Stretch stretch);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_mediaplayer_set_volume(nint media, float volume);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_mediaplayer_pause(nint media);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_mediaplayer_play(nint media);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_mediaplayer_stop(nint media);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_mediaplayer_toggle_mute(nint media);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_mediaplayer_step_by(nint media, int frames);

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial nint codebrix_mediaplayer_create_view();

	[LibraryImport("libCodeBrixNativeMac.dylib")]
	internal static partial void codebrix_mediaplayer_set_view(nint media, nint view, nint window);
}
