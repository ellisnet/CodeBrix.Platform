//
//  CDBRXNative.h
//

#pragma once

#import "PlatformNativeMac.h"

NS_ASSUME_NONNULL_BEGIN

@protocol UNONativeElement

@property (nonatomic) NSView* originalSuperView;

-(void) dispose;

@end

@interface UNORedView : NSView<UNONativeElement>

@end

// Every hosted element of a window is a subview of one container, which covers the content view of SDL's window and lies
// above everything SDL has there. Its origin is top/left, like the page's.
NSView* codebrix_native_container(NSWindow *window);

// Clips the hosted elements to a path, in raw pixels of the window, or hides them when there is none. Returns false when
// it is too early: an element has no place yet.
bool codebrix_window_clip_svg(NSWindow* window, const char* _Nullable svg);

// Whether the keyboard belongs to a hosted element.
bool codebrix_native_has_focus(NSWindow *window);

// Gives the keyboard back to the page when a hosted element has it.
void codebrix_native_resign_focus(NSWindow *window);

NSView* codebrix_native_create_sample(NSWindow *window, const char* _Nullable text);

void codebrix_native_arrange(NSView<UNONativeElement>* element, double arrangeLeft, double arrangeTop, double arrangeWidth, double arrangeHeight);

void codebrix_native_attach(NSView<UNONativeElement>* element);

void codebrix_native_detach(NSView<UNONativeElement>* element);

bool codebrix_native_is_attached(NSView<UNONativeElement>* element);

void codebrix_native_measure(NSView<UNONativeElement>* element, double childWidth, double childHeight, double availableWidth, double availableHeight, double* width, double* height);

void codebrix_native_set_opacity(NSView<UNONativeElement>* element, double opacity);

void codebrix_native_dispose(NSView<UNONativeElement> *element);

NS_ASSUME_NONNULL_END
