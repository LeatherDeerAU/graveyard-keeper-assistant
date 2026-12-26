// Process-local entry point for the disposable Unity 2020 macOS app only.
// The regular player and all other applications keep their normal AppKit behaviour.
#import <AppKit/AppKit.h>
#import <objc/runtime.h>
#include <stdint.h>
#include <string.h>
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
static bool fastWaitRequested, operatorLaunchApproved, backgroundLaunchVerified, backgroundWindowOrdered;

static void backgroundOrder(NSWindow *window, SEL selector, NSWindowOrderingMode mode, NSInteger relative) {
    // Keep a drawable Metal surface for WaitForEndOfFrame, even on Retina displays.
    window.ignoresMouseEvents = YES;
    window.alphaValue = 0;
    window.hasShadow = NO;
    orderWindow(window, selector, mode, relative);
    if (mode != NSWindowOut) backgroundWindowOrdered = true;
}

// Read-only attestation for the QA coroutine. Unity's focus flag can describe
// its own player loop even when AppKit has never activated the isolated app.
extern "C" __attribute__((used, visibility("default"))) uint32_t KeeperQABackgroundCheck() {
    uint32_t flags = (fastWaitRequested ? 1u : 0u) | (operatorLaunchApproved ? 256u : 0u);
    if (![NSThread isMainThread]) return flags;
    flags |= 2u;
    if (backgroundLaunchVerified) flags |= 4u;
    if (NSApp.activationPolicy == NSApplicationActivationPolicyProhibited) flags |= 8u;
    if (!NSApp.active && !NSRunningApplication.currentApplication.active) flags |= 16u;
    bool noKey = NSApp.keyWindow == nil;
    bool inert = true;
    for (NSWindow *window in NSApp.windows) {
        if ([window isKeyWindow]) noKey = false;
        if ([window isVisible] && (!window.ignoresMouseEvents || window.alphaValue > 0)) inert = false;
    }
    if (noKey) flags |= 32u;
    if (inert) flags |= 64u;
    if (backgroundWindowOrdered) flags |= 128u;
    return flags;
}

int main(int argc, const char **argv) {
    @autoreleasepool {
        if (!getenv("KEEPER_CAPTURE_JOB") ||
            ![NSBundle.mainBundle.bundleIdentifier isEqualToString:@"local.keeper.capture"]) return 71;
        const char *fastWait = getenv("KEEPER_CAPTURE_FAST_WAIT");
        fastWaitRequested = fastWait && strcmp(fastWait, "1") == 0 &&
            [[NSBundle.mainBundle objectForInfoDictionaryKey:@"LSBackgroundOnly"] boolValue];
        const char *operatorMode = getenv("KEEPER_CAPTURE_OPERATOR");
        if (operatorMode && strcmp(operatorMode, "1") == 0) {
            bool noAudio = false;
            for (int i = 1; i < argc; i++) if (strcmp(argv[i], "-noaudio") == 0) noAudio = true;
            operatorLaunchApproved = noAudio && !fastWaitRequested &&
                [[NSBundle.mainBundle objectForInfoDictionaryKey:@"LSBackgroundOnly"] boolValue];
            if (!operatorLaunchApproved) return 75;
        }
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
            backgroundLaunchVerified = true;
        }];
        return PlayerMain(argc, argv);
    }
}
