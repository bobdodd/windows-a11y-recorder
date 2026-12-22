package io.github.bobdodd.a11yrecorder.companion;

import android.accessibilityservice.AccessibilityService;
import android.os.Handler;
import android.os.Looper;

import java.util.function.BiConsumer;

/**
 * From protocol 14, hides the on-screen keyboard while the recorder tests an
 * app with the Tab key, and shows it again afterwards. Tab stands in for a
 * physical keyboard, and with one Android does not show the on-screen
 * keyboard by default; Back, the other way to close it, goes to the app when
 * the keyboard does not take it. Android's soft keyboard controller is used,
 * which changes only whether the keyboard is shown: no input reaches the app.
 *
 * One connection at a time may hide it. The show mode the phone had is kept
 * and put back when that connection asks, when it closes, and when the
 * service stops. Every change runs on the main thread and is read back from
 * Android, so a reply says what Android reported after the change.
 */
final class SoftKeyboard {
    private final AccessibilityService service;
    private final Handler main = new Handler(Looper.getMainLooper());
    // Used on the main thread only.
    private Object owner;
    private int original;

    SoftKeyboard(AccessibilityService service) {
        this.service = service;
    }

    /** Hides the keyboard for one connection; the reply gets a status and the mode Android then reported. */
    void hide(Object client, BiConsumer<String, Integer> reply) {
        main.post(() -> {
            AccessibilityService.SoftKeyboardController controller = service.getSoftKeyboardController();
            if (owner != null && owner != client) {
                reply.accept("soft-keyboard-busy", controller.getShowMode());
                return;
            }
            if (owner == null) {
                original = controller.getShowMode();
            }
            boolean set = controller.setShowMode(AccessibilityService.SHOW_MODE_HIDDEN);
            int now = controller.getShowMode();
            if (!set || now != AccessibilityService.SHOW_MODE_HIDDEN) {
                controller.setShowMode(original);
                owner = null;
                reply.accept("soft-keyboard-refused", now);
                return;
            }
            owner = client;
            reply.accept("hidden", now);
        });
    }

    /** Puts back the show mode the phone had before this connection hid the keyboard. */
    void restore(Object client, BiConsumer<String, Integer> reply) {
        main.post(() -> {
            AccessibilityService.SoftKeyboardController controller = service.getSoftKeyboardController();
            if (owner != client) {
                // Nothing of this connection's to put back.
                reply.accept("restored", controller.getShowMode());
                return;
            }
            controller.setShowMode(original);
            owner = null;
            int now = controller.getShowMode();
            reply.accept(now == original ? "restored" : "restore-failed", now);
        });
    }

    /** Puts the show mode back when the connection that hid the keyboard closes. */
    void released(Object client) {
        main.post(() -> {
            if (owner == client) {
                service.getSoftKeyboardController().setShowMode(original);
                owner = null;
            }
        });
    }
}
