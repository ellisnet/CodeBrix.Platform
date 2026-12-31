//
//  CDBRXPickers.m
//

#import "CDBRXPickers.h"
#import <UniformTypeIdentifiers/UniformTypeIdentifiers.h>

static codebrix_picker_completed_fn_ptr picker_completed;

void codebrix_set_picker_callback(codebrix_picker_completed_fn_ptr p)
{
    picker_completed = p;
}

static void complete_picker(int64_t context, NSArray<NSURL*> * _Nullable urls)
{
    int32_t count = 0;
    char **paths = NULL;
    if (urls.count > 0) {
        paths = (char **)calloc(urls.count, sizeof(char*));
        for (NSURL *url in urls) {
            // copied, since UTF8String only lives as long as its string
            const char *path = url.path.UTF8String;
            if (path) {
                paths[count++] = strdup(path);
            }
        }
    }
#if DEBUG
    NSLog(@"complete_picker %lld -> %d path(s) %@", context, count, urls);
#endif
    picker_completed(context, paths, count);
    for (int32_t i = 0; i < count; i++) {
        free(paths[i]);
    }
    free(paths);
}

// never `runModal`: it would stop the main loop, which SDL runs, until the user is done
static void show_panel(NSSavePanel *panel, NSWindow * _Nullable window, void (^completed)(NSModalResponse result))
{
    if (window) {
        [panel beginSheetModalForWindow:window completionHandler:completed];
    } else {
        [panel beginWithCompletionHandler:completed];
    }
}

NSURL* get_best_location(int32_t suggestedStartLocation)
{
    NSSearchPathDirectory path;

    switch (suggestedStartLocation) {
        case PickerLocationIdDocumentsLibrary:
            path = NSDocumentDirectory;
            break;
        case PickerLocationIdComputerFolder:
            return [NSURL URLWithString:@"file:///"];
        case PickerLocationIdDesktop:
            path = NSDesktopDirectory;
            break;
        case PickerLocationIdDownloads:
            path = NSDownloadsDirectory;
            break;
        case PickerLocationIdHomeGroup:
            path = NSSharedPublicDirectory;
            break;
        case PickerLocationIdMusicLibrary:
            path = NSMusicDirectory;
            break;
        case PickerLocationIdPicturesLibrary:
            path = NSPicturesDirectory;
            break;
        case PickerLocationIdVideosLibrary:
            path = NSMoviesDirectory;
            break;
        case PickerLocationIdObjects3D:
#if DEBUG
            NSLog(@"get_best_location %d -> no extact match, suggesting Home directory", suggestedStartLocation);
#endif
            return [NSURL URLWithString:NSHomeDirectory()];
        case PickerLocationIdUnspecified:
#if DEBUG
            NSLog(@"get_best_location %d -> unspecified", suggestedStartLocation);
#endif
            return nil;
        default:
#if DEBUG
            NSLog(@"get_best_location %d -> unknown value", suggestedStartLocation);
#endif
            return nil;
    }

    return [[NSFileManager defaultManager] URLsForDirectory:path inDomains:NSUserDomainMask][0];
}

NSArray<UTType*>* get_allowed(char* filters[], int filterSize)
{
    NSMutableArray<UTType*> *allowed = [[NSMutableArray alloc] initWithCapacity:filterSize];
    for (int i=0; i < filterSize; i++) {
        NSString *ext = [NSString stringWithUTF8String:filters[i]];
        // unknown extensions resolve to a dynamic type that still matches by extension
        UTType *type = [UTType typeWithFilenameExtension:ext];
        if (type) {
            [allowed addObject:type];
        }
    }
    return allowed;
}

