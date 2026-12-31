//
//  CDBRXNative.m
//

#import "CDBRXNative.h"

static NSMutableSet<NSView*> *elements;
static NSMutableSet<NSView*> *transients;

@interface CDBRXNativeContainer : NSView

@end

@implementation CDBRXNativeContainer : NSView

// behave like UIView/UWP/WinUI, where the origin is top/left, instead of bottom/left
- (BOOL)isFlipped
{
    return YES;
}

// The container is only there for its elements: everywhere else the mouse belongs to SDL's view below it. Where the page
// covers an element (a flyout over a web view, say) the element is only masked, which hides it but does not keep the
// mouse from it, so the mask is asked too.
- (NSView *)hitTest:(NSPoint)point
{
    NSView *hit = [super hitTest:point];
    if (!hit || hit == self) {
        return nil;
    }

    NSView *element = hit;
    while (element.superview && element.superview != self) {
        element = element.superview;
    }

    CALayer *mask = element.layer.mask;
    if ([mask isKindOfClass:CAShapeLayer.class]) {
        // `point` is in the superview's coordinates, the path is relative to the origin of the element
        NSPoint p = [self convertPoint:point fromView:self.superview];
        p.x -= element.frame.origin.x;
        p.y -= element.frame.origin.y;
        CGPathRef path = ((CAShapeLayer *)mask).path;
        if (!path || !CGPathContainsPoint(path, NULL, p, true)) {
            return nil;
        }
    }
    return hit;
}

@end

static NSView* _Nullable codebrix_native_find_container(NSWindow *window)
{
    for (NSView *view in window.contentView.subviews) {
        if ([view isKindOfClass:CDBRXNativeContainer.class]) {
            return view;
        }
    }
    return nil;
}

// SDL adds its Metal view when it needs one, which can be after the container. (Its text input view has no size.)
static void codebrix_native_raise_container(NSView *container)
{
    NSView *content = container.superview;
    NSArray<NSView *> *views = content.subviews;
    for (NSInteger i = (NSInteger)views.count - 1; i >= 0 && views[i] != container; i--) {
        if (!NSIsEmptyRect(views[i].frame)) {
            [content addSubview:container positioned:NSWindowAbove relativeTo:nil];
            return;
        }
    }
}

NSView* codebrix_native_container(NSWindow *window)
{
    NSView *container = codebrix_native_find_container(window);
    if (!container) {
        NSView *content = window.contentView;
        container = [[CDBRXNativeContainer alloc] initWithFrame:content.bounds];
        container.autoresizingMask = NSViewWidthSizable | NSViewHeightSizable;
        // the elements are clipped with a mask on their layer
        container.wantsLayer = YES;
        [content addSubview:container];
#if DEBUG
        NSLog(@"codebrix_native_container %@ -> %@", window, container);
#endif
    }
    return container;
}

bool codebrix_native_has_focus(NSWindow *window)
{
    NSView *container = codebrix_native_find_container(window);
    NSResponder *responder = window.firstResponder;
    return container && [responder isKindOfClass:NSView.class] && [(NSView *)responder isDescendantOf:container];
}

void codebrix_native_resign_focus(NSWindow *window)
{
    if (!codebrix_native_has_focus(window)) {
        return;
    }

    // SDL gets its text through a view of its own, an NSTextInputClient beside the container. Input methods only work
    // while that view is the first responder.
    NSView *textInput = nil;
    for (NSView *view in window.contentView.subviews) {
        if ([view conformsToProtocol:@protocol(NSTextInputClient)]) {
            textInput = view;
        }
    }
    [window makeFirstResponder:textInput];
}

static CGFloat readNextCoord(const char *svg, int *position, long length)
{
    CGFloat result = NAN;
    if (*position >= length) {
#if DEBUG
        NSLog(@"codebrix_window_clip_svg readNextCoord position:%d >= length:%ld", *position, length);
#endif
        return result;
    }
    const char* start = svg + *position;
    char* end;
    result = strtod(start, &end);
    *position += (int)(end - start);
    return result;
}

