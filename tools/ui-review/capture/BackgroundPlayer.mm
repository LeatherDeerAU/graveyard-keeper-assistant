// Process-local entry point for the disposable Unity 2020 macOS app only.
// The regular player and all other applications keep their normal AppKit behaviour.
#import <AppKit/AppKit.h>
#import <objc/runtime.h>
#include <unistd.h>

extern int PlayerMain(int argc, const char **argv);

static IMP replace(Class cls, SEL selector, IMP implementation) {
    Method method = class_getInstanceMethod(cls, selector);
    if (!method) _exit(70);
    return method_setImplementation(method, implementation);
}

static void ignoreActivation(id, SEL, BOOL) {}
static BOOL rejectPolicyChange(id, SEL, NSApplicationActivationPolicy policy) {
    return policy == NSApplicationActivationPolicyProhibited;
}

static void (*orderWindow)(NSWindow *, SEL, NSWindowOrderingMode, NSInteger);
static void backgroundOrder(NSWindow *window, SEL selector, NSWindowOrderingMode mode, NSInteger relative) {
    // Keep a drawable Metal surface for WaitForEndOfFrame, even on Retina displays.
    window.ignoresMouseEvents = YES;
    window.alphaValue = 0;
    window.hasShadow = NO;
    orderWindow(window, selector, mode, relative);
}

int main(int argc, const char **argv) {
    @autoreleasepool {
        if (!getenv("KEEPER_CAPTURE_JOB") ||
            ![NSBundle.mainBundle.bundleIdentifier isEqualToString:@"local.keeper.capture"]) return 71;
        replace(NSApplication.class, @selector(activateIgnoringOtherApps:), (IMP)ignoreActivation);
        replace(NSApplication.class, @selector(setActivationPolicy:), (IMP)rejectPolicyChange);
        orderWindow = (decltype(orderWindow))replace(NSWindow.class, @selector(orderWindow:relativeTo:),
                                                      (IMP)backgroundOrder);
        NSNotificationCenter *events = NSNotificationCenter.defaultCenter;
        for (NSString *name in @[NSApplicationDidBecomeActiveNotification, NSWindowDidBecomeKeyNotification]) {
            [events addObserverForName:name object:nil queue:nil usingBlock:^(NSNotification *event) {
                NSLog(@"Keeper QA: unexpected activation %@", event.name);
                _exit(72);
            }];
        }
        [events addObserverForName:NSApplicationWillFinishLaunchingNotification object:nil queue:nil
                        usingBlock:^(NSNotification *event) {
            if (NSApp.activationPolicy != NSApplicationActivationPolicyProhibited) _exit(73);
            NSLog(@"Keeper QA: background only, activation prohibited");
        }];
        [events addObserverForName:NSApplicationDidFinishLaunchingNotification object:nil queue:nil
                        usingBlock:^(NSNotification *event) {
            if (NSApp.active || NSApp.keyWindow || NSApp.activationPolicy != NSApplicationActivationPolicyProhibited)
                _exit(74);
        }];
        return PlayerMain(argc, argv);
    }
}
