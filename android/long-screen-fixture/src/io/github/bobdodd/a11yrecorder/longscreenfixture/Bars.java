package io.github.bobdodd.a11yrecorder.longscreenfixture;

import android.app.Activity;
import android.graphics.Color;
import android.graphics.Insets;
import android.view.Gravity;
import android.view.View;
import android.view.WindowInsets;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;

/**
 * The shared frame of every screen: a fixed bar along the top with the
 * screen's heading and a fixed bar along the bottom, both drawn over the
 * scrolling content. Content passes behind the bars as it scrolls, so a
 * focused item can sit inside its scrolling container yet be covered.
 */
final class Bars {
    final Activity activity;
    final FrameLayout root;
    final LinearLayout top;
    final LinearLayout bottom;
    /** Called once the bars are laid out, with their heights, so content can be padded clear of them. */
    private BarHeights listener;

    interface BarHeights {
        void changed(int top, int bottom);
    }

    Bars(Activity activity, String heading) {
        this.activity = activity;
        root = new FrameLayout(activity);
        root.setBackgroundColor(Color.WHITE);
        root.setOnApplyWindowInsetsListener((view, insets) -> {
            Insets safe = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
            view.setPadding(safe.left, safe.top, safe.right, safe.bottom);
            return WindowInsets.CONSUMED;
        });

        top = new LinearLayout(activity);
        top.setOrientation(LinearLayout.HORIZONTAL);
        top.setGravity(Gravity.CENTER_VERTICAL);
        top.setBackgroundColor(Color.rgb(0x1F, 0x3A, 0x5F));
        top.setPadding(dp(16), dp(8), dp(8), dp(8));
        TextView title = new TextView(activity);
        title.setText(heading);
        title.setTextSize(22);
        title.setTextColor(Color.WHITE);
        title.setAccessibilityHeading(true);
        top.addView(title, new LinearLayout.LayoutParams(0, -2, 1));

        bottom = new LinearLayout(activity);
        bottom.setOrientation(LinearLayout.HORIZONTAL);
        bottom.setBackgroundColor(Color.rgb(0x1F, 0x3A, 0x5F));
        bottom.setPadding(dp(8), dp(4), dp(8), dp(4));
    }

    /** Puts the scrolling content under the bars and the bars over it. */
    void attach(View content, BarHeights heights) {
        listener = heights;
        root.addView(content, new FrameLayout.LayoutParams(-1, -1));
        root.addView(top, new FrameLayout.LayoutParams(-1, -2, Gravity.TOP));
        if (bottom.getChildCount() > 0) {
            root.addView(bottom, new FrameLayout.LayoutParams(-1, -2, Gravity.BOTTOM));
        }
        View.OnLayoutChangeListener measure = (view, l, t, r, b, ol, ot, or, ob) -> report();
        top.addOnLayoutChangeListener(measure);
        bottom.addOnLayoutChangeListener(measure);
        activity.setContentView(root);
    }

    private int lastTop = -1, lastBottom = -1;

    private void report() {
        int t = top.getHeight();
        int b = bottom.getParent() == null ? 0 : bottom.getHeight();
        if (t == lastTop && b == lastBottom) {
            return;
        }
        lastTop = t;
        lastBottom = b;
        if (listener != null) {
            root.post(() -> listener.changed(t, b));
        }
    }

    /** A button in the top bar beside the heading. */
    Button topButton(String label, View.OnClickListener action) {
        Button button = barButton(label, action);
        top.addView(button, new LinearLayout.LayoutParams(-2, dp(48)));
        return button;
    }

    /** A button sharing the bottom bar's width with the others. */
    Button bottomButton(String label, View.OnClickListener action) {
        Button button = barButton(label, action);
        bottom.addView(button, new LinearLayout.LayoutParams(0, dp(48), 1));
        return button;
    }

    private Button barButton(String label, View.OnClickListener action) {
        Button button = new Button(activity);
        button.setText(label);
        button.setAllCaps(false);
        button.setOnClickListener(action);
        return button;
    }

    void toast(String words) {
        Toast.makeText(activity, words, Toast.LENGTH_SHORT).show();
    }

    int dp(int value) {
        return dp(activity, value);
    }

    static int dp(Activity activity, int value) {
        return Math.round(value * activity.getResources().getDisplayMetrics().density);
    }
}
