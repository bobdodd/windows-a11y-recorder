package io.github.bobdodd.a11yrecorder.explorefixture;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.graphics.Insets;
import android.os.Bundle;
import android.view.WindowInsets;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

/**
 * A plain screen reached from the home screen: a heading, a note and a
 * Return button. Back and Return both close it. Every drawer row but one,
 * every sheet row, the search bar and every map marker open one.
 */
public final class ExplorePageActivity extends Activity {
    private static final String TITLE = "title";
    private static final String NOTE = "note";

    static void open(Context from, String title, String note) {
        Intent intent = new Intent(from, ExplorePageActivity.class);
        intent.putExtra(TITLE, title);
        intent.putExtra(NOTE, note);
        from.startActivity(intent);
    }

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        String title = getIntent().getStringExtra(TITLE);
        setTitle(title);
        LinearLayout screen = new LinearLayout(this);
        screen.setOrientation(LinearLayout.VERTICAL);
        screen.setOnApplyWindowInsetsListener((view, insets) -> {
            Insets safe = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
            int side = dp(16);
            view.setPadding(safe.left + side, safe.top + dp(12), safe.right + side, safe.bottom + dp(12));
            return WindowInsets.CONSUMED;
        });

        TextView heading = new TextView(this);
        heading.setId(R.id.page_heading);
        heading.setText(title);
        heading.setTextSize(22);
        heading.setAccessibilityHeading(true);
        screen.addView(heading, new LinearLayout.LayoutParams(-1, -2));

        TextView note = new TextView(this);
        note.setText(getIntent().getStringExtra(NOTE));
        LinearLayout.LayoutParams below = new LinearLayout.LayoutParams(-1, -2);
        below.topMargin = dp(12);
        screen.addView(note, below);

        Button back = new Button(this);
        back.setId(R.id.page_return);
        back.setText("Return");
        back.setAllCaps(false);
        back.setOnClickListener(view -> finish());
        LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(-1, dp(56));
        place.topMargin = dp(16);
        screen.addView(back, place);
        setContentView(screen);
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
}
