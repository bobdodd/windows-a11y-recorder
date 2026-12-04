package io.github.bobdodd.a11yrecorder.navigationfixture;

import android.app.AlertDialog;
import android.content.Intent;
import android.os.Bundle;
import android.widget.LinearLayout;

/**
 * The second screen of the navigation fixture, opened by Open next screen in
 * the app's own task. From top to bottom:
 *
 * 1. Return to start: closes this screen, so the tester never needs Back to
 *    get to the first screen again.
 * 2. Open list: a list whose items all open the same item screen.
 * 3. Show dialog: a dialog of this app, which Back or either button closes.
 * 4. Open caught Back screen: a screen that catches Back and asks first.
 * 5. Open overlays screen: panels drawn inside that screen's own window.
 * 6. Open tabs screen: two tabs under a bar that stays in place.
 */
public final class NavigationDetailActivity extends FixtureScreen {
    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        LinearLayout screen = column("Next screen", "Opened by Open next screen, in this app's own task.");
        button(screen, "Return to start", view -> finish());
        button(screen, "Open list", view -> startActivity(new Intent(this, NavigationListActivity.class)));
        button(screen, "Show dialog", view -> new AlertDialog.Builder(this)
            .setTitle("Fixture dialog")
            .setMessage("A dialog of this app. Back, OK or Cancel closes it.")
            .setPositiveButton("OK", null)
            .setNegativeButton("Cancel", null)
            .show());
        button(screen, "Open caught Back screen", view -> startActivity(new Intent(this, NavigationCaughtBackActivity.class)));
        button(screen, "Open overlays screen", view -> startActivity(new Intent(this, NavigationOverlaysActivity.class)));
        button(screen, "Open tabs screen", view -> startActivity(new Intent(this, NavigationTabsActivity.class)));
        setContentView(screen);
    }
}
