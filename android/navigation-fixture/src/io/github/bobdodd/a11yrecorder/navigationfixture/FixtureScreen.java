package io.github.bobdodd.a11yrecorder.navigationfixture;

import android.app.Activity;
import android.graphics.Insets;
import android.view.View;
import android.view.WindowInsets;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

/**
 * The layout every screen after the first shares: a heading, a note and
 * full-width buttons in one column, clear of the system bars.
 */
abstract class FixtureScreen extends Activity {
    /** The system bars and display cutout, for content drawn over the column such as a bottom sheet. */
    Insets safe = Insets.NONE;

    LinearLayout column(String heading, String note) {
        LinearLayout screen = new LinearLayout(this);
        screen.setOrientation(LinearLayout.VERTICAL);
        screen.setOnApplyWindowInsetsListener((view, insets) -> {
            safe = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
            int side = dp(16);
            view.setPadding(safe.left + side, safe.top + dp(12), safe.right + side, safe.bottom + dp(12));
            return WindowInsets.CONSUMED;
        });

        TextView title = new TextView(this);
        title.setText(heading);
        title.setTextSize(22);
        title.setAccessibilityHeading(true);
        screen.addView(title, new LinearLayout.LayoutParams(-1, -2));

        TextView words = new TextView(this);
        words.setText(note);
        LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(-1, -2);
        place.topMargin = dp(12);
        screen.addView(words, place);
        return screen;
    }

    Button button(LinearLayout screen, String label, View.OnClickListener action) {
        Button button = new Button(this);
        button.setText(label);
        button.setAllCaps(false);
        button.setOnClickListener(action);
        LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(-1, dp(56));
        place.topMargin = dp(16);
        screen.addView(button, place);
        return button;
    }

    int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
}
