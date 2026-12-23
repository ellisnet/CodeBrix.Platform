//
//  CDBRXApplication.m
//

#import "CDBRXApplication.h"
#import <dlfcn.h>

static NSString *systemAppName;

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
    systemAppName = title;
    return true;
}

// LaunchServices owns a separate display name used by the Dock and
// NSRunningApplication. There is no public setter for a running process.
// Resolve its compatibility entry points dynamically so the native library
// can still load if a future macOS release removes this SPI. Cocoa/AppKit's
// name above remains available in that case, with a diagnostic below.
//
// Called once, right after SDL started: by then the process is registered with
// LaunchServices, and no window is visible yet.
void codebrix_application_update_running_name(void)
{
    if (!systemAppName) { return; }
    CFTypeRef (*currentApplication)(void) = dlsym(RTLD_DEFAULT, "_LSGetCurrentApplicationASN");
    OSStatus (*setInformation)(int, CFTypeRef, CFStringRef, CFTypeRef, CFDictionaryRef *) =
        dlsym(RTLD_DEFAULT, "_LSSetApplicationInformationItem");
    CFStringRef *displayNameKey = dlsym(RTLD_DEFAULT, "_kLSDisplayNameKey");
    CFTypeRef application = currentApplication ? currentApplication() : NULL;
    if (application && setInformation && displayNameKey && *displayNameKey) {
        // -2 identifies the current LaunchServices session.
        OSStatus result = setInformation(-2, application, *displayNameKey,
            (__bridge CFStringRef)systemAppName, NULL);
        if (result == noErr) { return; }
        NSLog(@"CodeBrix: macOS could not update the running application name (status %d).", (int)result);
    } else {
        NSLog(@"CodeBrix: this macOS version cannot update the running application name. Cocoa and AppKit use the configured name; the Dock may retain the bundle/executable name.");
    }
}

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
