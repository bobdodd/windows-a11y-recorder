package io.github.bobdodd.a11yrecorder.navigationfixture;

import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.graphics.Canvas;
import android.graphics.Insets;
import android.graphics.Paint;
import android.graphics.RectF;
import android.os.Bundle;
import android.provider.Settings;
import android.view.MotionEvent;
import android.view.View;
import android.view.WindowInsets;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

/**
 * A fixed, still screen of controls that take the phone away from it, for
 * testing how screen investigation handles a tap that opens another app or
 * another screen. From top to bottom:
 *
 * 1. Open Android settings: a button that opens Android Settings in its own
 *    task. Android reports a click, then another app comes to the front.
 * 2. Date and time: a custom view that opens Android's date and time
 *    settings in their own task through raw touch only. Android reports no
 *    click, so only the change of app shows the tap's result.
 * 3. Count taps: a button that stays on this screen and counts its taps, so
 *    a click after each return shows that testing continued.
 * 4. Open next screen: a button that opens a second screen of this app in
 *    this app's own task. Opening the app again shows that screen, not this
 *    one, so the run is expected to stop there.
 *
 * Nothing moves except in response to input. Count taps writes to the
 * status text near the top, away from the controls.
 */
public final class NavigationFixtureActivity extends Activity {
    private static final int BLUE = 0xff1f5fa8;
    private static final int WHITE = 0xffffffff;

    private TextView status;
    private int count;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        LinearLayout screen = new LinearLayout(this);
        screen.setOrientation(LinearLayout.VERTICAL);
        screen.setOnApplyWindowInsetsListener((view, insets) -> {
            Insets safe = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
            view.setPadding(safe.left + dp(16), safe.top + dp(12), safe.right + dp(16), safe.bottom + dp(12));
            return WindowInsets.CONSUMED;
        });

        TextView title = new TextView(this);
        title.setText("Navigation fixture");
        title.setTextSize(22);
        title.setAccessibilityHeading(true);
        screen.addView(title, new LinearLayout.LayoutParams(-1, -2));

        status = new TextView(this);
        status.setText("No taps counted");
        status.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        screen.addView(status, spaced(-1, -2));

        // 1. Another app, with an Android click first.
        Button settings = new Button(this);
        settings.setText("Open Android settings");
        settings.setAllCaps(false);
        settings.setOnClickListener(view -> openInOwnTask(new Intent(Settings.ACTION_SETTINGS)));
        screen.addView(settings, spaced(-1, dp(56)));

        // 2. Another app through raw touch only, with no Android click.
        screen.addView(new TouchOnlyOpener(), spaced(-1, dp(56)));

        // 3. Stays on this screen.
        Button counter = new Button(this);
        counter.setText("Count taps");
        counter.setAllCaps(false);
        counter.setOnClickListener(view -> {
            count++;
            status.setText(count == 1 ? "1 tap counted" : count + " taps counted");
        });
        screen.addView(counter, spaced(-1, dp(56)));

        // 4. Another screen of this app, in this app's task. Last, because the
        // run is expected to stop after it.
        Button next = new Button(this);
        next.setText("Open next screen");
        next.setAllCaps(false);
        next.setOnClickListener(view -> startActivity(new Intent(this, NavigationDetailActivity.class)));
        screen.addView(next, spaced(-1, dp(56)));

        setContentView(screen);
    }

    /** Opens a system screen in its own task, as most apps open another app. */
    private void openInOwnTask(Intent intent) {
        intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
        try {
            startActivity(intent);
        } catch (ActivityNotFoundException missing) {
            status.setText("That settings screen is not available on this phone");
        }
    }

    private LinearLayout.LayoutParams spaced(int width, int height) {
        LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(width, height);
        place.topMargin = dp(16);
        return place;
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }

    /**
     * Looks like a button and opens Android's date and time settings, but
     * only through onTouchEvent. It never calls performClick and declares
     * nothing, so Android reports no click.
     */
    private final class TouchOnlyOpener extends View {
        private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Paint text = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final RectF box = new RectF();

        TouchOnlyOpener() {
            super(NavigationFixtureActivity.this);
            fill.setColor(BLUE);
            text.setColor(WHITE);
            text.setTextSize(dp(16));
            text.setTextAlign(Paint.Align.CENTER);
        }

        @Override
        public boolean onTouchEvent(MotionEvent event) {
            if (event.getActionMasked() == MotionEvent.ACTION_UP) {
                openInOwnTask(new Intent(Settings.ACTION_DATE_SETTINGS));
            }
            return true;
        }

        @Override
        protected void onDraw(Canvas canvas) {
            box.set(0, 0, getWidth(), getHeight());
            canvas.drawRoundRect(box, dp(6), dp(6), fill);
            Paint.FontMetrics metrics = text.getFontMetrics();
            canvas.drawText("Date and time", box.centerX(), box.centerY() - (metrics.ascent + metrics.descent) / 2, text);
        }
    }
}
