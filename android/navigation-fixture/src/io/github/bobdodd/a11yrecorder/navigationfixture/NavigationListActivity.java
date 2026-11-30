package io.github.bobdodd.a11yrecorder.navigationfixture;

import android.content.Intent;
import android.os.Bundle;
import android.widget.ArrayAdapter;
import android.widget.LinearLayout;
import android.widget.ListView;

/**
 * A list of three items. Each opens the same item screen with its own words,
 * so the three visits are one screen of the app with different content.
 */
public final class NavigationListActivity extends FixtureScreen {
    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        LinearLayout screen = column("List", "Each item opens the same item screen.");
        ListView list = new ListView(this);
        list.setAdapter(new ArrayAdapter<>(this, android.R.layout.simple_list_item_1,
            new String[] { "Item 1", "Item 2", "Item 3" }));
        list.setOnItemClickListener((parent, view, position, id) -> startActivity(
            new Intent(this, NavigationItemActivity.class).putExtra(NavigationItemActivity.ITEM, position + 1)));
        LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(-1, 0, 1);
        place.topMargin = dp(16);
        screen.addView(list, place);
        setContentView(screen);
    }
}
