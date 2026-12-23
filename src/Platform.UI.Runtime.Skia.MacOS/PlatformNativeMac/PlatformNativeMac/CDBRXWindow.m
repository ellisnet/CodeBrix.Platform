//
//  CDBRXWindow.m
//

#import "CDBRXWindow.h"

void codebrix_window_set_maximizable(NSWindow* window, bool isMaximizable)
{
    if (window.styleMask & NSWindowStyleMaskFullScreen) {
        // a window whose behavior changes now cannot leave full screen; the host calls again once it has
        return;
    }
#if DEBUG
    NSWindowCollectionBehavior cb = window.collectionBehavior;
#endif
    // unlike Windows on macOS the (green) maximizable button is for full screen, not zoomed
    if (isMaximizable) {
        // what SDL gives its windows
        BOOL resizable = (window.styleMask & NSWindowStyleMaskResizable) != 0;
        [window setCollectionBehavior:resizable ? NSWindowCollectionBehaviorFullScreenPrimary : NSWindowCollectionBehaviorFullScreenNone];
        [[window standardWindowButton:NSWindowZoomButton] setEnabled:YES];
    } else {
        [window setCollectionBehavior:NSWindowCollectionBehaviorFullScreenAuxiliary|NSWindowCollectionBehaviorFullScreenNone|NSWindowCollectionBehaviorFullScreenDisallowsTiling];
        [[window standardWindowButton:NSWindowZoomButton] setEnabled:NO];
    }
#if DEBUG
    NSLog(@"codebrix_window_set_maximizable %@ 0x%x %s 0x%x", window, (uint)cb, isMaximizable ? "true" : "false", (uint)window.collectionBehavior);
#endif
}

void codebrix_window_set_minimizable(NSWindow* window, bool isMinimizable)
{
    NSWindowStyleMask style = window.styleMask;
    if (style & NSWindowStyleMaskFullScreen) {
        // the host calls again once the window has left full screen
        return;
    }
    if (isMinimizable)
        style |= NSWindowStyleMaskMiniaturizable;
    else
        style &= ~NSWindowStyleMaskMiniaturizable;
#if DEBUG
    NSLog(@"codebrix_window_set_minimizable %@ 0x%x %s 0x%x", window, (uint)window.styleMask, isMinimizable ? "true" : "false", (uint)style);
#endif
    if (style == window.styleMask) {
        return;
    }

    // `setStyleMask:` breaks the responder chain from the content view to SDL's event listener. SDL takes the same care.
    NSView *content = window.contentView;
    NSResponder *next = content.nextResponder;
    content.nextResponder = nil;
    window.styleMask = style;
    content.nextResponder = next;
}

void codebrix_window_get_frame_size(NSWindow* window, double* width, double* height)
{
    NSSize frame = window.frame.size;
    NSSize content = [window contentRectForFrameRect:window.frame].size;
    *width = frame.width - content.width;
    *height = frame.height - content.height;
#if DEBUG
    NSLog(@"codebrix_window_get_frame_size %@ %g x %g", window, *width, *height);
#endif
}
