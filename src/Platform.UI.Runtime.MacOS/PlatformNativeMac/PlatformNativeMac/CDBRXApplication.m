//
//  CDBRXApplication.m
//

#import "CDBRXApplication.h"
// Only needed by codebrix_application_update_running_name, which is commented out below.
//#import <dlfcn.h>
//
//static NSString *systemAppName;

// Called once on the host's main thread, before SDL creates NSApplication.
// AppKit reads the main bundle's cached name for its application-menu title;
// NSProcessInfo alone leaves that title showing the executable's original name.
// Update only the process-local dictionaries, including localized overrides.
// No Info.plist, executable, bundle identifier or other on-disk file is changed.
bool codebrix_application_set_name(const char *name)
{
    if (![NSThread isMainThread] || !name) { return false; }
    NSString *title = [NSString stringWithUTF8String:name];
    if (title.length == 0) { return false; }
    NSDictionary *info = NSBundle.mainBundle.infoDictionary;
    NSDictionary *localized = NSBundle.mainBundle.localizedInfoDictionary;
    BOOL hasLocalizedName = localized[@"CFBundleName"] || localized[@"CFBundleDisplayName"];
    // These caches are mutable on supported macOS releases. Check instead of
    // blindly casting: a future immutable cache must not silently ignore the
    // explicit option or raise an Objective-C exception across the P/Invoke.
    if (![info isKindOfClass:NSMutableDictionary.class]
        || (hasLocalizedName && ![localized isKindOfClass:NSMutableDictionary.class])) { return false; }
    NSMutableDictionary *names = (NSMutableDictionary *)info;
    names[@"CFBundleName"] = title;
    names[@"CFBundleDisplayName"] = title;
    if (hasLocalizedName) {
        NSMutableDictionary *localNames = (NSMutableDictionary *)localized;
        localNames[@"CFBundleName"] = title;
        localNames[@"CFBundleDisplayName"] = title;
    }
    NSProcessInfo.processInfo.processName = title;
    // Only codebrix_application_update_running_name read this. It is commented out below.
    //systemAppName = title;
    return true;
}

// COMMENTED OUT: IT USES NON-PUBLIC macOS API. DO NOT BRING IT BACK.
//
// Non-public names: _LSGetCurrentApplicationASN, _LSSetApplicationInformationItem
// and _kLSDisplayNameKey. All three are exported by LaunchServices, but Apple
// neither documents them nor declares them in an SDK header.
//
// What it did: UseSystemAppName's name was given to LaunchServices for the running
// process, which changed the name the Dock shows for it and
// NSRunningApplication.localizedName. The host called it once, right after SDL
// started: by then the process is registered with LaunchServices, and no window is
// visible yet.
//
// Why it is out: App Review guideline 2.5.1 says "Apps may only use public APIs".
// Such names are found by scanning the binary. This library is part of every macOS
// application built on the framework, so the names alone could get any of them
// rejected, also one that never calls UseSystemAppName. Looking them up with dlsym
// does not help: the names are then strings in the binary.
//
// What is lost: the Dock and NSRunningApplication no longer take the name from
// UseSystemAppName. The menu bar does not need this function: it gets its name from
// codebrix_application_set_name above.
//
// The public alternative: there is none for a process that already runs. Package
// the application as an .app, whose Info.plist gives CFBundleName and
// CFBundleDisplayName. Run without a package, the application may appear in the
// Dock under the name of its executable.
//
// Also commented out with it: the import and the variable at the top of this file,
// the assignment in codebrix_application_set_name, the declaration in
// CDBRXApplication.h, the P/Invoke in Native/NativePlatform.cs and the call in
// Hosting/MacOSPlatform.cs.
//
//void codebrix_application_update_running_name(void)
//{
//    if (!systemAppName) { return; }
//    CFTypeRef (*currentApplication)(void) = dlsym(RTLD_DEFAULT, "_LSGetCurrentApplicationASN");
//    OSStatus (*setInformation)(int, CFTypeRef, CFStringRef, CFTypeRef, CFDictionaryRef *) =
//        dlsym(RTLD_DEFAULT, "_LSSetApplicationInformationItem");
//    CFStringRef *displayNameKey = dlsym(RTLD_DEFAULT, "_kLSDisplayNameKey");
//    CFTypeRef application = currentApplication ? currentApplication() : NULL;
//    if (application && setInformation && displayNameKey && *displayNameKey) {
//        // -2 identifies the current LaunchServices session.
//        OSStatus result = setInformation(-2, application, *displayNameKey,
//            (__bridge CFStringRef)systemAppName, NULL);
//        if (result == noErr) { return; }
//        NSLog(@"CodeBrix: macOS could not update the running application name (status %d).", (int)result);
//    } else {
//        NSLog(@"CodeBrix: this macOS version cannot update the running application name. Cocoa and AppKit use the configured name; the Dock may retain the bundle/executable name.");
//    }
//}

void codebrix_application_set_badge(const char *badge)
{
    NSDockTile *dockTile = [NSApp dockTile];
    [dockTile setBadgeLabel:[NSString stringWithUTF8String:badge]];
}

bool codebrix_application_open_url(const char *url)
{
    NSURL *u = [NSURL URLWithString:[NSString stringWithUTF8String:url]];
    return [[NSWorkspace sharedWorkspace] openURL:u];
}

bool codebrix_application_query_url_support(const char *url)
{
    NSURL *u = [NSURL URLWithString:[NSString stringWithUTF8String:url]];
    return [[NSWorkspace sharedWorkspace] URLForApplicationToOpenURL:u] != nil;
}

bool codebrix_application_is_bundled(void)
{
    return NSRunningApplication.currentApplication.bundleIdentifier != nil;
}
