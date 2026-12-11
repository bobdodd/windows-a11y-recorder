package io.github.bobdodd.a11yrecorder.companion;

import android.accessibilityservice.AccessibilityService;
import android.accessibilityservice.AccessibilityServiceInfo;
import android.accessibilityservice.GestureDescription;
import android.accessibilityservice.MagnificationConfig;
import android.content.ComponentName;
import android.graphics.Path;
import android.graphics.Point;
import android.graphics.Rect;
import android.hardware.display.DisplayManager;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.view.Display;
import android.view.accessibility.AccessibilityManager;
import android.view.accessibility.AccessibilityNodeInfo;
import android.view.accessibility.AccessibilityWindowInfo;

import android.os.Bundle;

import java.util.List;
import java.util.function.BiConsumer;
import java.util.function.BooleanSupplier;

/**
 * Serializes scoped companion touch requests, checks ordinary keyboard
 * routing, and, from protocol 13, sends one accessibility scroll action to a
 * container the recorder names, or one slow drag inside it.
 */
final class TalkBackNavigation {
    private static final String TALKBACK = "com.google.android.marvin.talkback";
    private static final String TALKBACK_CLASS = TALKBACK + ".TalkBackService";
    private static final long MAX_REQUEST_AGE_NS = 750_000_000L;
    private static final long SWIPE_MS = 180;
    // Long enough for the list's velocity to fall to nothing before the finger lifts.
    private static final long HOLD_MS = 300;
    // How far, in pixels, the held finger moves across the drag and back, so that Android is sent touch moves while it
    // is held; along the drag it does not move at all.
    private static final float HOLD_WOBBLE = 1f;
    private final AccessibilityService service;
    private final Handler main = new Handler(Looper.getMainLooper());
    private boolean inFlight;

    TalkBackNavigation(AccessibilityService service) {
        this.service = service;
    }

    void request(boolean next, int windowId, String packageName, Rect bounds, long received,
            BooleanSupplier connected, BiConsumer<String, Long> finish) {
        main.post(() -> {
            if (!connected.getAsBoolean() || System.nanoTime() - received > MAX_REQUEST_AGE_NS || inFlight) {
                finish.accept("expired-or-busy", 0L);
                return;
            }
            try {
                if (!talkBackReady()) {
                    finish.accept("talkback-unavailable", 0L);
                    return;
                }
                if (!activeAppMatches(windowId, packageName)) {
                    finish.accept("scope-changed", 0L);
                    return;
                }
                float x1 = bounds.left + bounds.width() * .28f;
                float x2 = bounds.left + bounds.width() * .72f;
                float y = bounds.exactCenterY();
                if (bounds.left < 0 || bounds.top < 0 || bounds.width() < 200 || bounds.height() < 160 ||
                        !clearPath(windowId, bounds, new Rect((int)x1, (int)y, (int)x2 + 1, (int)y + 1), true, false)) {
                    finish.accept("scope-changed", 0L);
                    return;
                }
                Path path = new Path();
                path.moveTo(next ? x1 : x2, y);
                path.lineTo(next ? x2 : x1, y);
                dispatch(path, SWIPE_MS, received, connected, finish);
            } catch (RuntimeException exception) {
                inFlight = false;
                finish.accept("gesture-refused", 0L);
            }
        });
    }

    void probe(String type, int windowId, String packageName, Rect bounds, int x, int y,
            int width, int height, int rotation, long received, BooleanSupplier connected,
            BiConsumer<String, Long> finish) {
        main.post(() -> {
            if (!connected.getAsBoolean() || System.nanoTime() - received > MAX_REQUEST_AGE_NS || inFlight) {
                finish.accept("expired-or-busy", 0L);
                return;
            }
            try {
                boolean explore = "interaction-explore".equals(type);
                boolean keyboard = "interaction-tab-guard".equals(type);
                AccessibilityManager manager = service.getSystemService(AccessibilityManager.class);
                if (manager == null || !unmagnified() ||
                        (explore ? !talkBackReady() : manager.isTouchExplorationEnabled())) {
                    finish.accept(explore ? "talkback-unavailable" : "direct-touch-unavailable", 0L);
                    return;
                }
                DisplayManager displays = service.getSystemService(DisplayManager.class);
                Display display = displays == null ? null : displays.getDisplay(Display.DEFAULT_DISPLAY);
                Point size = new Point();
                if (display != null) {
                    display.getRealSize(size);
                }
                if (display == null || display.getDisplayId() != Display.DEFAULT_DISPLAY ||
                        display.getRotation() * 90 != rotation || size.x != width || size.y != height ||
                        x < 2 || y < 2 || x >= width - 2 || y >= height - 2 ||
                        !bounds.contains(x - 1, y - 1) || !bounds.contains(x + 1, y + 1) ||
                        !activeAppMatches(windowId, packageName) ||
                        !clearPath(windowId, bounds, new Rect(x - 1, y - 1, x + 2, y + 2), false, keyboard)) {
                    finish.accept("scope-changed", 0L);
                    return;
                }
                if (keyboard) {
                    finish.accept("ready", System.nanoTime());
                    return;
                }
                Path path = new Path();
                path.moveTo(x, y);
                dispatch(path, explore ? 380 : 55, received, connected, finish);
            } catch (RuntimeException exception) {
                inFlight = false;
                finish.accept("gesture-refused", 0L);
            }
        });
    }

