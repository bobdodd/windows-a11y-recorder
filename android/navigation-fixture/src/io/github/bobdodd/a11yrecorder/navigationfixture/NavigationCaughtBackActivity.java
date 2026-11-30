package io.github.bobdodd.a11yrecorder.navigationfixture;

import android.app.AlertDialog;
import android.os.Build;
import android.os.Bundle;
import android.widget.LinearLayout;
import android.window.OnBackInvokedDispatcher;

/**
 * A screen that catches Back, as a screen with unsaved changes does. Back
 * shows a Leave this screen? dialog instead of closing the screen: Stay
 * closes the dialog and Leave closes the screen. Return to next screen closes
 * it with no question.
 */
public final class NavigationCaughtBackActivity extends FixtureScreen {
    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        LinearLayout screen = column("Caught Back", "Back asks before it leaves this screen.");
        button(screen, "Return to next screen", view -> finish());
        setContentView(screen);
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT, this::ask);
        }
    }

    /** Back before Android 13, where the callback above is not available. */
    @Override
    @SuppressWarnings("deprecation")
    public void onBackPressed() {
        ask();
    }

    private void ask() {
        new AlertDialog.Builder(this)
            .setTitle("Leave this screen?")
            .setPositiveButton("Leave", (dialog, which) -> finish())
            .setNegativeButton("Stay", null)
            .show();
    }
}