void codebrix_pick_single_folder(NSWindow* _Nullable window, int64_t context, const char* _Nullable prompt, const char* _Nullable identifier, PickerLocationId suggestedStartLocation)
{
    NSOpenPanel *panel = [NSOpenPanel openPanel];
    // based on settings from uno/src/Platform.UWP/Storage/Pickers/FolderPicker.macOS.cs
    // filters are not applied in WinUI so we don't set them up here
    panel.canChooseDirectories = true;
    panel.canChooseFiles = false;
    panel.directoryURL = get_best_location(suggestedStartLocation);
    if (identifier) {
        panel.identifier = [NSString stringWithUTF8String:identifier];
    }
    if (prompt) {
        panel.prompt = [NSString stringWithUTF8String:prompt];
    }

    show_panel(panel, window, ^(NSModalResponse result) {
        complete_picker(context, result == NSModalResponseOK && panel.URL ? @[panel.URL] : nil);
    });
}

void codebrix_pick_single_file(NSWindow* _Nullable window, int64_t context, const char* _Nullable prompt, const char* _Nullable identifier, PickerLocationId suggestedStartLocation, char* filters[], int filterSize)
{
    NSOpenPanel *panel = [NSOpenPanel openPanel];
    // based on settings from uno/src/Platform.UWP/Storage/Pickers/FileOpenPicker.macOS.cs
    panel.allowedContentTypes = get_allowed(filters, filterSize);
    panel.canChooseDirectories = false;
    panel.canChooseFiles = true;
    panel.allowsMultipleSelection = false;
    panel.directoryURL = get_best_location(suggestedStartLocation);
    if (identifier) {
        panel.identifier = [NSString stringWithUTF8String:identifier];
    }
    if (prompt) {
        panel.prompt = [NSString stringWithUTF8String:prompt];
    }

    show_panel(panel, window, ^(NSModalResponse result) {
        complete_picker(context, result == NSModalResponseOK && panel.URL ? @[panel.URL] : nil);
    });
}

void codebrix_pick_multiple_files(NSWindow* _Nullable window, int64_t context, const char* _Nullable prompt, const char* _Nullable identifier, PickerLocationId suggestedStartLocation, char* filters[], int filterSize)
{
    NSOpenPanel *panel = [NSOpenPanel openPanel];
    // based on settings from uno/src/Platform.UWP/Storage/Pickers/FileOpenPicker.macOS.cs
    panel.allowedContentTypes = get_allowed(filters, filterSize);
    panel.canChooseDirectories = false;
    panel.canChooseFiles = true;
    panel.allowsMultipleSelection = true;
    panel.directoryURL = get_best_location(suggestedStartLocation);
    if (identifier) {
        panel.identifier = [NSString stringWithUTF8String:identifier];
    }
    if (prompt) {
        panel.prompt = [NSString stringWithUTF8String:prompt];
    }

    show_panel(panel, window, ^(NSModalResponse result) {
        complete_picker(context, result == NSModalResponseOK ? panel.URLs : nil);
    });
}

void codebrix_pick_save_file(NSWindow* _Nullable window, int64_t context, const char* _Nullable prompt, const char* _Nullable identifier, const char* _Nullable suggestedFileName, PickerLocationId suggestedStartLocation, char* filters[], int filterSize)
{
    NSSavePanel *panel = [NSSavePanel savePanel];
    // based on settings from uno/src/Platform.UWP/Storage/Pickers/FileSavePicker.macOS.cs
    panel.allowsOtherFileTypes = true;
    panel.allowedContentTypes = get_allowed(filters, filterSize);
    panel.directoryURL = get_best_location(suggestedStartLocation);
    if (identifier) {
        panel.identifier = [NSString stringWithUTF8String:identifier];
    }
    if (prompt) {
        panel.prompt = [NSString stringWithUTF8String:prompt];
    }
    if (suggestedFileName) {
        panel.nameFieldStringValue = [NSString stringWithUTF8String:suggestedFileName];
    }

    show_panel(panel, window, ^(NSModalResponse result) {
        complete_picker(context, result == NSModalResponseOK && panel.URL ? @[panel.URL] : nil);
    });
}