    /**
     * Sends one accessibility action to the node at {@code path}, the child
     * positions from the window's root, once its class, view id and bounds
     * are those the recorder saw, so a request made from an older tree never
     * acts on another node. The status is "accepted" or "refused" from
     * Android's answer, which says only whether the app took the action, not
     * whether anything moved; the recorder checks that from the next tree.
     */
    void scroll(int windowId, String packageName, Rect bounds, int[] path, String className, String viewId,
            Rect nodeBounds, String action, long received, BooleanSupplier connected,
            BiConsumer<String, Long> finish) {
        main.post(() -> {
            if (!connected.getAsBoolean() || System.nanoTime() - received > MAX_REQUEST_AGE_NS || inFlight) {
                finish.accept("expired-or-busy", 0L);
                return;
            }
            int id = scrollAction(action);
            if (id == 0) {
                finish.accept("unsupported-action", 0L);
                return;
            }
            AccessibilityNodeInfo node = null;
            try {
                if (!unmagnified() || !activeAppMatches(windowId, packageName) ||
                        // An action is not a touch: windows above the app do not
                        // stand in its way, so the path checked is empty.
                        !clearPath(windowId, bounds, new Rect(), false, false)) {
                    finish.accept("scope-changed", 0L);
                    return;
                }
                node = find(windowId, path);
                if (node == null || !matches(node, className, viewId, nodeBounds)) {
                    finish.accept("node-changed", 0L);
                    return;
                }
                long started = System.nanoTime();
                boolean taken = node.performAction(id, (Bundle) null);
                finish.accept(taken ? "accepted" : "refused", started);
            } catch (RuntimeException exception) {
                finish.accept("gesture-refused", 0L);
            } finally {
                if (node != null) {
                    node.recycle();
                }
            }
        });
    }

    /**
     * Drags one finger slowly from (x1, y1) to (x2, y2), then holds it still
     * along the drag for a moment before lifting, so the list follows the
     * finger and is not flung. Only without TalkBack's touch exploration,
     * where one finger drags rather than explores.
     */
    void drag(int windowId, String packageName, Rect bounds, int x1, int y1, int x2, int y2,
            int width, int height, int rotation, long durationMs, long received, BooleanSupplier connected,
            BiConsumer<String, Long> finish) {
        main.post(() -> {
            if (!connected.getAsBoolean() || System.nanoTime() - received > MAX_REQUEST_AGE_NS || inFlight) {
                finish.accept("expired-or-busy", 0L);
                return;
            }
            try {
                AccessibilityManager manager = service.getSystemService(AccessibilityManager.class);
                if (manager == null || !unmagnified() || manager.isTouchExplorationEnabled()) {
                    finish.accept("direct-touch-unavailable", 0L);
                    return;
                }
                DisplayManager displays = service.getSystemService(DisplayManager.class);
                Display display = displays == null ? null : displays.getDisplay(Display.DEFAULT_DISPLAY);
                Point size = new Point();
                if (display != null) {
                    display.getRealSize(size);
                }
                Rect swept = new Rect(Math.min(x1, x2) - 1, Math.min(y1, y2) - 1, Math.max(x1, x2) + 2, Math.max(y1, y2) + 2);
                if (display == null || display.getRotation() * 90 != rotation || size.x != width || size.y != height ||
                        durationMs < 100 || durationMs > 10_000 || !inside(x1, y1, width, height) ||
                        !inside(x2, y2, width, height) || !bounds.contains(swept) ||
                        !activeAppMatches(windowId, packageName) ||
                        !clearPath(windowId, bounds, swept, false, false)) {
                    finish.accept("scope-changed", 0L);
                    return;
                }
                Path move = new Path();
                move.moveTo(x1, y1);
                move.lineTo(x2, y2);
                GestureDescription.StrokeDescription stroke =
                        new GestureDescription.StrokeDescription(move, 0, durationMs, true);
                long started = System.nanoTime();
                inFlight = service.dispatchGesture(new GestureDescription.Builder().addStroke(stroke).build(),
                        new AccessibilityService.GestureResultCallback() {
                            @Override
                            public void onCompleted(GestureDescription ignored) {
                                hold(stroke, x2, y2, Math.abs(y2 - y1) >= Math.abs(x2 - x1), started, finish);
                            }

                            @Override
                            public void onCancelled(GestureDescription ignored) {
                                inFlight = false;
                                finish.accept("gesture-cancelled", started);
                            }
                        }, main);
                if (!inFlight) {
                    finish.accept("gesture-refused", 0L);
                }
            } catch (RuntimeException exception) {
                inFlight = false;
                finish.accept("gesture-refused", 0L);
            }
        });
    }

