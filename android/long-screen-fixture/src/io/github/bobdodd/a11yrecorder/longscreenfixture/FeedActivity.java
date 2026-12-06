package io.github.bobdodd.a11yrecorder.longscreenfixture;

import android.app.Activity;
import android.graphics.Color;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.AbsListView;
import android.widget.BaseAdapter;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.ProgressBar;
import android.widget.TextView;

/**
 * A feed that never ends. Its items come in three kinds, a story with a
 * button, a photo with a caption and a button, and a short tip, in a
 * repeating order with new words each time. Near the end a "Loading more
 * stories" row shows for a moment and then more items arrive, so the
 * footer with the feed's own links keeps being pushed further away.
 */
public final class FeedActivity extends Activity {
    private static final int FIRST = 12;
    private static final int MORE = 10;
    private static final long LOADING_MS = 1500;
    private static final String[] TOPICS = {"rivers", "bridges", "markets", "gardens", "trains", "harbours", "libraries", "orchards", "lighthouses", "bakeries"};
    private static final String[] PLACES = {"Lakefield", "Norwood", "Havelock", "Bancroft", "Millbrook", "Apsley", "Buckhorn", "Keene"};
    /** The order the kinds repeat in: story, photo, story, tip. */
    private static final int[] PATTERN = {0, 1, 0, 2};

    private final Handler main = new Handler(Looper.getMainLooper());
    private Bars bars;
    private int count = FIRST;
    private boolean loading;
    private View loadingRow;
    private BaseAdapter adapter;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        bars = new Bars(this, "Feed");
        ListView list = new ListView(this);
        list.setClipToPadding(false);
        list.setItemsCanFocus(true);
        adapter = new BaseAdapter() {
            @Override
            public int getCount() {
                return count;
            }

            @Override
            public Object getItem(int position) {
                return position;
            }

            @Override
            public long getItemId(int position) {
                return position;
            }

            @Override
            public int getViewTypeCount() {
                return 3;
            }

            @Override
            public int getItemViewType(int position) {
                return PATTERN[position % PATTERN.length];
            }

            @Override
            public boolean isEnabled(int position) {
                return false;
            }

            @Override
            public View getView(int position, View reused, ViewGroup parent) {
                return item(position, reused);
            }
        };

        LinearLayout loadingBox = new LinearLayout(this);
        loadingBox.setOrientation(LinearLayout.HORIZONTAL);
        loadingBox.setGravity(Gravity.CENTER);
        loadingBox.setPadding(0, dp(16), 0, dp(16));
        ProgressBar spinner = new ProgressBar(this);
        loadingBox.addView(spinner, new LinearLayout.LayoutParams(dp(32), dp(32)));
        TextView loadingWords = new TextView(this);
        loadingWords.setText("Loading more stories");
        loadingWords.setPadding(dp(12), 0, 0, 0);
        loadingBox.addView(loadingWords);
        loadingBox.setVisibility(View.GONE);
        loadingRow = loadingBox;
        LinearLayout loadingHolder = new LinearLayout(this);
        loadingHolder.addView(loadingBox, new LinearLayout.LayoutParams(-1, -2));
        list.addFooterView(loadingHolder, null, false);

        LinearLayout footer = new LinearLayout(this);
        footer.setOrientation(LinearLayout.VERTICAL);
        footer.setPadding(dp(16), dp(24), dp(16), dp(24));
        footer.setBackgroundColor(Color.rgb(0xE8, 0xEE, 0xF5));
        TextView about = new TextView(this);
        about.setText("About this feed");
        about.setTextSize(18);
        about.setAccessibilityHeading(true);
        footer.addView(about);
        footer.addView(footerButton("Feed help", "Feed help shown"), new LinearLayout.LayoutParams(-2, dp(48)));
        footer.addView(footerButton("Contact us", "Contact details shown"), new LinearLayout.LayoutParams(-2, dp(48)));
        footer.addView(footerButton("Privacy", "Privacy notice shown"), new LinearLayout.LayoutParams(-2, dp(48)));
        list.addFooterView(footer, null, false);

        list.setAdapter(adapter);
        list.setOnScrollListener(new AbsListView.OnScrollListener() {
            @Override
            public void onScrollStateChanged(AbsListView view, int scrollState) {
            }

            @Override
            public void onScroll(AbsListView view, int first, int visible, int total) {
                // Within three items of the last one: fetch more.
                if (!loading && first + visible >= count - 3) {
                    loadMore();
                }
            }
        });
        bars.bottomButton("Newest", view -> list.setSelection(0));
        bars.attach(list, (top, bottom) -> list.setPadding(0, top, 0, bottom));
    }

    @Override
    protected void onDestroy() {
        super.onDestroy();
        main.removeCallbacksAndMessages(null);
    }

    private void loadMore() {
        loading = true;
        loadingRow.setVisibility(View.VISIBLE);
        main.postDelayed(() -> {
            count += MORE;
            loadingRow.setVisibility(View.GONE);
            adapter.notifyDataSetChanged();
            loading = false;
        }, LOADING_MS);
    }

    private View item(int position, View reused) {
        int kind = PATTERN[position % PATTERN.length];
        LinearLayout box = reused instanceof LinearLayout ? (LinearLayout) reused : null;
        if (box == null) {
            box = new LinearLayout(this);
            box.setOrientation(LinearLayout.VERTICAL);
            box.setPadding(dp(16), dp(12), dp(16), dp(12));
            if (kind == 1) {
                View photo = new View(this);
                box.addView(photo, new LinearLayout.LayoutParams(-1, dp(120)));
            }
            TextView words = new TextView(this);
            words.setTextSize(kind == 2 ? 14 : 16);
            box.addView(words);
            if (kind != 2) {
                Button open = new Button(this);
                open.setAllCaps(false);
                open.setFocusable(true);
                box.addView(open, new LinearLayout.LayoutParams(-2, dp(48)));
            }
        }
        String topic = TOPICS[(position * 7) % TOPICS.length];
        String place = PLACES[(position * 3) % PLACES.length];
        int number = position + 1;
        TextView words = (TextView) box.getChildAt(kind == 1 ? 1 : 0);
        if (kind == 0) {
            words.setText("Story " + number + ": The " + topic + " of " + place);
            Button open = (Button) box.getChildAt(1);
            open.setText("Read story");
            open.setOnClickListener(view -> bars.toast("Story " + number + " opened"));
        } else if (kind == 1) {
            box.getChildAt(0).setBackgroundColor(Color.rgb(0x40 + (position * 37) % 0x80, 0x60, 0x90));
            box.getChildAt(0).setContentDescription("Photo of " + topic + " in " + place);
            words.setText("Photo " + number + ": " + place + " " + topic);
            Button open = (Button) box.getChildAt(2);
            open.setText("Open photo");
            open.setOnClickListener(view -> bars.toast("Photo " + number + " opened"));
        } else {
            words.setText("Tip " + number + ": Visit " + place + " early to see its " + topic + ".");
        }
        box.setBackgroundColor(kind == 2 ? Color.rgb(0xFF, 0xF8, 0xE1) : Color.WHITE);
        return box;
    }

    private Button footerButton(String label, String shown) {
        Button button = new Button(this);
        button.setText(label);
        button.setAllCaps(false);
        button.setOnClickListener(view -> bars.toast(shown));
        return button;
    }

    private int dp(int value) {
        return Bars.dp(this, value);
    }
}
