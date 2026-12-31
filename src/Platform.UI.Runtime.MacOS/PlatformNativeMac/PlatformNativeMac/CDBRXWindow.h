//
//  CDBRXWindow.h
//

#pragma once

#import "PlatformNativeMac.h"

NS_ASSUME_NONNULL_BEGIN

// What SDL has no call for. The windows are SDL's: every function takes the NSWindow SDL made.

void codebrix_window_set_maximizable(NSWindow* window, bool isMaximizable);
void codebrix_window_set_minimizable(NSWindow* window, bool isMinimizable);

// The size of the frame (the title bar) around the content.
void codebrix_window_get_frame_size(NSWindow* window, double* width, double* height);

NS_ASSUME_NONNULL_END
