extern alias mswebview2;

using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Dispatching;
using CodeBrix.Platform.UI.NativeElementHosting;
using CodeBrix.Platform.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.Storage;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using NativeWebView = mswebview2::Microsoft.Web.WebView2.Core;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// A web view: Microsoft Edge's WebView2 in a window of its own, which the page hosts as a native element.
/// </summary>
internal sealed class WindowsNativeWebView : INativeWebView, ISupportsVirtualHostMapping, INativeWebViewMessaging
{
	private const uint SystemCommandMask = 0xFFF0;

	private static readonly ushort _windowClass = RegisterWindowClass();
	private static readonly Dictionary<HWND, WeakReference<WindowsNativeWebView>> _byHandle = new();

	private readonly ContentPresenter _presenter;
	private readonly HWND _hwnd;
	private readonly CoreWebView2 _coreWebView;
	private readonly NativeWebView.CoreWebView2 _nativeWebView;
	private readonly NativeWebView.CoreWebView2Controller _controller;
	private readonly Dictionary<ulong, string> _navigationIdToUriMap = new();

	private string _documentTitle = string.Empty;
	private string? _defaultUserAgent;

	/// <summary>Creates the web view and waits until Edge has started.</summary>
	/// <param name="owner">The framework's web view.</param>
	/// <param name="presenter">The element that shows it. The web view becomes its content.</param>
	/// <exception cref="InvalidOperationException">The UI thread is not in a single-threaded apartment.</exception>
	internal WindowsNativeWebView(CoreWebView2 owner, ContentPresenter presenter)
	{
		_presenter = presenter;
		_coreWebView = owner;

		if (!WindowsApartment.IsSta)
		{
			throw new InvalidOperationException(WindowsApartment.Explain("The WebView control could not be initialized."));
		}

		_hwnd = CreateWindow();
		_byHandle.Add(_hwnd, new WeakReference<WindowsNativeWebView>(this));

		_controller = WindowsModalPump.Run(async () =>
		{
			var userDataFolder = Path.Combine(ApplicationData.Current.LocalFolder.Path, "WebView2");
			var environment = await NativeWebView.CoreWebView2Environment.CreateAsync(userDataFolder: userDataFolder);
			return await environment.CreateCoreWebView2ControllerAsync(_hwnd);
		});

		_nativeWebView = _controller.CoreWebView2;
		_nativeWebView.Settings.IsScriptEnabled = true;
		_nativeWebView.Settings.IsWebMessageEnabled = true;
		_nativeWebView.Settings.AreDefaultScriptDialogsEnabled = true;
#if DEBUG
		_nativeWebView.Settings.AreDevToolsEnabled = true;
#endif
		_controller.Bounds = new Rectangle(0, 0, 500, 500);

		// Weak, because the native web view would otherwise keep this object alive, and this object it.
		_nativeWebView.NavigationCompleted += Weakly<NativeWebView.CoreWebView2NavigationCompletedEventArgs>(static (@this, o, a) => @this.NativeWebView_NavigationCompleted(o, a));
		_nativeWebView.NewWindowRequested += Weakly<NativeWebView.CoreWebView2NewWindowRequestedEventArgs>(static (@this, o, a) => @this.NativeWebView_NewWindowRequested(o, a));
		_nativeWebView.SourceChanged += Weakly<NativeWebView.CoreWebView2SourceChangedEventArgs>(static (@this, o, a) => @this.NativeWebView_SourceChanged(o, a));
		_nativeWebView.WebMessageReceived += Weakly<NativeWebView.CoreWebView2WebMessageReceivedEventArgs>(static (@this, o, a) => @this.NativeWebView_WebMessageReceived(o, a));
		_nativeWebView.NavigationStarting += Weakly<NativeWebView.CoreWebView2NavigationStartingEventArgs>(static (@this, o, a) => @this.NativeWebView_NavigationStarting(o, a));
		_nativeWebView.HistoryChanged += Weakly<object>(static (@this, o, a) => @this.CoreWebView2_HistoryChanged(o, a));
		_nativeWebView.DocumentTitleChanged += Weakly<object>(static (@this, o, a) => @this.OnNativeTitleChanged(o, a));
		_nativeWebView.DownloadStarting += Weakly<NativeWebView.CoreWebView2DownloadStartingEventArgs>(static (@this, o, a) => @this.NativeWebView_DownloadStarting(o, a));
		UpdateDocumentTitle();

		presenter.Content = new Win32NativeWindow(_hwnd);
	}

