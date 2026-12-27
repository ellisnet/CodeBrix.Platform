# CodeBrixNativeMac

## Building

The normal `CodeBrix.Platform.Runtime.Skia.MacOS.ApacheLicenseForever`
package build rebuilds and includes `libCodeBrixNativeMac.dylib`. On Apple
Silicon it continues to use Xcode through `build.sh`. The Xcode project includes
`CDBRXMenus.m`, so the opt-in system menu implementation is part of the same
native library, with no separately built menu helper.
`CDBRXApplication.m` also implements the independent `UseSystemAppName` option;
both Xcode and Command Line Tools builds include it for x64 and ARM64.

SDL owns `NSApplication`, its delegate, the windows and the event loop, so this
library must never create or replace any of them:

* Before `SDL_Init`, only `codebrix_application_set_name` may be called. Code that
  touches `[NSApplication sharedApplication]` earlier makes SDL see no key events.
* Every function takes the `NSWindow` it works on; there is no "main window".
* Hosted views go into the container of `codebrix_native_container`, never straight
  into SDL's content view, which has another origin and views of its own.
* Nothing calls `runModal` or runs a loop of its own. That would stop SDL's.

Naming is applied before the managed application starts. AppKit requires the
process-local main-bundle name caches (including localized names), as changing
`NSProcessInfo.processName` alone does not change the application-menu title.
The bridge checks cache mutability and fails startup explicitly if a future OS
cannot provide it; it never writes an Info.plist.

The name in the Dock, and `NSRunningApplication.localizedName`, is not set: only
non-public LaunchServices functions can change it for a running process. This
library must use public macOS APIs only, because App Review rejects applications
for others (guideline 2.5.1), and finds the names in the binary even when nothing
calls them. The code that did it is commented out in `CDBRXApplication.m`, with the
details. The Dock name of a packaged application comes from the `.app` and its
Info.plist (`CFBundleName`, `CFBundleDisplayName`); an unpackaged run may show the
executable's name.

Keep the actual AppKit accessibility-title regression when changing this code;
checking only the menu item's `title` property misses the system-generated
application label.

To build directly with Xcode, run

```bash
xcodebuild
```

and the `build/Release/` directory will contain:

* `libCodeBrixNativeMac.dylib`
* `libCodeBrixNativeMac.dylib.dSYM` - the debugging symbols

Release builds contain both `x86_64` and `arm64`. The existing Xcode Debug
configuration uses the active architecture.

On Intel, the .NET project defaults to `build-clang.sh`, which uses Apple's
Command Line Tools and nothing else. It builds and ad-hoc signs a universal dylib in `build/<Configuration>/`. This path requires
no full Xcode installation. Either CPU can explicitly select the compiler:

```bash
dotnet build ../Platform.UI.Runtime.Skia.MacOS.csproj -c Release -p:NativeMacBuildTool=Clang
dotnet build ../Platform.UI.Runtime.Skia.MacOS.csproj -c Release -p:NativeMacBuildTool=Xcode
```

`BuildNativeMac=false` opts out of native compilation for managed-only checks;
do not use it for a release package that needs the native runtime.
