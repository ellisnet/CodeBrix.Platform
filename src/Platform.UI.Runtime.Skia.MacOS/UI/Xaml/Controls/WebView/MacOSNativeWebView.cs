#nullable enable

using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.ApplicationModel.Resources;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Dispatching;
using CodeBrix.Platform.UI.Xaml.Controls;

namespace CodeBrix.Platform.UI.Runtime.Skia.MacOS; //Was previously: Uno.UI.Runtime.Skia.MacOS

internal class MacOSNativeWebView : MacOSNativeElement, INativeWebView, INativeWebViewMessaging
{
	private readonly MacOSNativeWindow _window;
	private readonly CoreWebView2 _owner;
	private readonly nint _webview;
	private string _previousTitle;
	private bool _isHistoryChangeQueued;
	private bool _isCancelling;
	private string? _lastHtmlContent;

	// What WebKit told, in order, and the application was not told yet.
	private readonly Queue<Action> _deferred = new();
	private bool _isDisposed;

	private const string OkResourceKey = "WebView_Ok";
	private const string CancelResourceKey = "WebView_Cancel";

	private readonly string OkString;
	private readonly string CancelString;

	public MacOSNativeWebView(MacOSNativeWindow window, CoreWebView2 owner)
	{
		_window = window;
		_owner = owner;

		// logic adapted from uno/src/Uno.UI/UI/Xaml/Controls/WebView/Native/iOSmacOS/CodeBrixWKWebView.iOSmacOS.cs
		var resourceLoader = ResourceLoader.GetForCurrentView();
		var ok = resourceLoader.GetString("OkResourceKey");
		var cancel = resourceLoader.GetString("CancelResourceKey");

		if (CultureInfo.CurrentCulture.TwoLetterISOLanguageName == "en")
		{
			if (ok == $"[{OkResourceKey}]")
			{
				ok = "OK";
			}
			if (cancel == $"[{CancelResourceKey}]")
			{
				cancel = "Cancel";
			}
		}

		// Set strings with fallback to default English
		OkString = !string.IsNullOrEmpty(ok) ? ok : "OK";
		CancelString = !string.IsNullOrEmpty(cancel) ? cancel : "Cancel";

		_webview = NativeCodeBrix.codebrix_webview_create(_window.Handle, OkString, CancelString);
		NativeHandle = _webview;

		Unloaded += (s, e) =>
		{
			_webViews.Remove(NativeHandle);

			// The native view is gone, and what is deferred would read from it.
			_isDisposed = true;
			_deferred.Clear();
		};

		_webViews.Add(NativeHandle, new WeakReference<MacOSNativeWebView>(this));

		_previousTitle = "";
	}

	public string DocumentTitle => NativeCodeBrix.codebrix_webview_get_title(_webview);

	public async Task<string?> ExecuteScriptAsync(string script, CancellationToken token)
	{
		var executedScript = string.Format(CultureInfo.InvariantCulture, "javascript:{0}", script);

		if (this.Log().IsEnabled(LogLevel.Debug))
		{
			this.Log().Debug($"ExecuteScriptAsync: {executedScript}");
		}

		// The caller goes on through the dispatcher, not inside WebKit's callback.
		var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using (token.Register(() => tcs.TrySetCanceled()))
		{
			var handle = GCHandle.Alloc(tcs);
			NativeCodeBrix.codebrix_webview_execute_script(_webview, GCHandle.ToIntPtr(handle), script);
		}

		return await tcs.Task;
	}

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	static internal unsafe void ExecuteScriptCallback(IntPtr handle, sbyte* result, sbyte* error)
	{
		CompleteScript(handle, result, error);
	}

	private static unsafe void CompleteScript(nint handle, sbyte* result, sbyte* error)
	{
		var gch = GCHandle.FromIntPtr(handle);
		var tcs = gch.Target as TaskCompletionSource<string?>;
		if (tcs is null)
		{
			typeof(MacOSNativeWebView).Log().Error("GCHandle returning a null TaskCompletionSource");
		}
		else if (error is not null)
		{
			tcs.TrySetException(new InvalidOperationException(new string(error)));
		}
		else
		{
			var s = result == null ? null : new string(result);
			tcs.TrySetResult(s);
		}
		gch.Free();
	}