	/// <summary>Destroys the window, on the UI thread.</summary>
	~WindowsNativeWebView()
	{
		var hwnd = _hwnd;
		if (hwnd.IsNull)
		{
			return;
		}

		_presenter.DispatcherQueue.TryEnqueue(() =>
		{
			_ = _byHandle.Remove(hwnd);
			if (!PInvoke.DestroyWindow(hwnd))
			{
				typeof(WindowsNativeWebView).LogError()?.Error($"{nameof(PInvoke.DestroyWindow)} failed: {WindowsHelper.GetErrorMessage()}");
			}
		});
	}

	private HWND ParentHwnd => _presenter.XamlRoot?.HostWindow?.NativeWindow is Win32NativeWindow window ? (HWND)window.Hwnd : HWND.Null;

	private static unsafe ushort RegisterWindowClass()
		=> WindowsHelper.RegisterWindowClass("CodeBrixPlatformWebViewWindow", &WindowProcedure, WNDCLASS_STYLES.CS_HREDRAW | WNDCLASS_STYLES.CS_VREDRAW);

	private static HWND CreateWindow()
	{
		var hwnd = WindowsHelper.CreateHiddenWindow(_windowClass, HWND.Null, PInvoke.CW_USEDEFAULT);

		// Out of sight until the page hosts it.
		_ = PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_MINIMIZE);

		if (!PInvoke.RegisterTouchWindow(hwnd, 0))
		{
			typeof(WindowsNativeWebView).LogError()?.Error($"{nameof(PInvoke.RegisterTouchWindow)} failed: {WindowsHelper.GetErrorMessage()}");
		}

