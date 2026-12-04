package io.github.bobdodd.a11yrecorder.navigationfixture;

import android.graphics.Color;
import android.graphics.Typeface;
import android.os.Bundle;
import android.view.Gravity;
import android.view.View;
import android.view.accessibility.AccessibilityNodeInfo;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;

/**
 * Two tabs under a bar that stays in place, as an app's tab bar is. The
 * selected tab is marked in the picture and, as the platform's tab bars do,
 * in its node: a tab class name, its place in a one-row collection and its
 * selected state. Each tab shows content of its own shape:
 *
 * - Summary: a line of text and Count visits, which counts in that line.
 * - Details: a line of text, Show tip and Show second tip, each a toast.
 *
 * Summary is selected when the screen opens. Back closes the screen.
 */
public final class NavigationTabsActivity extends FixtureScreen {
    private static final String[] NAMES = { "Summary", "Details" };
    private final TextView[] tabs = new TextView[NAMES.length];
    private FrameLayout content;
    private int selected = -1;
    private int visits;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        LinearLayout screen = column("Tabs", "The bar stays in place; each tab shows its own content.");
        LinearLayout bar = new LinearLayout(this);
        bar.setOrientation(LinearLayout.HORIZONTAL);
        bar.setAccessibilityDelegate(new View.AccessibilityDelegate() {
            @Override
            @SuppressWarnings("deprecation")
            public void onInitializeAccessibilityNodeInfo(View host, AccessibilityNodeInfo info) {
                super.onInitializeAccessibilityNodeInfo(host, info);
                info.setCollectionInfo(AccessibilityNodeInfo.CollectionInfo.obtain(1, NAMES.length, false,
                    AccessibilityNodeInfo.CollectionInfo.SELECTION_MODE_SINGLE));
            }
        });
        for (int index = 0; index < NAMES.length; index++) {
            tabs[index] = tab(index);
            bar.addView(tabs[index], new LinearLayout.LayoutParams(0, dp(48), 1));
        }
        LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(-1, -2);
        place.topMargin = dp(16);
        screen.addView(bar, place);
        content = new FrameLayout(this);
        LinearLayout.LayoutParams below = new LinearLayout.LayoutParams(-1, -2);
        below.topMargin = dp(8);
        screen.addView(content, below);
        select(0);
        setContentView(screen);
    }

    private TextView tab(int index) {
        TextView tab = new TextView(this);
        tab.setText(NAMES[index]);
        tab.setGravity(Gravity.CENTER);
        tab.setTextSize(16);
        tab.setClickable(true);
        tab.setFocusable(true);
        tab.setOnClickListener(view -> select(index));
        tab.setAccessibilityDelegate(new View.AccessibilityDelegate() {
            @Override
            @SuppressWarnings("deprecation")
            public void onInitializeAccessibilityNodeInfo(View host, AccessibilityNodeInfo info) {
                super.onInitializeAccessibilityNodeInfo(host, info);
                info.setClassName("android.app.ActionBar$Tab");
                info.setCollectionItemInfo(AccessibilityNodeInfo.CollectionItemInfo.obtain(0, 1, index, 1, false, index == selected));
                info.setSelected(index == selected);
            }
        });
        return tab;
    }

    private void select(int index) {
        if (index == selected) {
            return;
        }
        selected = index;
        for (int each = 0; each < tabs.length; each++) {
            boolean on = each == index;
            tabs[each].setSelected(on);
            tabs[each].setTypeface(null, on ? Typeface.BOLD : Typeface.NORMAL);
            tabs[each].setTextColor(on ? 0xFF0B57D0 : Color.DKGRAY);
            tabs[each].setBackgroundColor(on ? 0xFFDCE8FF : Color.TRANSPARENT);
        }
        content.removeAllViews();
        LinearLayout page = new LinearLayout(this);
        page.setOrientation(LinearLayout.VERTICAL);
        if (index == 0) {
            TextView line = line("Summary tab. Visits counted: " + visits);
            page.addView(line);
            button(page, "Count visits", view -> line.setText("Summary tab. Visits counted: " + ++visits));
        } else {
            page.addView(line("Details tab. Each button shows a tip."));
            button(page, "Show tip", view -> Toast.makeText(this, "Tip shown", Toast.LENGTH_SHORT).show());
            button(page, "Show second tip", view -> Toast.makeText(this, "Second tip shown", Toast.LENGTH_SHORT).show());
        }
        content.addView(page, new FrameLayout.LayoutParams(-1, -2));
    }

    private TextView line(String words) {
        TextView line = new TextView(this);
        line.setText(words);
        line.setPadding(0, dp(8), 0, 0);
        return line;
    }
}