	public void GoBack() => NativeCodeBrix.codebrix_webview_go_back(_webview);

	public void GoForward() => NativeCodeBrix.codebrix_webview_go_forward(_webview);

	public async Task<string?> InvokeScriptAsync(string script, string[]? arguments, CancellationToken token)
	{
		var javascript = string.Empty;
		if (arguments is null || arguments.Length == 0)
		{
			javascript = "javascript:" + script;
		}
		else
		{
			var argumentString = WebView.ConcatenateJavascriptArguments(arguments);
			javascript = string.Format(CultureInfo.InvariantCulture, "javascript:{0}(\"{1}\")", script, argumentString);
		}

		if (this.Log().IsEnabled(LogLevel.Debug))
		{
			this.Log().Debug($"InvokeScriptAsync: {javascript}");
		}

		var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using (token.Register(() => tcs.TrySetCanceled()))
		{
			var handle = GCHandle.Alloc(tcs);
			NativeCodeBrix.codebrix_webview_invoke_script(_webview, GCHandle.ToIntPtr(handle), javascript);
			return await tcs.Task;
		}
	}

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	// note: cannot use `string` in the signature since it's not blittable
	static internal unsafe void InvokeScriptCallback(nint handle, sbyte* result, sbyte* error)
	{
		CompleteScript(handle, result, error);
	}

	public void ProcessNavigation(Uri uri)
	{
		_lastHtmlContent = null;
		string? url = null;

		if (uri.Scheme.Equals("local", StringComparison.OrdinalIgnoreCase))
		{
			var baseUrl = NativeCodeBrix.codebrix_application_is_bundled() ? "[BundlePath]" : AppDomain.CurrentDomain.BaseDirectory;
			url = $"file://{baseUrl}{uri.PathAndQuery}";
		}
		else if (_owner.HostToFolderMap.TryGetValue(uri.Host.ToLowerInvariant(), out var folderName))
		{
			var relativePath = uri.PathAndQuery;
			var sep = relativePath.StartsWith('/') ? "" : "/";
			var baseUrl = NativeCodeBrix.codebrix_application_is_bundled() ? "[ResourcePath]" : AppDomain.CurrentDomain.BaseDirectory;
			url = $"file://{baseUrl}{folderName}{sep}{relativePath}";
		}
		else
		{
			url = uri.AbsoluteUri;
		}

		NativeCodeBrix.codebrix_webview_navigate(_webview, url, null);
	}

	public void ProcessNavigation(string html)
	{
		if (this.Log().IsEnabled(LogLevel.Debug))
		{
			this.Log().Debug($"LoadHtmlString: {html}");
		}

		_lastHtmlContent = html;
		NativeCodeBrix.codebrix_webview_load_html(_webview, html);
	}

	public void ProcessNavigation(HttpRequestMessage httpRequestMessage)
	{
		_lastHtmlContent = null;
		if (httpRequestMessage == null)
		{
			this.Log().Warn("HttpRequestMessage is null. Please make sure the http request is complete.");
			return;
		}

		var url = httpRequestMessage.RequestUri?.ToString();
		if (url is not null)
		{
			var headers = JsonSerializer.Serialize(httpRequestMessage.Headers);
			NativeCodeBrix.codebrix_webview_navigate(_webview, url, headers);
		}
	}

	public void Reload()
	{
		if (_lastHtmlContent != null)
		{
			if (this.Log().IsEnabled(LogLevel.Debug))
			{
				this.Log().Debug($"Reloading cached HTML content");
			}
			NativeCodeBrix.codebrix_webview_load_html(_webview, _lastHtmlContent);
		}
		else
		{
			NativeCodeBrix.codebrix_webview_reload(_webview);
		}
	}

	public void SetScrollingEnabled(bool isScrollingEnabled)
	{
		NativeCodeBrix.codebrix_webview_set_scrolling_enabled(_webview, isScrollingEnabled);
	}

