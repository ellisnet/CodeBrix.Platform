using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Xaml.Controls.Extensions;
using CodeBrix.Sdl3;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Sdl;

/// <summary>
/// Tells SDL where text is typed, so an input method shows its candidates there, and that a password box holds a
/// password.
/// </summary>
/// <remarks>
/// Text input itself is always on (see <see cref="SdlWindow"/>), and <see cref="SdlInputQueue"/> delivers what an input
/// method commits. What it composes is not shown in the control: see <see cref="OnComposition"/>.
/// </remarks>
internal sealed unsafe class SdlTextInput : ITextBoxNotificationsProviderSingleton, ITextInputFocusNotificationsSingleton
{
	private readonly SdlHost _host;

	private Control? _focused;
	private SdlWindow? _window;
	private (SDL_Rect Area, int Cursor)? _lastArea;
	private bool _isComposing;
	private bool _isUpdatePending;

	/// <summary>Creates the text input. There is one per process.</summary>
	/// <param name="host">The host.</param>
	internal SdlTextInput(SdlHost host) => _host = host;

	/// <inheritdoc />
	public void OnFocused(TextBox textBox) => Focus(textBox);

	/// <inheritdoc />
	public void OnUnfocused(TextBox textBox) => Unfocus(textBox);

	/// <inheritdoc />
	public void OnTextControlFocused(Control control) => Focus(control);

	/// <inheritdoc />
	public void OnTextControlUnfocused(Control control) => Unfocus(control);

	/// <inheritdoc />
	public void NotifyValueChanged(TextBox textBox)
	{
		if (textBox == _focused)
		{
			RequestUpdate();
		}
	}

	/// <inheritdoc />
	public void OnEnteredVisualTree(TextBox textBox)
	{
	}

	/// <inheritdoc />
	public void OnLeaveVisualTree(TextBox textBox) => Unfocus(textBox);

	/// <inheritdoc />
	public void FinishAutofillContext(bool shouldSave)
	{
	}

	/// <summary>
	/// The place for in-line composition: an input method composes text that is not committed yet, or stopped.
	/// </summary>
	/// <remarks>
	/// The framework's text controls have no way to show such text, so nothing does. On X11, Windows and macOS the input
	/// method shows it in a window of its own; on Wayland nobody does. A text control that could take the text and the
	/// position of the caret in it would get them here.
	/// </remarks>
	/// <param name="windowId">The window.</param>
	/// <param name="text">The text; empty when the input method stopped composing.</param>
	/// <param name="start">Where the caret or the marked part is, in characters; -1 when not known.</param>
	/// <param name="length">The length of the marked part, in characters; -1 when not known.</param>
	internal void OnComposition(SDL_WindowID windowId, string text, int start, int length)
	{
		_isComposing = text.Length > 0;
		this.LogTrace()?.Trace($"Window {(uint)windowId}: the input method composes {text.Length} units, caret {start}, length {length}.");
	}

	/// <summary>
	/// The input area for a control: the caret's line where the caret is known, else the whole control.
	/// </summary>
	/// <param name="control">The control's bounds in its window, in effective pixels.</param>
	/// <param name="caret">The caret's bounds in the window, or null when the control does not tell.</param>
	/// <param name="units">The window's units.</param>
	/// <returns>The area in SDL's window coordinates, and the caret's distance from its left edge.</returns>
	internal static (SDL_Rect Area, int Cursor) ToArea(Rect control, Rect? caret, SdlUnits units)
	{
		var left = Convert(control.Left);
		var top = Convert(caret?.Top ?? control.Top);
		var area = new SDL_Rect
		{
			x = left,
			y = top,
			w = Math.Max(1, Convert(control.Right) - left),
			h = Math.Max(1, Convert(caret?.Bottom ?? control.Bottom) - top),
		};

		return (area, caret is { } known ? Math.Clamp(Convert(known.Left) - left, 0, area.w) : 0);

		int Convert(double effective) => (int)Math.Round(effective * units.Scale / units.Density, MidpointRounding.AwayFromZero);
	}