		return hwnd;
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
	private static LRESULT WindowProcedure(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
	{
		try
		{
			if (_byHandle.TryGetValue(hwnd, out var reference) && reference.TryGetTarget(out var webView) && webView.TryHandle(msg, wParam, lParam))
			{
				return new LRESULT(0);
			}
		}
		catch (Exception e)
		{
			typeof(WindowsNativeWebView).LogError()?.Error($"Handling the message 0x{msg:X4} failed.", e);
		}

		return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
	}

	private bool TryHandle(uint msg, WPARAM wParam, LPARAM lParam)
	{
		switch (msg)
		{
			case PInvoke.WM_SIZE when _controller is not null:
				if (PInvoke.GetClientRect(_hwnd, out var bounds))
				{
					_controller.Bounds = bounds;
				}

				return true;

			// Alt+F4 while the web view has the keyboard arrives here, and must close the application's window.
			case PInvoke.WM_SYSCOMMAND when ((uint)wParam.Value & SystemCommandMask) == PInvoke.SC_CLOSE:
			case PInvoke.WM_CLOSE:
				if (ParentHwnd is { IsNull: false } parent)
				{
					_ = PInvoke.SendMessage(parent, msg, wParam, lParam);
					return true;
				}

				return false;
		}

		return false;
	}

	private EventHandler<T> Weakly<T>(Action<WindowsNativeWebView, object?, T> handler)
	{
		var reference = new WeakReference<WindowsNativeWebView>(this);
		return (sender, args) =>
		{
			if (reference.TryGetTarget(out var target))
			{
				// Edge calls from Windows' message loop, not from the framework's dispatcher. With the dispatcher's
				// context an application's asynchronous event handler goes on on the UI thread.
				using var context = NativeDispatcher.Main.SynchronizationContext.Apply();
				handler(target, sender, args);
			}
		};
	}

	/// <inheritdoc />
	public string DocumentTitle
	{
		get => _documentTitle;
		private set
		{
			if (_documentTitle != value)
			{
				_documentTitle = value;
				_coreWebView.OnDocumentTitleChanged();
			}
		}
	}

	private void NativeWebView_SourceChanged(object? sender, NativeWebView.CoreWebView2SourceChangedEventArgs e)
	{
		_coreWebView.Source = _nativeWebView.Source;
	}

	private void NativeWebView_WebMessageReceived(object? sender, NativeWebView.CoreWebView2WebMessageReceivedEventArgs e)
	{
		_coreWebView.RaiseWebMessageReceived(e.WebMessageAsJson);
	}

	private void NativeWebView_NavigationStarting(object? sender, NativeWebView.CoreWebView2NavigationStartingEventArgs e)
	{
		if (e.Uri is null)
		{
			return;
		}

		bool cancel;
		if (Uri.TryCreate(e.Uri, UriKind.RelativeOrAbsolute, out var uri))
		{
			_coreWebView.RaiseNavigationStarting(uri, out cancel);
		}
		else
		{
			_coreWebView.RaiseNavigationStarting(e.Uri, out cancel);
		}
		_coreWebView.SetHistoryProperties(_nativeWebView.CanGoBack, _nativeWebView.CanGoForward);
		e.Cancel = cancel;
		_navigationIdToUriMap[e.NavigationId] = e.Uri;
	}

	private void NativeWebView_NavigationCompleted(object? sender, NativeWebView.CoreWebView2NavigationCompletedEventArgs e)
	{
		if (!_navigationIdToUriMap.TryGetValue(e.NavigationId, out var uriString))
		{
			if (this.Log().IsEnabled(LogLevel.Error))
			{
				this.Log().LogError("Got NavigationCompleted for unknown navigation id");
			}
		}

		_navigationIdToUriMap.Remove(e.NavigationId);
		// NativeWebView_SourceChanged sets the source. After NavigateToString the address of this event is the text in base64,
		// while the source is about:blank, so the source must not be set from here. WinUI does the same.
		if (Uri.TryCreate(uriString, UriKind.RelativeOrAbsolute, out var uri))
		{
			if (e.WebErrorStatus == NativeWebView.CoreWebView2WebErrorStatus.ConnectionAborted)
			{
				_coreWebView.RaiseUnsupportedUriSchemeIdentified(uri, out _);
			}
			_coreWebView.RaiseNavigationCompleted(uri, e.IsSuccess, e.HttpStatusCode, (CoreWebView2WebErrorStatus)e.WebErrorStatus, shouldSetSource: false);
		}
		else
		{
			_coreWebView.RaiseNavigationCompleted(null, e.IsSuccess, e.HttpStatusCode, (CoreWebView2WebErrorStatus)e.WebErrorStatus, shouldSetSource: false);
		}
	}

	private void NativeWebView_DownloadStarting(object? sender, NativeWebView.CoreWebView2DownloadStartingEventArgs e)
	{
		var nativeOperation = e.DownloadOperation;
		var operation = new CoreWebView2DownloadOperation(
			nativeOperation.Uri,
			nativeOperation.ContentDisposition,
			nativeOperation.MimeType,
			(long)(nativeOperation.TotalBytesToReceive ?? 0),
			e.ResultFilePath,
			cancelRequested: () => nativeOperation.Cancel());

		// These subscriptions live only as long as the native download operation itself,
		// so plain (strong) handlers are fine here.
		nativeOperation.BytesReceivedChanged += (_, _) =>
			operation.ReportProgress((long)nativeOperation.BytesReceived, (long)(nativeOperation.TotalBytesToReceive ?? 0));
		nativeOperation.StateChanged += (_, _) =>
			operation.ReportStateChanged(
				(CoreWebView2DownloadState)nativeOperation.State,
				(CoreWebView2DownloadInterruptReason)nativeOperation.InterruptReason);

		// Keep the native download parked until the app's DownloadStarting decision
		// (including any deferral taken from the seam args) resolves.
		var nativeDeferral = e.GetDeferral();
		_coreWebView.RaiseDownloadStarting(operation, args =>
		{
			e.Cancel = args.Cancel;
			e.ResultFilePath = args.ResultFilePath;
			e.Handled = args.Handled;
			operation.SetResultFilePath(args.ResultFilePath);
			nativeDeferral.Complete();
		});
	}

	private void NativeWebView_NewWindowRequested(object? sender, NativeWebView.CoreWebView2NewWindowRequestedEventArgs e)
	{
		_coreWebView.RaiseNewWindowRequested(
			e.Uri,
			CoreWebView2.BlankUri,
			out var handled);

		e.Handled = handled;
	}

	private void OnNativeTitleChanged(object? sender, object e) => UpdateDocumentTitle();

	private void UpdateDocumentTitle()
	{
		DocumentTitle = _nativeWebView.DocumentTitle;
	}

	private void CoreWebView2_HistoryChanged(object? sender, object e)
	{
		_coreWebView.SetHistoryProperties(_nativeWebView.CanGoBack, _nativeWebView.CanGoForward);
		_coreWebView.RaiseHistoryChanged();
	}

	public Task<string?> ExecuteScriptAsync(string script, CancellationToken token)
		=> _nativeWebView.ExecuteScriptAsync(script);

	public void GoBack()
		=> _nativeWebView.GoBack();

	public void GoForward()
		=> _nativeWebView.GoForward();

	public Task<string?> InvokeScriptAsync(string script, string[]? arguments, CancellationToken token)
	{
		if (arguments is null || arguments.Length == 0)
		{
			return ExecuteScriptAsync($"{script}()", token);
		}

		var adjustedScript = new StringBuilder(script);
		adjustedScript.Append('(');

		for (int i = 0; i < arguments.Length; i++)
		{
			adjustedScript.Append('"');
			adjustedScript.Append(arguments[i]);
			adjustedScript.Append('"');

			if (i < arguments.Length - 1)
			{
				adjustedScript.Append(',');
			}
		}

		adjustedScript.Append(')');
		return ExecuteScriptAsync(adjustedScript.ToString(), token);
	}

	public void ProcessNavigation(Uri uri) => _nativeWebView.Navigate(uri.ToString());

	public void ProcessNavigation(string html) => _nativeWebView.NavigateToString(html);

	public void ProcessNavigation(HttpRequestMessage httpRequestMessage) => ProcessNavigationCore(httpRequestMessage);

	private void ProcessNavigationCore(HttpRequestMessage httpRequestMessage)
	{
		var builder = new StringBuilder();
		foreach (var header in httpRequestMessage.Headers)
		{
			// https://github.com/MicrosoftEdge/WebView2Feedback/issues/2250#issuecomment-1201765363
			// WebView2 doesn't like when you try to set some headers manually
			if (header.Key != "Host")
			{
				builder.Append(header.Key + ": " + string.Join(", ", header.Value) + "\r\n");
			}
		}

		var request = _nativeWebView.Environment.CreateWebResourceRequest(httpRequestMessage.RequestUri!.ToString(), httpRequestMessage.Method.Method, httpRequestMessage.Content?.ReadAsStream() ?? Stream.Null, builder.ToString());
		_nativeWebView.NavigateWithWebResourceRequest(request);
	}

	public void Reload()
		=> _nativeWebView.Reload();

	public void SetScrollingEnabled(bool isScrollingEnabled)
	{
	}

	public void SetUserAgent(string userAgent)
	{
		// Capture the engine default the first time, so an empty value can restore it.
		_defaultUserAgent ??= _nativeWebView.Settings.UserAgent;
		_nativeWebView.Settings.UserAgent = string.IsNullOrEmpty(userAgent) ? _defaultUserAgent : userAgent;
	}

	public void Stop()
		=> _nativeWebView.Stop();

	public void ClearVirtualHostNameToFolderMapping(string hostName)
		=> _nativeWebView.ClearVirtualHostNameToFolderMapping(hostName);

	public void SetVirtualHostNameToFolderMapping(string hostName, string folderPath, CoreWebView2HostResourceAccessKind accessKind)
		=> _nativeWebView.SetVirtualHostNameToFolderMapping(hostName, folderPath, (NativeWebView.CoreWebView2HostResourceAccessKind)accessKind);

	/// <summary>
	/// Delivers CoreWebView2.PostWebMessageAsString / PostWebMessageAsJson through Edge's own calls: its
	/// window.chrome.webview already has the 'message' listeners, so no script is injected. Core validates a JSON
	/// payload before it gets here and calls on the UI thread, which owns the control.
	/// </summary>
	public void PostWebMessage(string payload, bool isJson)
	{
		if (isJson)
		{
			_nativeWebView.PostWebMessageAsJson(payload);
		}
		else
		{
			_nativeWebView.PostWebMessageAsString(payload);
		}
	}
}