	public void SetUserAgent(string userAgent)
	{
		try
		{
			// null restores WKWebView's default User-Agent.
			NativeCodeBrix.codebrix_webview_set_user_agent(_webview, string.IsNullOrEmpty(userAgent) ? null : userAgent);
		}
		catch (EntryPointNotFoundException e)
		{
			// A libCodeBrixNativeMac.dylib from before the User-Agent API was added.
			if (this.Log().IsEnabled(LogLevel.Warning))
			{
				this.Log().Warn($"Setting the WebView User-Agent requires an updated libCodeBrixNativeMac.dylib: {e.Message}");
			}
		}
	}

	public void Stop() => NativeCodeBrix.codebrix_webview_stop(_webview);

	/// <summary>
	/// Delivers CoreWebView2.PostWebMessageAsString / PostWebMessageAsJson to the page's window.chrome.webview 'message'
	/// listeners by evaluating a delivery script (<see cref="WebViewScripts"/>; the payload is only ever a JSON string
	/// literal in it). The listeners come from the document-start scripts libCodeBrixNativeMac.dylib installs; a page
	/// whose message channel does not exist yet - or a dylib built before those scripts - drops the message, with a
	/// Debug log line.
	/// </summary>
	/// <param name="payload">The string, or the JSON text when <paramref name="isJson"/> is true.</param>
	/// <param name="isJson">Whether <paramref name="payload"/> is JSON (the page receives the parsed value).</param>
	/// <exception cref="ArgumentException"><paramref name="isJson"/> is true and <paramref name="payload"/> is not valid JSON.</exception>
	public void PostWebMessage(string payload, bool isJson)
	{
		var script = isJson ? WebViewScripts.JsonMessageDelivery(payload) : WebViewScripts.StringMessageDelivery(payload);
		_ = DeliverWebMessageAsync(script);
	}

	private async Task DeliverWebMessageAsync(string script)
	{
		try
		{
			var listeners = await ExecuteScriptAsync(script, CancellationToken.None);
			if (listeners == WebViewScripts.NoChannelResult && this.Log().IsEnabled(LogLevel.Debug))
			{
				this.Log().Debug("A web message was dropped: the page's message channel is not set up yet (posted before the document-start script ran).");
			}
		}
		catch (Exception e)
		{
			if (this.Log().IsEnabled(LogLevel.Debug))
			{
				this.Log().Debug($"A web message could not be delivered: {e.Message}");
			}
		}
	}

	private static readonly Dictionary<nint, WeakReference<MacOSNativeWebView>> _webViews = [];

	private static MacOSNativeWebView? GetWebView(nint handle)
	{
		if (_webViews.TryGetValue(handle, out var weak))
		{
			weak.TryGetTarget(out var webview);
			return webview;
		}

		if (typeof(MacOSNativeWebView).Log().IsEnabled(LogLevel.Error))
		{
			typeof(MacOSNativeWebView).Log().Error($"Could not map handle 0x{handle:X} to a managed MacOSNativeWebView");
		}
		return null;
	}

	/// <summary>
	/// Tells the application something later, from the dispatcher: WebKit calls from inside SDL's event pump, and the
	/// application must not run there.
	/// </summary>
	private void Defer(Action action)
	{
		if (_isDisposed)
		{
			return;
		}

		_deferred.Enqueue(action);
		NativeDispatcher.Main.Enqueue(RunDeferred);
	}

	private void RunDeferred()
	{
		while (_deferred.TryDequeue(out var action))
		{
			action();
		}
	}

	/// <summary>
	/// Asks the application something WebKit waits for, which cannot be deferred. What it was not told yet comes first, so
	/// it hears everything in order.
	/// </summary>
	private T Ask<T>(Func<T> question, T otherwise)
	{
		try
		{
			using var synchronizationContext = NativeDispatcher.Main.SynchronizationContext.Apply();
			RunDeferred();
			return question();
		}
		catch (Exception e)
		{
			Application.Current.RaiseRecoverableUnhandledException(e);
			return otherwise;
		}
	}

