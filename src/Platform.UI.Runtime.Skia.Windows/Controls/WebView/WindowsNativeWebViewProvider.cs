using System.Reflection;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// Creates the native web view of a framework web view.
/// </summary>
/// <param name="owner">The framework's web view.</param>
internal sealed class WindowsNativeWebViewProvider(CoreWebView2 owner) : INativeWebViewProvider
{
	/// <inheritdoc />
	INativeWebView INativeWebViewProvider.CreateNativeWebView(ContentPresenter contentPresenter)
	{
		try
		{
			// The WebView add-in brings it. Asked for here so that a missing add-in is named.
			_ = Assembly.Load("Microsoft.Web.WebView2.Core");
		}
		catch (Exception e)
		{
			this.LogError()?.Error("Microsoft.Web.WebView2.Core, which web views need, could not be loaded. Reference the WebView add-in (CodeBrix.Platform.WebView.ApacheLicenseForever) in the application's head project.", e);
			return null!;
		}

		return new WindowsNativeWebView(owner, contentPresenter);
	}
}
