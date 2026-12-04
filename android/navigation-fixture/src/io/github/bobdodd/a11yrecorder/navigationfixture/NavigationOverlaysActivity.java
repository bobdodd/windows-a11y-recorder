package io.github.bobdodd.a11yrecorder.navigationfixture;

import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.os.Build;
import android.os.Bundle;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.view.accessibility.AccessibilityNodeInfo;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.window.OnBackInvokedCallback;
import android.window.OnBackInvokedDispatcher;

/**
 * Panels drawn inside this screen's own window, as Compose and Flutter
 * dialogs and many bottom sheets are, not in a window of their own. Each
 * darkens the screen behind it with a layer over the whole window. From top
 * to bottom:
 *
 * 1. Show reachable panel: the fault. The screen behind stays in the tree
 *    and in the keyboard order, the layer lets taps through to it, and the
 *    panel has no pane title and takes no focus.
 * 2. Show modal panel: done correctly. The screen behind is hidden from
 *    accessibility services and the keyboard while it is open, the panel has
 *    a pane title and takes TalkBack's focus, and a tap outside it closes it.
 * 3. Show bottom sheet: a sheet along the bottom, done as the modal panel
 *    is, whose node can be dismissed. Small and Large each choose a size and
 *    close it.
 * 4. Count taps: counts taps in the status line under it, so a tap that
 *    reaches the screen behind a panel shows.
 *
 * Back and each panel's close button close an open panel. Only one panel is
 * open at a time.
 */