	private void SetHistoryProperties()
	{
		_owner.SetHistoryProperties(
			NativeCodeBrix.codebrix_webview_can_go_back(_webview),
			NativeCodeBrix.codebrix_webview_can_go_forward(_webview));
	}

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	internal static unsafe int NavigationStartingCallback(nint handle, sbyte* url)
	{
		var webview = GetWebView(handle);
		if (webview is not null)
		{
			var s = url == null ? null : new string(url);
			if (Uri.TryCreate(s, UriKind.Absolute, out var uri))
			{
				return webview.Ask(() =>
				{
					webview._isCancelling = false;
					webview.SetHistoryProperties();
					webview._owner.RaiseNavigationStarting(uri, out var cancel);

					if (cancel)
					{
						webview._isCancelling = true;
						webview.Stop();
					}
					return cancel ? 0 : 1;
				}, otherwise: 1);
			}
		}
		else if (typeof(MacOSNativeWebView).Log().IsEnabled(LogLevel.Warning))
		{
			typeof(MacOSNativeWebView).Log().Warn($"MacOSNativeWebView.NavigationStartingCallback could not map 0x{handle:X} with an WKWebView");
		}
		return 1;
	}

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	internal static unsafe void NavigationFinishingCallback(nint handle, sbyte* url)
	{
		var webview = GetWebView(handle);
		if (webview is not null)
		{
			var s = url == null ? null : new string(url);
			webview.Defer(() =>
			{
				webview.SetHistoryProperties();
				webview.QueueHistoryChange();

				webview.CheckForTitleChange();

				if (Uri.TryCreate(s, UriKind.Absolute, out var uri))
				{
					webview._owner.RaiseNavigationCompleted(uri, isSuccess: true, httpStatusCode: 200, errorStatus: CoreWebView2WebErrorStatus.Unknown, shouldSetSource: true);
				}
			});
		}
		else if (typeof(MacOSNativeWebView).Log().IsEnabled(LogLevel.Warning))
		{
			typeof(MacOSNativeWebView).Log().Warn($"MacOSNativeWebView.NavigationCompletedCallback could not map 0x{handle:X} with an WKWebView");
		}
	}

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	internal static unsafe void NavigationFailingCallback(nint handle, sbyte* url, CoreWebView2WebErrorStatus status)
	{
		var webview = GetWebView(handle);
		if (webview is not null)
		{
			if (status != CoreWebView2WebErrorStatus.OperationCanceled && !webview._isCancelling)
			{
				var s = url == null ? null : new string(url);
				Uri.TryCreate(s, UriKind.Absolute, out var uri);
				// url might be null
				webview.Defer(() => webview._owner.RaiseNavigationCompleted(uri, isSuccess: false, httpStatusCode: 0, errorStatus: CoreWebView2WebErrorStatus.Unknown, shouldSetSource: true));
			}
			else
			{
				webview._isCancelling = false;
			}
		}
		else if (typeof(MacOSNativeWebView).Log().IsEnabled(LogLevel.Warning))
		{
			typeof(MacOSNativeWebView).Log().Warn($"MacOSNativeWebView.NavigationFailingCallback could not map 0x{handle:X} with an WKWebView");
		}
	}

	private void QueueHistoryChange()
	{
		if (!_isHistoryChangeQueued)
		{
			_isHistoryChangeQueued = true;
			NativeDispatcher.Main.Enqueue(RaiseQueuedHistoryChange);
		}
	}

	private void RaiseQueuedHistoryChange()
	{
		_owner.RaiseHistoryChanged();
		_isHistoryChangeQueued = false;
	}

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	internal static unsafe void DidChangeValue(nint handle, long key)
	{
		var webview = GetWebView(handle);
		if (webview is not null)
		{
			switch (key)
			{
				case 0: // Title
					webview.Defer(webview.CheckForTitleChange);
					break;
				case 1: // URL
				case 2: // CanGoBack
				case 3: // CanGoForward
					webview.Defer(() =>
					{
						webview.SetHistoryProperties();
						webview.QueueHistoryChange();
					});
					break;
				default:
					typeof(MacOSNativeWebView).Log().Warn($"MacOSNativeWebView.DidChangeValue could not map key {key} to a property of WKWebView");
					break;
			}
		}
		else if (typeof(MacOSNativeWebView).Log().IsEnabled(LogLevel.Warning))
		{
			typeof(MacOSNativeWebView).Log().Warn($"MacOSNativeWebView.NavigationCompletedCallback could not map 0x{handle:X} with an WKWebView");
		}
	}

