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
 * A list that comes round to its start: the same seven colour cards repeat
 * in the same order without end, as some pickers and galleries do. The
 * list says it has a vast number of rows, though only seven are different.
 */
public final class LoopActivity extends Activity {
    private static final String[] COLOURS = {"Red", "Orange", "Yellow", "Green", "Blue", "Indigo", "Violet"};
    private static final int[] SWATCHES = {0xffc62828, 0xffef6c00, 0xfff9a825, 0xff2e7d32, 0xff1565c0, 0xff283593, 0xff6a1b9a};

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        Bars bars = new Bars(this, "Colour cards");
        ListView list = new ListView(this);
        list.setClipToPadding(false);
        list.setAdapter(new BaseAdapter() {
            @Override
            public int getCount() {
                return Integer.MAX_VALUE;
            }

            @Override
            public Object getItem(int position) {
                return COLOURS[position % COLOURS.length];
            }

            @Override
            public long getItemId(int position) {
                return position;
            }

            @Override
            public View getView(int position, View reused, ViewGroup parent) {
                TextView row = reused instanceof TextView ? (TextView) reused : new TextView(LoopActivity.this);
                int colour = position % COLOURS.length;
                row.setText(COLOURS[colour] + " card");
                row.setTextSize(18);
                row.setGravity(Gravity.CENTER_VERTICAL);
                row.setPadding(bars.dp(16), 0, bars.dp(16), 0);
                row.setMinHeight(bars.dp(96));
                row.setTextColor(colour == 2 ? Color.BLACK : Color.WHITE);
                row.setBackgroundColor(SWATCHES[colour]);
                return row;
            }
        });
        list.setOnItemClickListener((parent, view, position, id) ->
                bars.toast(COLOURS[position % COLOURS.length] + " card chosen"));
        bars.attach(list, (top, bottom) -> list.setPadding(0, top, 0, bottom));
    }
}