public final class NavigationOverlaysActivity extends FixtureScreen {
    private FrameLayout root;
    private LinearLayout screen;
    private TextView status;
    private View layer;
    private View opener;
    private int taps;
    private OnBackInvokedCallback closeOnBack;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        screen = column("Overlays", "Each button opens a panel drawn inside this screen's own window.");
        button(screen, "Show reachable panel", view -> showReachable(view));
        button(screen, "Show modal panel", view -> showModal(view));
        button(screen, "Show bottom sheet", view -> showSheet(view));
        button(screen, "Count taps", view -> status.setText("Taps counted: " + ++taps));
        status = new TextView(this);
        status.setText("Taps counted: 0");
        LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(-1, -2);
        place.topMargin = dp(12);
        screen.addView(status, place);
        root = new FrameLayout(this);
        root.addView(screen, new FrameLayout.LayoutParams(-1, -1));
        setContentView(root);
    }

    /** The fault: a darkened layer that leaves the screen behind it reachable by every method. */
    private void showReachable(View from) {
        LinearLayout card = card("Reachable panel", "The screen behind this panel can still be reached.");
        open(from, darkLayer(false), card, Gravity.CENTER, false);
        closeButton(card, "Close panel");
    }

    /** Done correctly: the screen behind is hidden while the panel is open. */
    private void showModal(View from) {
        LinearLayout card = card("Modal panel", "The screen behind this panel is hidden until it closes.");
        card.setAccessibilityPaneTitle("Modal panel");
        open(from, darkLayer(true), card, Gravity.CENTER, true);
        Button close = closeButton(card, "Close panel");
        focusInside(card, close);
    }

    /** A bottom sheet, done as the modal panel is, whose node can be dismissed. */
    private void showSheet(View from) {
        LinearLayout sheet = card("Choose a size", "A bottom sheet drawn inside this screen's own window.");
        sheet.setAccessibilityPaneTitle("Bottom sheet");
        GradientDrawable shape = new GradientDrawable();
        shape.setColor(Color.WHITE);
        float round = dp(16);
        shape.setCornerRadii(new float[] { round, round, round, round, 0, 0, 0, 0 });
        sheet.setBackground(shape);
        sheet.setPadding(dp(16), dp(16), dp(16), dp(16) + safe.bottom);
        sheet.setAccessibilityDelegate(new View.AccessibilityDelegate() {
            @Override
            public void onInitializeAccessibilityNodeInfo(View host, AccessibilityNodeInfo info) {
                super.onInitializeAccessibilityNodeInfo(host, info);
                info.setDismissable(true);
                info.addAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_DISMISS);
            }

            @Override
            public boolean performAccessibilityAction(View host, int action, Bundle arguments) {
                if (action == AccessibilityNodeInfo.ACTION_DISMISS) {
                    close();
                    return true;
                }
                return super.performAccessibilityAction(host, action, arguments);
            }
        });
        open(from, darkLayer(true), sheet, Gravity.BOTTOM, true);
        Button small = button(sheet, "Small", view -> choose("Small"));
        button(sheet, "Large", view -> choose("Large"));
        closeButton(sheet, "Close sheet");
        focusInside(sheet, small);
    }

    private void choose(String size) {
        status.setText("Size chosen: " + size);
        close();
    }

    private LinearLayout card(String heading, String note) {
        LinearLayout card = new LinearLayout(this);
        card.setOrientation(LinearLayout.VERTICAL);
        GradientDrawable shape = new GradientDrawable();
        shape.setColor(Color.WHITE);
        shape.setCornerRadius(dp(12));
        card.setBackground(shape);
        card.setPadding(dp(16), dp(16), dp(16), dp(16));
        card.setClickable(true);
        TextView title = new TextView(this);
        title.setText(heading);
        title.setTextSize(20);
        title.setTextColor(Color.BLACK);
        title.setAccessibilityHeading(true);
        card.addView(title, new LinearLayout.LayoutParams(-1, -2));
        TextView words = new TextView(this);
        words.setText(note);
        words.setTextColor(Color.DKGRAY);
        LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(-1, -2);
        place.topMargin = dp(8);
        card.addView(words, place);
        return card;
    }

    /** A layer over the whole window that darkens it; when it is modal it takes taps and closes the panel. */
    private FrameLayout darkLayer(boolean modal) {
        FrameLayout dark = new FrameLayout(this);
        dark.setBackgroundColor(0x99000000);
        if (modal) {
            dark.setOnClickListener(view -> close());
            dark.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
            dark.setFocusable(false);
        }
        return dark;
    }

    private void open(View from, FrameLayout dark, LinearLayout panel, int gravity, boolean modal) {
        close();
        opener = from;
        int side = gravity == Gravity.BOTTOM ? 0 : dp(24);
        FrameLayout.LayoutParams place = new FrameLayout.LayoutParams(-1, ViewGroup.LayoutParams.WRAP_CONTENT, gravity);
        place.setMargins(side, 0, side, 0);
        dark.addView(panel, place);
        root.addView(dark, new FrameLayout.LayoutParams(-1, -1));
        layer = dark;
        if (modal) {
            screen.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO_HIDE_DESCENDANTS);
            screen.setDescendantFocusability(ViewGroup.FOCUS_BLOCK_DESCENDANTS);
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            closeOnBack = this::close;
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT, closeOnBack);
        }
    }

    private Button closeButton(LinearLayout panel, String label) {
        return button(panel, label, view -> close());
    }

    /** Puts TalkBack's focus on the panel's heading and the keyboard's focus on its first control. */
    private void focusInside(LinearLayout panel, Button first) {
        panel.post(() -> {
            panel.getChildAt(0).performAccessibilityAction(AccessibilityNodeInfo.ACTION_ACCESSIBILITY_FOCUS, null);
            first.requestFocus();
        });
    }

    private void close() {
        if (layer == null) {
            return;
        }
        root.removeView(layer);
        layer = null;
        screen.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_AUTO);
        screen.setDescendantFocusability(ViewGroup.FOCUS_BEFORE_DESCENDANTS);
        if (closeOnBack != null && Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            getOnBackInvokedDispatcher().unregisterOnBackInvokedCallback(closeOnBack);
            closeOnBack = null;
        }
        View back = opener;
        opener = null;
        if (back != null) {
            back.post(() -> {
                back.requestFocus();
                back.performAccessibilityAction(AccessibilityNodeInfo.ACTION_ACCESSIBILITY_FOCUS, null);
            });
        }
    }

    /** Back before Android 13, where the callback above is not available. */
    @Override
    @SuppressWarnings("deprecation")
    public void onBackPressed() {
        if (layer != null) {
            close();
        } else {
            super.onBackPressed();
        }
    }
}
