package io.github.bobdodd.a11yrecorder.longscreenfixture;

import android.app.Activity;
import android.graphics.Color;
import android.os.Bundle;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.BaseAdapter;
import android.widget.ListView;
import android.widget.TextView;

/**
 * A list of 50 products that recycles its rows: only the rows on screen
 * exist, and a row scrolled away is reused for one coming in. It scrolls
 * under the same fixed bars as the long page.
 */
public final class ProductListActivity extends Activity {
    static final int COUNT = 50;
    private static final String[] KINDS = {"Desk lamp", "Bookshelf", "Armchair", "Side table", "Rug"};

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        Bars bars = new Bars(this, "Products");
        ListView list = new ListView(this);
        list.setClipToPadding(false);
        list.setAdapter(new BaseAdapter() {
            @Override
            public int getCount() {
                return COUNT;
            }

            @Override
            public Object getItem(int position) {
                return name(position);
            }

            @Override
            public long getItemId(int position) {
                return position;
            }

            @Override
            public View getView(int position, View reused, ViewGroup parent) {
                TextView row = reused instanceof TextView ? (TextView) reused : new TextView(ProductListActivity.this);
                row.setText(name(position));
                row.setTextSize(16);
                row.setGravity(Gravity.CENTER_VERTICAL);
                row.setPadding(bars.dp(16), 0, bars.dp(16), 0);
                row.setMinHeight(bars.dp(56));
                row.setBackgroundColor(position % 2 == 0 ? Color.WHITE : Color.rgb(0xF4, 0xF4, 0xF4));
                return row;
            }
        });
        list.setOnItemClickListener((parent, view, position, id) -> bars.toast(name(position) + " shown"));
        bars.bottomButton("Sort", view -> bars.toast("Sorted by name"));
        bars.bottomButton("Filter", view -> bars.toast("Filters shown"));
        bars.attach(list, (top, bottom) -> list.setPadding(0, top, 0, bottom));
    }

    private static String name(int position) {
        return "Product " + (position + 1) + " of " + COUNT + ": " + KINDS[position % KINDS.length] + " " + (position / KINDS.length + 1);
    }
}