	private void CheckForTitleChange()
	{
		var currentTitle = DocumentTitle;
		if (_previousTitle != currentTitle)
		{
			_previousTitle = currentTitle;
			_owner.OnDocumentTitleChanged();
		}
	}

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	internal static unsafe int NewWindowRequestedCallback(nint handle, sbyte* targetUrl, sbyte* refererUrl)
	{
		var webview = GetWebView(handle);
		if (webview is not null)
		{
			var targetString = targetUrl == null ? "about:blank" : new string(targetUrl);
			var refererString = refererUrl == null ? null : new string(refererUrl);

			if (refererString == null || !Uri.TryCreate(refererString, UriKind.Absolute, out var refererUri))
			{
				if (refererString != null && typeof(MacOSNativeWebView).Log().IsEnabled(LogLevel.Warning))
				{
					typeof(MacOSNativeWebView).Log().Warn($"MacOSNativeWebView.NewWindowRequestedCallback: Invalid referer URI '{refererString}', using about:blank");
				}
				refererUri = new Uri("about:blank");
			}

			if (typeof(MacOSNativeWebView).Log().IsEnabled(LogLevel.Debug))
			{
				typeof(MacOSNativeWebView).Log().Debug($"MacOSNativeWebView.NewWindowRequestedCallback: Target='{targetString}', Referer='{refererUri}'");
			}

			var handled = webview.Ask(() =>
			{
				webview._owner.RaiseNewWindowRequested(targetString, refererUri, out var isHandled);
				return isHandled;
			}, otherwise: false);

			if (typeof(MacOSNativeWebView).Log().IsEnabled(LogLevel.Debug))
			{
				typeof(MacOSNativeWebView).Log().Debug($"MacOSNativeWebView.NewWindowRequestedCallback: Handled={handled}");
			}

			// Return 1 if handled (which prevents the native code from opening a new window),
			// or 0 if not handled (allowing the native code to proceed, e.g., opening in an external browser).
			return handled ? 1 : 0;
		}
		else if (typeof(MacOSNativeWebView).Log().IsEnabled(LogLevel.Warning))
		{
			typeof(MacOSNativeWebView).Log().Warn($"MacOSNativeWebView.NewWindowRequestedCallback could not map 0x{handle:X} with an WKWebView");
		}

		return 0;
	}

	// Downloads: one seam operation per native WKDownload, keyed by the native download handle.
	// All download callbacks arrive on the AppKit main thread, which is the UI thread here; the table is only used from the
	// dispatcher, where they are handled.
	private static readonly Dictionary<nint, CoreWebView2DownloadOperation> _downloads = [];

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	internal static unsafe void DownloadStartingCallback(nint handle, nint download, sbyte* url, sbyte* mimeType, sbyte* contentDisposition, long totalBytes, sbyte* suggestedFilename)
	{
		var webview = GetWebView(handle);
		if (webview is null)
		{
			NativeCodeBrix.codebrix_webview_download_cancel(download);
			return;
		}

		var urlString = url == null ? "" : new string(url);
		var mimeTypeString = mimeType == null ? "" : new string(mimeType);
		var contentDispositionString = contentDisposition == null ? "" : new string(contentDisposition);
		var suggestedFilenameString = suggestedFilename == null ? "" : new string(suggestedFilename);
		webview.Defer(() => webview.StartDownload(download, urlString, mimeTypeString, contentDispositionString, totalBytes, suggestedFilenameString));
	}