bool codebrix_window_clip_svg(NSWindow* window, const char* _Nullable svg)
{
    NSView *container = codebrix_native_find_container(window);
    if (!container) {
        // no native element was ever created for this window
        return true;
    }
    codebrix_native_raise_container(container);

    if (svg) {
        CGFloat scale = window.backingScaleFactor;
#if DEBUG
        NSLog(@"codebrix_window_clip_svg %@ %@ %s scale: %g", window, window.contentView.layer.description, svg, scale);
#endif
        NSArray<__kindof NSView *> *subviews = container.subviews;
        for (int i = 0; i < subviews.count; i++) {
            NSView* view = subviews[i];
            NSRect frame = view.frame;
            // if called too early the element might not have been arranged and it's values cannot be used yet
            if (NSIsEmptyRect(frame))
                return false;

            CGFloat vx = frame.origin.x;
            CGFloat vy = frame.origin.y;
#if DEBUG
            NSLog(@"codebrix_window_clip_svg subview %d %@ layer %@ mask %@", i, view, view.layer, view.layer.mask);
#endif
            CGMutablePathRef path = CGPathCreateMutable();
            // small subset of an SVG path parser handling trusted input of integer-based points
            long length = strlen(svg);
            for (int i=0; i < length;) {
                CGFloat x, y, x2, y2, x3, y3;
                char op = svg[i];
                switch (op) {
                    case 'M':
                        i++; // skip M
                        x = readNextCoord(svg, &i, length);
                        i++; // skip separator
                        y = readNextCoord(svg, &i, length);
                        // there might not be a separator (not required before the next op)
#if DEBUG_PARSER
                        NSLog(@"codebrix_window_clip_svg parsing CGPathMoveToPoint %g %g - position %d", x, y, i);
#endif
                        x = (x / scale - vx);
                        y = (y / scale - vy);
                        CGPathMoveToPoint(path, nil, x, y);
                        break;
                    case 'L':
                        i++; // skip L
                        x = readNextCoord(svg, &i, length);
                        i++; // skip separator
                        y = readNextCoord(svg, &i, length);
                        // there might not be a separator (not required before the next op)
#if DEBUG_PARSER
                        NSLog(@"codebrix_window_clip_svg parsing CGPathAddLineToPoint %g %g - position %d", x, y, i);
#endif
                        x = (x / scale - vx);
                        y = (y / scale - vy);
                        CGPathAddLineToPoint(path, nil, x, y);
                        break;
                    case 'Q':
                        i++; // skip Z
                        x = readNextCoord(svg, &i, length);
                        i++; // skip separator
                        y = readNextCoord(svg, &i, length);
                        i++; // skip separator
                        x2 = readNextCoord(svg, &i, length);
                        i++; // skip separator
                        y2 = readNextCoord(svg, &i, length);
                        // there might not be a separator (not required before the next op)
#if DEBUG_PARSER
                        NSLog(@"codebrix_window_clip_svg parsing CGPathAddQuadCurveToPoint %g %g %g %g - position %d", x, y, x2, y2, i);
#endif
                        x = (x / scale - vx);
                        y = (y / scale - vy);
                        x2 = (x2 / scale - vx);
                        y2 = (y2 / scale - vy);
                        CGPathAddQuadCurveToPoint(path, nil, x, y, x2, y2);
                        break;
                    case 'C':
                        i++; // skip C
                        x = readNextCoord(svg, &i, length);
                        i++; // skip separator
                        y = readNextCoord(svg, &i, length);
                        i++; // skip separator
                        x2 = readNextCoord(svg, &i, length);
                        i++; // skip separator
                        y2 = readNextCoord(svg, &i, length);
                        i++; // skip separator
                        x3 = readNextCoord(svg, &i, length);
                        i++; // skip separator
                        y3 = readNextCoord(svg, &i, length);
                        // there might not be a separator (not required before the next op)
                        x = (x / scale - vx);
                        y = (y / scale - vy);
                        x2 = (x2 / scale - vx);
                        y2 = (y2 / scale - vy);
                        x3 = (x3 / scale - vx);
                        y3 = (y3 / scale - vy);
                        CGPathAddCurveToPoint(path, nil, x, y, x2, y2, x3, y3);
                        break;
                    case 'Z':
                        i++; // skip Z
#if DEBUG_PARSER
                        NSLog(@"codebrix_window_clip_svg parsing CGPathCloseSubpath - position %d", i);
#endif
                        CGPathCloseSubpath(path);
                        break;
                    default:
#if DEBUG
                        if (op != ' ') {
                            NSLog(@"codebrix_window_clip_svg parsing unknown op %c at position %d", op, i);
                        }
#endif
                        i++; // skip unknown op
                        break;
                }
            }
            CAShapeLayer* mask = (CAShapeLayer*)view.layer.mask;
            if (mask == nil) {
                view.layer.mask = mask = [[CAShapeLayer alloc] init];
            }
            mask.fillColor = NSColor.blueColor.CGColor; // anything but clearColor
            mask.fillRule = kCAFillRuleEvenOdd;
            mask.path = path;
            CGPathRelease(path); // the layer has its own copy
        }
    } else {
#if DEBUG
        NSLog(@"codebrix_window_clip_svg %@ %@ reset", window, window.contentView.layer.description);
#endif
        NSArray<__kindof NSView *> *subviews = container.subviews;
        for (int i = 0; i < subviews.count; i++) {
            NSView* view = subviews[i];
#if DEBUG
            NSLog(@"codebrix_window_clip_svg reset subview %d %@ layer %@ mask %@", i, view, view.layer, view.layer.mask);
#endif
            CAShapeLayer* mask = (CAShapeLayer*)view.layer.mask;
            if (mask != nil) {
                mask.fillColor = NSColor.clearColor.CGColor;
                mask.fillRule = kCAFillRuleEvenOdd;
                mask.path = nil;
            }
        }
    }
    return true;
}

@implementation UNORedView : NSView

@synthesize originalSuperView;

