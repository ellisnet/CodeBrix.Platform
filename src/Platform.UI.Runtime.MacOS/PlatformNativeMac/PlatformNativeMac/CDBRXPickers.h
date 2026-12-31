//
//  CDBRXPickers.h
//

#pragma once

#import "PlatformNativeMac.h"

NS_ASSUME_NONNULL_BEGIN

// https://learn.microsoft.com/en-us/uwp/api/windows.storage.pickers.pickerlocationid?view=winrt-22621
typedef NS_ENUM(sint32, PickerLocationId) {
    PickerLocationIdDocumentsLibrary = 0,
    PickerLocationIdComputerFolder = 1,
    PickerLocationIdDesktop = 2,
    PickerLocationIdDownloads = 3,
    PickerLocationIdHomeGroup = 4,
    PickerLocationIdMusicLibrary = 5,
    PickerLocationIdPicturesLibrary = 6,
    PickerLocationIdVideosLibrary = 7,
    PickerLocationIdObjects3D = 8,
    PickerLocationIdUnspecified = 9,
};

// Every panel is a sheet on `window` (or a window of its own when that is nil) and the functions return at once. The
// callback gets the context of the call and the chosen paths: none when the user cancelled. The paths are only valid
// during the callback, which is always called on the main thread, once per call.
typedef void (*codebrix_picker_completed_fn_ptr)(int64_t context, char* _Nonnull * _Nullable paths, int32_t count);
void codebrix_set_picker_callback(codebrix_picker_completed_fn_ptr p);

void codebrix_pick_single_folder(NSWindow* _Nullable window, int64_t context, const char* _Nullable prompt, const char* _Nullable identifier, PickerLocationId suggestedStartLocation);
void codebrix_pick_single_file(NSWindow* _Nullable window, int64_t context, const char* _Nullable prompt, const char* _Nullable identifier, PickerLocationId suggestedStartLocation, char* _Nonnull filters[_Nullable], int filterSize);
void codebrix_pick_multiple_files(NSWindow* _Nullable window, int64_t context, const char* _Nullable prompt, const char* _Nullable identifier, PickerLocationId suggestedStartLocation, char* _Nonnull filters[_Nullable], int filterSize);
void codebrix_pick_save_file(NSWindow* _Nullable window, int64_t context, const char* _Nullable prompt, const char* _Nullable identifier, const char* _Nullable suggestedFileName, PickerLocationId suggestedStartLocation, char* _Nonnull filters[_Nullable], int filterSize);

NS_ASSUME_NONNULL_END