    /**
     * Holds the finger at (x, y) before it lifts. A finger that does not move
     * at all sends Android no touch moves, and a list such as Android's
     * ListView works out its fling from the moves before it takes in the
     * lift, so it would still fling at the drag's speed. The held finger
     * instead moves a pixel across the drag and back, sideways for a drag up
     * or down when vertical is true, so the moves go on with no speed along
     * the drag.
     */
    private void hold(GestureDescription.StrokeDescription previous, int x, int y, boolean vertical, long started,
            BiConsumer<String, Long> finish) {
        try {
            Path still = new Path();
            still.moveTo(x, y);
            if (vertical) {
                still.lineTo(x + HOLD_WOBBLE, y);
            } else {
                still.lineTo(x, y + HOLD_WOBBLE);
            }
            still.lineTo(x, y);
            GestureDescription.StrokeDescription stroke = previous.continueStroke(still, 0, HOLD_MS, false);
            inFlight = service.dispatchGesture(new GestureDescription.Builder().addStroke(stroke).build(),
                    new AccessibilityService.GestureResultCallback() {
                        @Override
                        public void onCompleted(GestureDescription ignored) {
                            inFlight = false;
                            finish.accept("dispatched", started);
                        }

                        @Override
                        public void onCancelled(GestureDescription ignored) {
                            inFlight = false;
                            finish.accept("gesture-cancelled", started);
                        }
                    }, main);
            if (!inFlight) {
                finish.accept("gesture-cancelled", started);
            }
        } catch (RuntimeException exception) {
            inFlight = false;
            finish.accept("gesture-cancelled", started);
        }
    }

    private static boolean inside(int x, int y, int width, int height) {
        return x >= 2 && y >= 2 && x < width - 2 && y < height - 2;
    }

    private static int scrollAction(String action) {
        switch (action) {
            case "forward":
                return AccessibilityNodeInfo.ACTION_SCROLL_FORWARD;
            case "backward":
                return AccessibilityNodeInfo.ACTION_SCROLL_BACKWARD;
            case "down":
                return AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_DOWN.getId();
            case "up":
                return AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_UP.getId();
            case "left":
                return AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_LEFT.getId();
            case "right":
                return AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_RIGHT.getId();
            case "show-on-screen":
                return AccessibilityNodeInfo.AccessibilityAction.ACTION_SHOW_ON_SCREEN.getId();
            default:
                return 0;
        }
    }

    private AccessibilityNodeInfo find(int windowId, int[] path) {
        if (Build.VERSION.SDK_INT >= 33) {
            // From the app, not the cache, as each tree snapshot is read.
            service.clearCache();
        }
        List<AccessibilityWindowInfo> windows = service.getWindows();
        AccessibilityNodeInfo node = null;
        try {
            for (AccessibilityWindowInfo window : windows) {
                if (window.getId() == windowId) {
                    node = window.getRoot();
                    break;
                }
            }
        } finally {
            for (AccessibilityWindowInfo window : windows) {
                window.recycle();
            }
        }
        for (int position : path) {
            if (node == null) {
                return null;
            }
            AccessibilityNodeInfo child = position >= 0 && position < node.getChildCount() ? node.getChild(position) : null;
            node.recycle();
            node = child;
        }
        if (node != null) {
            node.refresh();
        }
        return node;
    }