	private void StartDownload(nint download, string url, string mimeType, string contentDisposition, long totalBytes, string suggestedFilename)
	{
		var defaultPath = DownloadDefaults.GetCollisionFreePath(DownloadDefaults.GetDownloadsFolder(), suggestedFilename);
		var operation = new CoreWebView2DownloadOperation(
			url,
			contentDisposition,
			mimeType,
			totalBytes,
			defaultPath,
			cancelRequested: () => NativeCodeBrix.codebrix_webview_download_cancel(download));
		_downloads[download] = operation;

		// The native download stays parked until the app's DownloadStarting decision
		// (including any deferral) resolves to a destination or a cancellation.
		_owner.RaiseDownloadStarting(operation, args =>
		{
			if (args.Cancel)
			{
				NativeCodeBrix.codebrix_webview_download_cancel(download);
			}
			else
			{
				operation.SetResultFilePath(args.ResultFilePath);
				NativeCodeBrix.codebrix_webview_download_set_destination(download, args.ResultFilePath);
			}
		});
	}

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	internal static void DownloadProgressCallback(nint download, long receivedBytes, long totalBytes)
	{
		NativeDispatcher.Main.Enqueue(() =>
		{
			if (_downloads.TryGetValue(download, out var operation))
			{
				operation.ReportProgress(receivedBytes, totalBytes > 0 ? totalBytes : null);
			}
		});
	}

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	internal static unsafe void DownloadFinishedCallback(nint download, int success, int wasCancelled, sbyte* errorMessage)
	{
		var error = errorMessage == null ? null : new string(errorMessage);
		NativeDispatcher.Main.Enqueue(() => FinishDownload(download, success != 0, wasCancelled != 0, error));
	}

	private static void FinishDownload(nint download, bool isSuccess, bool wasCancelled, string? error)
	{
		if (!_downloads.Remove(download, out var operation))
		{
			return;
		}

		if (isSuccess)
		{
			operation.ReportStateChanged(CoreWebView2DownloadState.Completed);
		}
		else
		{
			if (!wasCancelled && error is not null && typeof(MacOSNativeWebView).Log().IsEnabled(LogLevel.Error))
			{
				typeof(MacOSNativeWebView).Log().Error($"WebView download failed: {error}");
			}
			operation.ReportStateChanged(
				CoreWebView2DownloadState.Interrupted,
				wasCancelled ? CoreWebView2DownloadInterruptReason.UserCanceled : CoreWebView2DownloadInterruptReason.NetworkFailed);
		}
	}

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	internal static unsafe void DidReceiveScriptMessage(nint handle, sbyte* messageBody)
	{
		var webview = GetWebView(handle);
		if (webview is not null)
		{
			var message = messageBody == null ? "" : new string(messageBody);
			webview.Defer(() => webview._owner.RaiseWebMessageReceived(message));
		}
		else if (typeof(MacOSNativeWebView).Log().IsEnabled(LogLevel.Warning))
		{
			typeof(MacOSNativeWebView).Log().Warn($"MacOSNativeWebView.DidReceiveScriptMessage could not map 0x{handle:X} with an WKWebView");
		}
	}

	[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
	internal static unsafe int OnUnsupportedUriSchemeIdentified(nint handle, sbyte* url)
	{
		var webview = GetWebView(handle);
		if (webview is not null)
		{
			var s = url == null ? null : new string(url);
			if (Uri.TryCreate(s, UriKind.Absolute, out var uri))
			{
				return webview.Ask(() =>
				{
					webview._owner.RaiseUnsupportedUriSchemeIdentified(uri, out var handled);
					return handled ? 1 : 0;
				}, otherwise: 0);
			}
			else if (typeof(MacOSNativeWebView).Log().IsEnabled(LogLevel.Warning))
			{
				typeof(MacOSNativeWebView).Log().Warn($"MacOSNativeWebView.OnUnsupportedUriSchemeIdentified given a malformed URL '{s}'.");
			}
		}
		else if (typeof(MacOSNativeWebView).Log().IsEnabled(LogLevel.Warning))
		{
			typeof(MacOSNativeWebView).Log().Warn($"MacOSNativeWebView.OnUnsupportedUriSchemeIdentified could not map 0x{handle:X} with an WKWebView");
		}
		return 0;
	}
}