	private void Focus(Control control)
	{
		if (control == _focused)
		{
			RequestUpdate();
			return;
		}

		if (_focused is not null)
		{
			Unfocus(_focused);
		}

		if (control.XamlRoot is not { } xamlRoot || CodeBrix.Platform.UI.Hosting.XamlRootMap.GetHostForRoot(xamlRoot) is not SdlWindow window)
		{
			return;
		}

		_focused = control;
		_window = window;
		control.LayoutUpdated += OnLayoutUpdated;
		if (control is TextBox textBox)
		{
			textBox.SelectionChanged += OnSelectionChanged;
		}

		if (control is PasswordBox)
		{
			SetIsPassword(true);
		}

		RequestUpdate();
	}

	private void Unfocus(Control control)
	{
		if (control != _focused)
		{
			return;
		}

		control.LayoutUpdated -= OnLayoutUpdated;
		if (control is TextBox textBox)
		{
			textBox.SelectionChanged -= OnSelectionChanged;
		}

		if (_window is { IsClosed: false } window)
		{
			if (_isComposing)
			{
				// What was composed for this control must not be committed to the next one.
				_ = SDL_ClearComposition(window.Handle);
			}

			if (control is PasswordBox)
			{
				SetIsPassword(false);
			}
		}

		_focused = null;
		_window = null;
		_lastArea = null;
	}

	private void OnLayoutUpdated(object? sender, object e) => RequestUpdate();

	private void OnSelectionChanged(object sender, RoutedEventArgs e) => RequestUpdate();

	// Later, not now: the framework is in the middle of an edit when it tells, with a new text and an old selection.
	private void RequestUpdate()
	{
		if (_isUpdatePending)
		{
			return;
		}

		_isUpdatePending = true;
		_host.Post(() =>
		{
			_isUpdatePending = false;
			try
			{
				UpdateArea();
			}
			catch (Exception e)
			{
				this.LogDebug()?.Debug($"The text input area could not be updated: {e}");
			}
		});
	}

	private void UpdateArea()
	{
		if (_focused is not { } control || _window is not { IsClosed: false } window)
		{
			return;
		}

		var bounds = control.TransformToVisual(null).TransformBounds(new Rect(0, 0, control.ActualWidth, control.ActualHeight));
		var area = ToArea(bounds, GetCaret(control), window.Units);
		if (area.Equals(_lastArea))
		{
			return;
		}

		_lastArea = area;
		this.LogTrace()?.Trace($"Window {(uint)window.WindowId}: text input area {area.Area.x},{area.Area.y} {area.Area.w}x{area.Area.h}, caret at {area.Cursor}.");

		var rect = area.Area;
		if (!SDL_SetTextInputArea(window.Handle, &rect, area.Cursor))
		{
			this.LogDebug()?.Debug($"SDL_SetTextInputArea failed: {SDL_GetError()}");
		}
	}

	private static Rect? GetCaret(Control control)
	{
		if ((control as TextBox)?.TextBoxPlatform is not CodeBrix.Platform.UI.Desktop.TextBoxDesktopPlatform { TextBoxView.DisplayBlock: { } block } platform)
		{
			return null;
		}

		var index = platform.IsBackwardSelection ? platform.SelectionStart : platform.SelectionStart + platform.SelectionLength;
		return block.TransformToVisual(null).TransformBounds(block.ParsedText.GetRectForIndex(Math.Min(index, block.Text.Length)));
	}

	private void SetIsPassword(bool isPassword)
	{
		if (_window is not { IsClosed: false } window)
		{
			return;
		}

		// Text input is on already; this only changes what kind of text it says it is.
		var properties = SDL_CreateProperties();
		SDL_SetNumberProperty(properties, SDL_PROP_TEXTINPUT_TYPE_NUMBER, (long)(isPassword ? SDL_TextInputType.SDL_TEXTINPUT_TYPE_TEXT_PASSWORD_HIDDEN : SDL_TextInputType.SDL_TEXTINPUT_TYPE_TEXT));
		if (!SDL_StartTextInputWithProperties(window.Handle, properties))
		{
			this.LogDebug()?.Debug($"SDL_StartTextInputWithProperties failed: {SDL_GetError()}");
		}

		SDL_DestroyProperties(properties);
	}
}
