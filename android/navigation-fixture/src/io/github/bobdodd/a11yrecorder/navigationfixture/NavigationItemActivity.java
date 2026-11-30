package io.github.bobdodd.a11yrecorder.navigationfixture;

import android.content.Intent;
import android.os.Bundle;
import android.widget.LinearLayout;

/**
 * The screen every list item opens, with the item's number in its heading.
 * Open next screen again goes back to the existing Next screen and closes the
 * screens above it, so it is a cycle in the app's navigation.
 */
public final class NavigationItemActivity extends FixtureScreen {
    static final String ITEM = "item";

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        int item = getIntent().getIntExtra(ITEM, 1);
        LinearLayout screen = column("Item " + item, "Every list item opens this screen with its own number.");
        button(screen, "Return to list", view -> finish());
        button(screen, "Open next screen again", view -> startActivity(new Intent(this, NavigationDetailActivity.class)
            .addFlags(Intent.FLAG_ACTIVITY_CLEAR_TOP | Intent.FLAG_ACTIVITY_SINGLE_TOP)));
        setContentView(screen);
    }
}
