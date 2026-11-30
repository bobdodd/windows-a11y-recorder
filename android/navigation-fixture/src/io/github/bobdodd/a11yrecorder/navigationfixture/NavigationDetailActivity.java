package io.github.bobdodd.a11yrecorder.navigationfixture;

import android.app.Activity;
import android.graphics.Insets;
import android.os.Bundle;
import android.view.WindowInsets;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

/**
 * The second screen of the navigation fixture, opened by Open next screen in
 * the app's own task. Return to start closes it, so the tester never needs
 * Back to get to the first screen again.
 */
public final class NavigationDetailActivity extends Activity {
    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        LinearLayout screen = new LinearLayout(this);
        screen.setOrientation(LinearLayout.VERTICAL);
        screen.setOnApplyWindowInsetsListener((view, insets) -> {
            Insets safe = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
            int side = dp(16);
            view.setPadding(safe.left + side, safe.top + dp(12), safe.right + side, safe.bottom + dp(12));
            return WindowInsets.CONSUMED;
        });

        TextView title = new TextView(this);
        title.setText("Next screen");
        title.setTextSize(22);
        title.setAccessibilityHeading(true);
        screen.addView(title, new LinearLayout.LayoutParams(-1, -2));

        TextView note = new TextView(this);
        note.setText("Opened by Open next screen, in this app's own task.");
        LinearLayout.LayoutParams notePlace = new LinearLayout.LayoutParams(-1, -2);
        notePlace.topMargin = dp(12);
        screen.addView(note, notePlace);

        Button back = new Button(this);
        back.setText("Return to start");
        back.setAllCaps(false);
        back.setOnClickListener(view -> finish());
        LinearLayout.LayoutParams backPlace = new LinearLayout.LayoutParams(-1, dp(56));
        backPlace.topMargin = dp(16);
        screen.addView(back, backPlace);

        setContentView(screen);
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
}
