package io.github.bobdodd.a11yrecorder.explorefixture;

import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;

/**
 * The fixture's switches. Each default is the hard behaviour the fixture
 * exists to show; the other setting is the plain behaviour, for checking
 * that a rule does no harm when the hazard is absent.
 *
 * Set them when starting the app, for example:
 *   adb shell am start -n io.github.bobdodd.a11yrecorder.explorefixture/.ExploreHomeActivity --ez sheet_scroll_events true
 * They are kept until changed, so a recorder that opens the app again from
 * its launcher entry meets the same behaviour. --ez reset true puts every
 * switch back to its default.
 */
final class Switches {
    /** Back on the layers card selects the other tab and leaves the card open (default), or closes the card. */
    static final String BACK_CLOSES_CARD = "back_closes_card";
    /** The sheet sends TYPE_VIEW_SCROLLED when its panel moves; off by default. */
    static final String SHEET_SCROLL_EVENTS = "sheet_scroll_events";
    /** Pixels of a drag the sheet does not follow, as touch slop; 20 by default. */
    static final String DRAG_LOSS_PX = "drag_loss_px";
    /** Pixels the panel carries on after a fast release, as a fling; 10 by default. */
    static final String FLING_PX = "fling_px";
    /** Back closes the account prompt; off by default, so Back leaves it shown. */
    static final String PROMPT_BACK_CLOSES = "prompt_back_closes";
    /** The drawer's rows carry their words as a content description; off by default. */
    static final String DRAWER_ROWS_LABELLED = "drawer_rows_labelled";
    /** The prompt's checkbox and button are single controls, not a holder with the control inside; off by default. */
    static final String PROMPT_SINGLE_CONTROLS = "prompt_single_controls";

    private static final String FILE = "switches";
    private static final String[] FLAGS = {
        BACK_CLOSES_CARD, SHEET_SCROLL_EVENTS, PROMPT_BACK_CLOSES, DRAWER_ROWS_LABELLED, PROMPT_SINGLE_CONTROLS };
    private static final String[] NUMBERS = { DRAG_LOSS_PX, FLING_PX };

    private final SharedPreferences saved;

    Switches(Context context) {
        saved = context.getSharedPreferences(FILE, Context.MODE_PRIVATE);
    }

    /** Saves any switch the starting intent sets. */
    void take(Intent intent) {
        if (intent == null) {
            return;
        }
        SharedPreferences.Editor edit = saved.edit();
        if (intent.getBooleanExtra("reset", false)) {
            edit.clear();
        }
        for (String flag : FLAGS) {
            if (intent.hasExtra(flag)) {
                edit.putBoolean(flag, intent.getBooleanExtra(flag, false));
            }
        }
        for (String number : NUMBERS) {
            if (intent.hasExtra(number)) {
                edit.putInt(number, Math.max(0, intent.getIntExtra(number, 0)));
            }
        }
        edit.apply();
    }

    boolean on(String flag) {
        return saved.getBoolean(flag, false);
    }

    int dragLoss() {
        return saved.getInt(DRAG_LOSS_PX, 20);
    }

    int fling() {
        return saved.getInt(FLING_PX, 10);
    }

    /** One line naming every switch and its setting, for the home screen's status. */
    String describe() {
        StringBuilder line = new StringBuilder();
        for (String flag : FLAGS) {
            line.append(flag).append('=').append(on(flag)).append(' ');
        }
        line.append(DRAG_LOSS_PX).append('=').append(dragLoss()).append(' ');
        line.append(FLING_PX).append('=').append(fling());
        return line.toString();
    }
}
