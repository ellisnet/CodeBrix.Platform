using CodeBrix.Platform.ApplicationModel.DataTransfer;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Helpers.Theming;
using CodeBrix.Platform.UI.Xaml.Controls.Extensions;
using CodeBrix.Sdl3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// The services every head has through SDL: theme, clipboard, text input, touch and pen.
/// </summary>
/// <remarks>Drops are not among them: a head that wants SDL's calls <see cref="SdlDropTarget.Attach"/>.</remarks>
internal static class SdlServices
{
	/// <summary>Registers the services. Called once, on the main thread, after SDL's video started.</summary>
	/// <param name="host">The host.</param>
	/// <returns>The text input, which the host tells about composition.</returns>
	internal static SdlTextInput Register(SdlHost host)
	{
		var theme = new SdlSystemTheme(host);
		ApiExtensibility.Register(typeof(ISystemThemeHelperExtension), _ => theme);

		if (host.Platform.UsesSdlClipboard)
		{
			var clipboard = new SdlClipboard(host);
			ApiExtensibility.Register(typeof(IClipboardExtension), _ => clipboard);
		}

		var textInput = new SdlTextInput(host);
		ApiExtensibility.Register(typeof(ITextBoxNotificationsProviderSingleton), _ => textInput);
		ApiExtensibility.Register(typeof(ITextInputFocusNotificationsSingleton), _ => textInput);

		SdlPointer.AddTouchAndPenHandlers(host);
		return textInput;
	}
}
