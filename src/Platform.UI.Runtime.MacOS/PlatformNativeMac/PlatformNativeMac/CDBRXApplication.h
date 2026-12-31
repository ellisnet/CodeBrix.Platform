//
//  CDBRXApplication.h
//

#pragma once

#import "PlatformNativeMac.h"

NS_ASSUME_NONNULL_BEGIN

// SDL owns NSApplication and its delegate. Nothing here may create or replace either of them; before SDL has started,
// only codebrix_application_set_name may be called.

bool codebrix_application_set_name(const char *name);
// Commented out: it used non-public macOS API (App Review guideline 2.5.1). See the note in CDBRXApplication.m.
//void codebrix_application_update_running_name(void);

void codebrix_application_set_badge(const char *badge);
bool codebrix_application_open_url(const char *url);
bool codebrix_application_query_url_support(const char *url);
bool codebrix_application_is_bundled(void);

NS_ASSUME_NONNULL_END