    private static boolean matches(AccessibilityNodeInfo node, String className, String viewId, Rect expected) {
        CharSequence actualClass = node.getClassName();
        String actualId = node.getViewIdResourceName();
        Rect actual = new Rect();
        node.getBoundsInScreen(actual);
        return className.contentEquals(actualClass == null ? "" : actualClass) &&
                (viewId.isEmpty() ? actualId == null || actualId.isEmpty() : viewId.equals(actualId)) &&
                actual.equals(expected);
    }

    private boolean unmagnified() {
        AccessibilityService.MagnificationController controller = service.getMagnificationController();
        if (Build.VERSION.SDK_INT >= 33) {
            MagnificationConfig config = controller.getMagnificationConfig();
            return config != null && config.getScale() == 1f &&
                    (Build.VERSION.SDK_INT < 34 || !config.isActivated());
        }
        return controller.getScale() == 1f;
    }

    private void dispatch(Path path, long duration, long received, BooleanSupplier connected,
            BiConsumer<String, Long> finish) {
        GestureDescription gesture = new GestureDescription.Builder()
                .addStroke(new GestureDescription.StrokeDescription(path, 0, duration)).build();
        if (!connected.getAsBoolean() || System.nanoTime() - received > MAX_REQUEST_AGE_NS) {
            finish.accept("expired-or-busy", 0L);
            return;
        }
        long started = System.nanoTime();
        inFlight = service.dispatchGesture(gesture, new AccessibilityService.GestureResultCallback() {
            @Override
            public void onCompleted(GestureDescription ignored) {
                inFlight = false;
                finish.accept("dispatched", started);
            }

            @Override
            public void onCancelled(GestureDescription ignored) {
                inFlight = false;
                finish.accept("gesture-cancelled", started);
            }
        }, main);
        if (!inFlight) {
            finish.accept("gesture-refused", 0L);
        }
    }

    private boolean talkBackReady() {
        AccessibilityManager manager = service.getSystemService(AccessibilityManager.class);
        if (manager == null || !manager.isTouchExplorationEnabled()) {
            return false;
        }
        boolean found = false;
        for (AccessibilityServiceInfo info : manager.getEnabledAccessibilityServiceList(
                AccessibilityServiceInfo.FEEDBACK_ALL_MASK)) {
            ComponentName component = ComponentName.unflattenFromString(info.getId());
            if (component == null) {
                return false;
            }
            if (TALKBACK.equals(component.getPackageName()) && TALKBACK_CLASS.equals(component.getClassName())) {
                found = true;
            } else if (!service.getPackageName().equals(component.getPackageName())) {
                // Another service could handle the same gesture.
                return false;
            }
        }
        return found;
    }

    private boolean activeAppMatches(int windowId, String packageName) {
        AccessibilityNodeInfo root = service.getRootInActiveWindow();
        if (root == null) {
            return false;
        }
        try {
            return root.getWindowId() == windowId && packageName.contentEquals(root.getPackageName() == null
                    ? "" : root.getPackageName());
        } finally {
            root.recycle();
        }
    }

    private boolean clearPath(int windowId, Rect expected, Rect path, boolean requireAccessibilityFocus, boolean keyboard) {
        // getWindows() returns windows on the default display, where the gesture is dispatched.
        List<AccessibilityWindowInfo> windows = service.getWindows();
        try {
            AccessibilityWindowInfo app = null;
            for (AccessibilityWindowInfo window : windows) {
                if (window.getId() == windowId && window.getType() == AccessibilityWindowInfo.TYPE_APPLICATION
                        && window.isActive() && (!requireAccessibilityFocus || window.isAccessibilityFocused())
                        && (!keyboard || window.isFocused())
                        && !window.isInPictureInPictureMode()) {
                    app = window;
                    break;
                }
            }
            if (app == null) {
                return false;
            }
            Rect actual = new Rect();
            app.getBoundsInScreen(actual);
            if (!actual.equals(expected)) {
                return false;
            }
            for (AccessibilityWindowInfo window : windows) {
                if (window.getLayer() > app.getLayer() && !keyboard) {
                    window.getBoundsInScreen(actual);
                    if (Rect.intersects(actual, path)) {
                        return false;
                    }
                }
            }
            return true;
        } finally {
            for (AccessibilityWindowInfo window : windows) {
                window.recycle();
            }
        }
    }
}
