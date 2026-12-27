# Skia Host for macOS

Set the application name in the macOS menu bar with
`.UseMacOS(mac => mac.UseSystemAppName("My App"))`. It sets Cocoa's process name
and AppKit's application-menu name. It works independently of
`UseSystemMenuBar()`; both options may be combined in either order. The override
is applied at startup and does not rename the executable or assembly. Omitting it
keeps the existing name. It does not set the name in the Dock: that comes from the
packaged `.app` and its Info.plist (`CFBundleName`, `CFBundleDisplayName`), and an
unpackaged run may show the executable's name.
See `AGENT-README.txt` for validation rules and macOS compatibility details.

The default uses in-window XAML menus. Opt into the system menu bar in this
head's startup code with `.UseMacOS(mac => mac.UseSystemMenuBar())`. The first
visible `MenuBar` in each window is projected into AppKit and takes zero space
in the window. Additional menu bars remain in the window. Other heads,
including PlayTest, keep their existing behavior. See the repository's
`AGENT-README.txt` for the complete menu contract.

Help shows the application's own menu items. AppKit's automatic Spotlight Help
search is suppressed; macOS does not require it. Menu updates retain native
objects and preserve items owned by AppKit.

The native implementation is included in the regular macOS runtime NuGet.
Apple Silicon package builds retain the Xcode workflow and universal Release
binary. See [native build details](PlatformNativeMac/README.md) for the
Command Line Tools option available on either architecture.

## What runs where

SDL3 owns `NSApplication`, the windows, the event loop, input, cursors, the clipboard, the display information and the
theme, through the SDL host all desktop heads share (`Platform.UI.Runtime.Skia/Sdl`). Drawing is
`CodeBrix.GraphicsCore`'s. The native library `libCodeBrixNativeMac.dylib` holds only what SDL3 has no call for: the
system menu bar, the application name, the Dock badge, hosted native views with `WKWebView` and the media player, the file
panels, and two title bar buttons. It works on the `NSWindow` SDL made, and links neither SDL nor Skia.

## Requirements

* Minimum OS version: same as the [dotnet version used](https://learn.microsoft.com/en-us/dotnet/core/install/macos)