// make the background red for easier tracking
- (BOOL)wantsUpdateLayer
{
    return !self.hidden;
}

- (void)updateLayer
{
    self.layer.backgroundColor = NSColor.redColor.CGColor;
}

- (void)detach {
    // nothing needed
}

- (void)dispose {
#if DEBUG
    NSLog(@"UNORedView %p disposing with superview %p", self, self.superview);
#endif
    if (self.superview) {
        [self removeFromSuperview];
    }
}

@end

NSView* codebrix_native_create_sample(NSWindow *window, const char* _Nullable text)
{
    // no NSLabel on macOS
    NSTextField* label = [[NSTextField alloc] initWithFrame:NSMakeRect(0, 0, 100, 100)];
    label.bezeled = NO;
    label.drawsBackground = NO;
    label.editable = NO;
    label.selectable = NO;
    label.stringValue = [NSString stringWithUTF8String:text];
    label.frame = NSMakeRect(0, 0, label.fittingSize.width, label.fittingSize.height);

    UNORedView* sample = [[UNORedView alloc] initWithFrame:label.frame];
    [sample addSubview:label];
#if DEBUG
    NSLog(@"codebrix_native_create_sample #%p label: %@", sample, label.stringValue);
#endif
    sample.originalSuperView = codebrix_native_container(window);
    return sample;
}

void codebrix_native_arrange(NSView<UNONativeElement> *element, double arrangeLeft, double arrangeTop, double arrangeWidth, double arrangeHeight)
{
    NSRect arrange = NSMakeRect(arrangeLeft, arrangeTop, arrangeWidth, arrangeHeight);
    element.frame = arrange;
#if DEBUG
    NSLog(@"codebrix_native_arrange %p arrange(%g,%g,%g,%g)", element,
          arrangeLeft, arrangeTop, arrangeWidth, arrangeHeight);
#endif
}

void codebrix_native_attach(NSView<UNONativeElement>* element)
{
#if DEBUG
    NSLog(@"!!codebrix_native_attach %p", element);
#endif
    bool already_attached = NO;
    if (!elements) {
        elements = [[NSMutableSet alloc] initWithCapacity:10];
    } else {
        already_attached = [elements containsObject:element];
    }
#if DEBUG
    NSLog(@"codebrix_native_attach %p -> %s attached", element, already_attached ? "already" : "not previously");
#endif
    if (!already_attached) {
        // note: it's too early to add a mask since the layer has not been set yet
        [elements addObject:element];
    }
    if (element.originalSuperView) {
        [element.originalSuperView addSubview:element];
        codebrix_native_raise_container(element.originalSuperView);
    }
}

void codebrix_native_detach(NSView<UNONativeElement>* element)
{
#if DEBUG
    NSLog(@"codebrix_native_detach %p", element);
#endif
    element.layer.mask = nil;

    // the keyboard does not stay with a view that goes
    NSResponder *responder = element.window.firstResponder;
    if ([responder isKindOfClass:NSView.class] && [(NSView *)responder isDescendantOf:element]) {
        codebrix_native_resign_focus(element.window);
    }

    if (!transients) {
        transients = [[NSMutableSet alloc] initWithCapacity:10];
    }
    // once removed from superview the instance can be freed by the runtime unless we keep another reference to it
    [transients addObject:element];
    [elements removeObject:element];
    [element removeFromSuperview];
}

bool codebrix_native_is_attached(NSView<UNONativeElement>* element)
{
    bool attached = elements ? [elements containsObject:element] : NO;
#if DEBUG
    NSLog(@"codebrix_native_is_attached %s", attached ? "YES" : "NO");
#endif
    return attached;
}

void codebrix_native_measure(NSView<UNONativeElement>* element, double childWidth, double childHeight, double availableWidth, double availableHeight, double* width, double* height)
{
    CGSize size = element.subviews.firstObject.frame.size;
    
    double resolvedWidth = isfinite(availableWidth) ? availableWidth : (isfinite(childWidth) ? childWidth : -1.0);
    double resolvedHeight = isfinite(availableHeight) ? availableHeight : (isfinite(childHeight) ? childHeight : -1.0);
    if (resolvedWidth < 0)
    {
        resolvedWidth = size.width;
    }
    if (resolvedHeight < 0)
    {
        resolvedHeight = size.height;
    }

    *width = resolvedWidth;
    *height = resolvedHeight;
#if DEBUG
    NSLog(@"codebrix_native_measure %p : child %g x %g / available %g x %g -> %g x %g", element, childWidth, childHeight, availableWidth, availableHeight, *width, *height);
#endif
}

void codebrix_native_set_opacity(NSView<UNONativeElement>* element, double opacity)
{
#if DEBUG
    NSLog(@"codebrix_native_set_opacity #%p : %g -> %g", element, element.alphaValue, opacity);
#endif
    element.alphaValue = opacity;
}

void codebrix_native_dispose(NSView<UNONativeElement>* element)
{
#if DEBUG
    NSLog(@"codebrix_native_dispose #%p", element);
#endif
    [element dispose];
    [transients removeObject:element];
}
