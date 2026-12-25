package io.github.bobdodd.a11yrecorder.explorefixture;

import android.app.Activity;
import android.app.Dialog;
import android.content.Intent;
import android.graphics.Color;
import android.graphics.Insets;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.os.Build;
import android.os.Bundle;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.view.Window;
import android.view.WindowInsets;
import android.view.accessibility.AccessibilityNodeInfo;
import android.widget.CheckBox;
import android.widget.FrameLayout;
import android.widget.ImageButton;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.Switch;
import android.widget.TextView;
import android.widget.Toast;
import android.window.OnBackInvokedCallback;
import android.window.OnBackInvokedDispatcher;

/**
 * The explore fixture's home screen, built the way map apps build theirs,
 * so that the exploration hazards seen on a real app meet the recorder
 * every time. All in this activity's one window unless said otherwise:
 *
 * - A map drawn on a TextureView, filling the window. Its markers are not
 *   nodes; a tap on one opens a place screen.
 * - A floating bar: a Main menu button and a Search places row.
 * - Two floating round buttons with no label. The first opens a layers card,
 *   the second shows a message.
 * - The layers card: four switches in a card that wholly covers both round
 *   buttons, with no pane title and no close control. A tap on the map
 *   closes it. Back moves the tab from Nearby to Lines and leaves it open,
 *   unless back_closes_card is set; on Lines a second Back changes nothing,
 *   unless back_tab_toggles is set.
 * - A bottom sheet whose panel slides with no scroll event (SheetLayout).
 *   Its Add favourite place row opens the account prompt, unless
 *   favourite_opens_page is set, so the prompt has a second way in.
 * - A tab bar of two tabs that change the sheet's rows in place.
 * - A drawer opened by Main menu: a panel of six rows with no label of
 *   their own over a dimmed backdrop that TalkBack does not reach, though it
 *   is a node in the full tree. A tap on the backdrop or Back closes it,
 *   sliding the panel out over 250 ms. Five rows open a screen once it has
 *   closed; Account opens a prompt.
 * - The account prompt, in its own full-screen window. Back leaves it shown
 *   unless prompt_back_closes is set; its Close button closes it. Its
 *   checkbox and Continue button are each a clickable holder with the
 *   control inside at the same bounds, unless prompt_single_controls is set.
 */
public final class ExploreHomeActivity extends Activity implements FixtureMapView.Listener {
    private static final String[] TABS = { "Nearby", "Lines" };
    private static final String[] DRAWER_ROWS = { "Notifications", "Saved places", "Settings", "Help", "About", "Account" };

    private Switches switches;
    private Insets safe = Insets.NONE;
    private FrameLayout root;
    private LinearLayout topBar;
    private LinearLayout buttons;
    private SheetLayout sheet;
    private TextView sheetHeading;
    private LinearLayout sheetRows;
    private LinearLayout tabBar;
    private final TextView[] tabs = new TextView[TABS.length];
    private int selected = -1;
    private LinearLayout card;
    private FrameLayout drawer;
    private LinearLayout drawerPanel;
    private boolean drawerClosing;
    private static final long CLOSE_MS = 250;
    private OnBackInvokedCallback backCallback;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        switches = new Switches(this);
        switches.take(getIntent());

        root = new FrameLayout(this);
        root.addView(new FixtureMapView(this, this), new FrameLayout.LayoutParams(-1, -1));
        root.getChildAt(0).setId(R.id.map_view);

        buildTopBar();
        buildButtons();
        buildSheet();
        buildTabBar();
        select(0);

        root.setOnApplyWindowInsetsListener((view, insets) -> {
            safe = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
            place();
            return insets;
        });
        setContentView(root);
    }

    @Override
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        switches.take(intent);
    }

    // The layout.

    private void buildTopBar() {
        topBar = new LinearLayout(this);
        topBar.setOrientation(LinearLayout.HORIZONTAL);
        topBar.setGravity(Gravity.CENTER_VERTICAL);
        topBar.setBackground(rounded(Color.WHITE, 28));
        topBar.setElevation(dp(4));

        ImageButton menu = new ImageButton(this);
        menu.setId(R.id.menu_button);
        menu.setImageResource(android.R.drawable.ic_menu_sort_by_size);
        menu.setBackgroundColor(Color.TRANSPARENT);
        menu.setContentDescription("Main menu");
        menu.setOnClickListener(view -> openDrawer());
        topBar.addView(menu, new LinearLayout.LayoutParams(dp(56), dp(56)));

        LinearLayout search = new LinearLayout(this);
        search.setId(R.id.search_bar);
        search.setGravity(Gravity.CENTER_VERTICAL);
        search.setClickable(true);
        search.setFocusable(true);
        search.setOnClickListener(view -> ExplorePageActivity.open(this, "Search", "Type a place to search for. Fixture screen."));
        TextView words = new TextView(this);
        words.setText("Search places");
        words.setTextSize(16);
        words.setTextColor(Color.DKGRAY);
        search.addView(words);
        topBar.addView(search, new LinearLayout.LayoutParams(0, dp(56), 1));
        root.addView(topBar, new FrameLayout.LayoutParams(-1, dp(56), Gravity.TOP));
    }

    private void buildButtons() {
        buttons = new LinearLayout(this);
        buttons.setOrientation(LinearLayout.VERTICAL);
        ImageButton layers = roundButton(R.id.layers_button, android.R.drawable.ic_dialog_map);
        layers.setOnClickListener(view -> openCard());
        buttons.addView(layers, new LinearLayout.LayoutParams(dp(48), dp(48)));
        ImageButton location = roundButton(R.id.location_button, android.R.drawable.ic_menu_mylocation);
        location.setOnClickListener(view -> Toast.makeText(this, "Showing your place", Toast.LENGTH_SHORT).show());
        LinearLayout.LayoutParams gap = new LinearLayout.LayoutParams(dp(48), dp(48));
        gap.topMargin = dp(8);
        buttons.addView(location, gap);
        root.addView(buttons, new FrameLayout.LayoutParams(-2, -2, Gravity.END | Gravity.CENTER_VERTICAL));
    }

    /** A round floating button with an icon and no label, as the real app's are. */
    private ImageButton roundButton(int id, int icon) {
        ImageButton button = new ImageButton(this);
        button.setId(id);
        button.setImageResource(icon);
        GradientDrawable shape = new GradientDrawable();
        shape.setShape(GradientDrawable.OVAL);
        shape.setColor(Color.WHITE);
        button.setBackground(shape);
        button.setElevation(dp(6));
        return button;
    }

    private void buildSheet() {
        sheet = new SheetLayout(this, switches);
        sheet.setId(R.id.sheet_container);
        LinearLayout panel = new LinearLayout(this);
        panel.setId(R.id.sheet_panel);
        panel.setOrientation(LinearLayout.VERTICAL);
        panel.setBackground(rounded(Color.WHITE, 20));
        panel.setElevation(dp(8));
        panel.setPadding(dp(16), dp(8), dp(16), 0);

        View handle = new View(this);
        handle.setBackground(rounded(Color.LTGRAY, 2));
        handle.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        LinearLayout.LayoutParams handlePlace = new LinearLayout.LayoutParams(dp(40), dp(4));
        handlePlace.gravity = Gravity.CENTER_HORIZONTAL;
        panel.addView(handle, handlePlace);

        sheetHeading = new TextView(this);
        sheetHeading.setId(R.id.sheet_heading);
        sheetHeading.setTextSize(20);
        sheetHeading.setAccessibilityHeading(true);
        LinearLayout.LayoutParams headingPlace = new LinearLayout.LayoutParams(-1, -2);
        headingPlace.topMargin = dp(12);
        panel.addView(sheetHeading, headingPlace);

        sheetRows = new LinearLayout(this);
        sheetRows.setOrientation(LinearLayout.VERTICAL);
        panel.addView(sheetRows, new LinearLayout.LayoutParams(-1, -2));
        sheet.setPanel(panel);
        root.addView(sheet, new FrameLayout.LayoutParams(-1, -1));
    }

    private void buildTabBar() {
        tabBar = new LinearLayout(this);
        tabBar.setId(R.id.tab_bar);
        tabBar.setOrientation(LinearLayout.HORIZONTAL);
        tabBar.setBackgroundColor(Color.WHITE);
        tabBar.setElevation(dp(12));
        tabBar.setAccessibilityDelegate(new View.AccessibilityDelegate() {
            @Override
            @SuppressWarnings("deprecation")
            public void onInitializeAccessibilityNodeInfo(View host, AccessibilityNodeInfo info) {
                super.onInitializeAccessibilityNodeInfo(host, info);
                info.setCollectionInfo(AccessibilityNodeInfo.CollectionInfo.obtain(1, TABS.length, false,
                    AccessibilityNodeInfo.CollectionInfo.SELECTION_MODE_SINGLE));
            }
        });
        int[] ids = { R.id.tab_nearby, R.id.tab_lines };
        for (int index = 0; index < TABS.length; index++) {
            tabs[index] = tab(index, ids[index]);
            tabBar.addView(tabs[index], new LinearLayout.LayoutParams(0, -1, 1));
        }
        root.addView(tabBar, new FrameLayout.LayoutParams(-1, dp(56), Gravity.BOTTOM));
    }

    private TextView tab(int index, int id) {
        TextView tab = new TextView(this);
        tab.setId(id);
        tab.setText(TABS[index]);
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

    /** Places the floating parts clear of the system bars. */
    private void place() {
        int side = dp(12);
        FrameLayout.LayoutParams bar = (FrameLayout.LayoutParams) topBar.getLayoutParams();
        bar.setMargins(safe.left + side, safe.top + dp(8), safe.right + side, 0);
        topBar.setLayoutParams(bar);

        FrameLayout.LayoutParams round = (FrameLayout.LayoutParams) buttons.getLayoutParams();
        round.rightMargin = safe.right + dp(16);
        buttons.setLayoutParams(round);

        FrameLayout.LayoutParams under = (FrameLayout.LayoutParams) sheet.getLayoutParams();
        under.setMargins(safe.left, safe.top + dp(72), safe.right, safe.bottom + dp(56));
        sheet.setLayoutParams(under);

        FrameLayout.LayoutParams foot = (FrameLayout.LayoutParams) tabBar.getLayoutParams();
        foot.height = safe.bottom + dp(56);
        tabBar.setLayoutParams(foot);
        tabBar.setPadding(safe.left, 0, safe.right, safe.bottom);

        if (card != null) {
            FrameLayout.LayoutParams over = (FrameLayout.LayoutParams) card.getLayoutParams();
            over.rightMargin = safe.right + dp(8);
            card.setLayoutParams(over);
        }
        if (drawerPanel != null) {
            drawerPanel.setPadding(dp(16), safe.top + dp(16), dp(16), safe.bottom);
        }
    }

    // The tabs and the sheet's rows.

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
        sheetRows.removeAllViews();
        if (index == 0) {
            sheetHeading.setText("Nearby stops");
            if (switches.on(Switches.FAVOURITE_OPENS_PAGE)) {
                sheetRow("Add favourite place", "Save a place you go to often");
            } else {
                sheetRow("Add favourite place", "Save a place you go to often", this::showPrompt);
            }
            for (int stop = 1; stop <= 8; stop++) {
                sheetRow("Stop " + stop + ", Fixture Street", "Next in " + (stop * 3) + " min");
            }
        } else {
            sheetHeading.setText("Lines");
            for (int line = 1; line <= 8; line++) {
                sheetRow("Line " + line, "To Fixture Terminal");
            }
        }
    }

    private void sheetRow(String title, String detail) {
        sheetRow(title, detail, () -> ExplorePageActivity.open(this, title, detail + ". Fixture screen."));
    }

    private void sheetRow(String title, String detail, Runnable open) {
        LinearLayout row = new LinearLayout(this);
        row.setId(R.id.sheet_row);
        row.setOrientation(LinearLayout.VERTICAL);
        row.setGravity(Gravity.CENTER_VERTICAL);
        row.setClickable(true);
        row.setFocusable(true);
        row.setOnClickListener(view -> open.run());
        TextView first = new TextView(this);
        first.setText(title);
        first.setTextSize(16);
        first.setTextColor(Color.BLACK);
        row.addView(first);
        TextView second = new TextView(this);
        second.setText(detail);
        row.addView(second);
        sheetRows.addView(row, new LinearLayout.LayoutParams(-1, dp(56)));
    }

    // The map.

    @Override
    public void onMarker(int index) {
        ExplorePageActivity.open(this, "Place " + (index + 1), "A place on the map. Fixture screen.");
    }

    @Override
    public void onMapTap() {
        closeCard();
    }

    // The layers card.

    private void openCard() {
        if (card != null) {
            return;
        }
        card = new LinearLayout(this);
        card.setId(R.id.layers_card);
        card.setOrientation(LinearLayout.VERTICAL);
        card.setBackground(rounded(Color.WHITE, 12));
        card.setElevation(dp(10));
        card.setPadding(dp(16), dp(12), dp(16), dp(12));
        // The card takes its own touches, so they never reach the map, but it
        // is not clickable, so it adds no node of its own to act on.
        card.setOnTouchListener((view, event) -> true);
        TextView title = new TextView(this);
        title.setText("Layers");
        title.setTextSize(18);
        card.addView(title);
        for (int layer = 1; layer <= 4; layer++) {
            Switch toggle = new Switch(this);
            toggle.setId(R.id.layer_switch);
            toggle.setText("Fixture layer " + layer);
            toggle.setChecked(layer == 1);
            card.addView(toggle, new LinearLayout.LayoutParams(-1, dp(48)));
        }
        FrameLayout.LayoutParams over = new FrameLayout.LayoutParams(dp(240), -2, Gravity.END | Gravity.CENTER_VERTICAL);
        over.rightMargin = safe.right + dp(8);
        root.addView(card, over);
        updateBack();
    }

    private void closeCard() {
        if (card == null) {
            return;
        }
        root.removeView(card);
        card = null;
        updateBack();
    }

    // The drawer.

    private void openDrawer() {
        if (drawer != null) {
            return;
        }
        drawer = new FrameLayout(this);
        drawer.setId(R.id.drawer);
        // Above the tab bar and the card, which have elevation of their own.
        drawer.setElevation(dp(24));
        View scrim = new View(this);
        scrim.setId(R.id.drawer_scrim);
        scrim.setBackgroundColor(0x99000000);
        scrim.setOnClickListener(view -> closeDrawer());
        scrim.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        drawer.addView(scrim, new FrameLayout.LayoutParams(-1, -1));

        drawerPanel = new LinearLayout(this);
        drawerPanel.setId(R.id.drawer_panel);
        drawerPanel.setOrientation(LinearLayout.VERTICAL);
        drawerPanel.setBackgroundColor(Color.WHITE);
        drawerPanel.setElevation(dp(16));
        drawerPanel.setOnTouchListener((view, event) -> true);
        drawerPanel.setPadding(dp(16), safe.top + dp(16), dp(16), safe.bottom);
        TextView title = new TextView(this);
        title.setText("Fixture menu");
        title.setTextSize(20);
        title.setAccessibilityHeading(true);
        drawerPanel.addView(title, new LinearLayout.LayoutParams(-1, dp(48)));
        for (String words : DRAWER_ROWS) {
            drawerPanel.addView(drawerRow(words), new LinearLayout.LayoutParams(-1, dp(56)));
        }
        drawer.addView(drawerPanel, new FrameLayout.LayoutParams(dp(300), -1, Gravity.START));
        root.addView(drawer, new FrameLayout.LayoutParams(-1, -1));
        updateBack();
    }

    /** A row with an icon and words, clickable, with no label of its own unless drawer_rows_labelled is set. */
    private LinearLayout drawerRow(String words) {
        LinearLayout row = new LinearLayout(this);
        row.setId(R.id.drawer_row);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setGravity(Gravity.CENTER_VERTICAL);
        row.setClickable(true);
        row.setFocusable(true);
        if (switches.on(Switches.DRAWER_ROWS_LABELLED)) {
            row.setContentDescription(words);
        }
        ImageView icon = new ImageView(this);
        icon.setImageResource(android.R.drawable.ic_menu_info_details);
        icon.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        row.addView(icon, new LinearLayout.LayoutParams(dp(24), dp(24)));
        TextView text = new TextView(this);
        text.setText(words);
        text.setTextSize(16);
        text.setTextColor(Color.BLACK);
        text.setPadding(dp(16), 0, 0, 0);
        row.addView(text);
        // The drawer closes after the click with a closing animation, as a
        // real drawer does: the row is still attached while the panel slides
        // away, so Android can still read the clicked row when its click
        // event is sent, after onClick returns. The page opens once the
        // drawer has gone.
        row.setOnClickListener(view -> closeDrawer(() -> {
            if (words.equals("Account")) {
                showPrompt();
            } else {
                String note = words.equals("About")
                    ? "Explore fixture. Switches: " + switches.describe()
                    : words + ". Fixture screen.";
                ExplorePageActivity.open(this, words, note);
            }
        }));
        return row;
    }

    private void closeDrawer() {
        closeDrawer(null);
    }

    /**
     * Slides the panel out and fades the backdrop over CLOSE_MS, then removes
     * the drawer and runs after, if given. A second close while it is
     * closing does nothing, so a second row tap opens nothing more.
     */
    private void closeDrawer(Runnable after) {
        if (drawer == null || drawerClosing) {
            return;
        }
        drawerClosing = true;
        FrameLayout closing = drawer;
        View panel = drawerPanel;
        closing.getChildAt(0).animate().alpha(0f).setDuration(CLOSE_MS).start();
        panel.animate().translationX(-panel.getWidth()).setDuration(CLOSE_MS).withEndAction(() -> {
            root.removeView(closing);
            if (drawer == closing) {
                drawer = null;
                drawerPanel = null;
            }
            drawerClosing = false;
            updateBack();
            if (after != null) {
                after.run();
            }
        }).start();
    }

    // The account prompt, in its own window.

    private void showPrompt() {
        Dialog prompt = new Dialog(this, android.R.style.Theme_Material_Light_NoActionBar);
        prompt.setCancelable(switches.on(Switches.PROMPT_BACK_CLOSES));
        LinearLayout screen = new LinearLayout(this);
        screen.setOrientation(LinearLayout.VERTICAL);
        screen.setBackgroundColor(Color.WHITE);
        screen.setOnApplyWindowInsetsListener((view, insets) -> {
            Insets bars = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
            view.setPadding(bars.left + dp(16), bars.top + dp(8), bars.right + dp(16), bars.bottom + dp(16));
            return WindowInsets.CONSUMED;
        });

        ImageButton close = new ImageButton(this);
        close.setId(R.id.prompt_close);
        close.setImageResource(android.R.drawable.ic_menu_close_clear_cancel);
        close.setBackgroundColor(Color.TRANSPARENT);
        close.setContentDescription("Close");
        close.setOnClickListener(view -> prompt.dismiss());
        screen.addView(close, new LinearLayout.LayoutParams(dp(48), dp(48)));

        TextView heading = new TextView(this);
        heading.setId(R.id.prompt_heading);
        heading.setText("Create your account");
        heading.setTextSize(24);
        heading.setAccessibilityHeading(true);
        LinearLayout.LayoutParams headingPlace = new LinearLayout.LayoutParams(-1, -2);
        headingPlace.topMargin = dp(24);
        screen.addView(heading, headingPlace);

        TextView words = new TextView(this);
        words.setText("An account keeps your saved places on each of your devices. Synthetic fixture text.");
        LinearLayout.LayoutParams wordsPlace = new LinearLayout.LayoutParams(-1, -2);
        wordsPlace.topMargin = dp(12);
        screen.addView(words, wordsPlace);

        boolean single = switches.on(Switches.PROMPT_SINGLE_CONTROLS);
        CheckBox terms = new CheckBox(this);
        terms.setId(R.id.prompt_terms);
        terms.setText("I accept the terms");
        LinearLayout.LayoutParams termsPlace = new LinearLayout.LayoutParams(-1, dp(56));
        termsPlace.topMargin = dp(24);
        if (single) {
            screen.addView(terms, termsPlace);
        } else {
            // A clickable holder with the checkbox inside at the same bounds.
            // The checkbox is not clickable itself; the holder's click turns it.
            FrameLayout holder = new FrameLayout(this);
            holder.setId(R.id.prompt_terms_holder);
            holder.setClickable(true);
            holder.setFocusable(true);
            terms.setClickable(false);
            terms.setFocusable(false);
            holder.setOnClickListener(view -> terms.toggle());
            holder.addView(terms, new FrameLayout.LayoutParams(-1, -1));
            screen.addView(holder, termsPlace);
        }

        View.OnClickListener next = view -> Toast.makeText(this,
            terms.isChecked() ? "Account step done" : "Accept the terms first", Toast.LENGTH_SHORT).show();
        LinearLayout.LayoutParams nextPlace = new LinearLayout.LayoutParams(-1, dp(56));
        nextPlace.topMargin = dp(16);
        if (single) {
            android.widget.Button button = new android.widget.Button(this);
            button.setId(R.id.prompt_continue);
            button.setText("Continue");
            button.setAllCaps(false);
            button.setOnClickListener(next);
            screen.addView(button, nextPlace);
        } else {
            // A clickable holder with the words inside at the same bounds.
            FrameLayout holder = new FrameLayout(this);
            holder.setId(R.id.prompt_continue_holder);
            holder.setClickable(true);
            holder.setFocusable(true);
            holder.setBackground(rounded(0xFF0B57D0, 28));
            holder.setOnClickListener(next);
            TextView label = new TextView(this);
            label.setId(R.id.prompt_continue);
            label.setText("Continue");
            label.setTextSize(16);
            label.setTextColor(Color.WHITE);
            label.setGravity(Gravity.CENTER);
            holder.addView(label, new FrameLayout.LayoutParams(-1, -1));
            screen.addView(holder, nextPlace);
        }

        prompt.setContentView(screen);
        Window window = prompt.getWindow();
        if (window != null) {
            window.setLayout(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT);
        }
        prompt.show();
    }

    // Back.

    /**
     * Back closes the drawer if it is open. With the layers card open, it
     * moves the tab from Nearby to Lines and leaves the card open, one way
     * only unless back_tab_toggles is set, or closes the card if
     * back_closes_card is set. Otherwise it leaves the app.
     */
    private boolean handleBack() {
        if (drawer != null) {
            closeDrawer();
            return true;
        }
        if (card != null) {
            if (switches.on(Switches.BACK_CLOSES_CARD)) {
                closeCard();
            } else if (switches.on(Switches.BACK_TAB_TOGGLES)) {
                select(selected == 0 ? 1 : 0);
            } else {
                select(TABS.length - 1);
            }
            return true;
        }
        return false;
    }

    private void updateBack() {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU) {
            return;
        }
        boolean wanted = drawer != null || card != null;
        if (wanted && backCallback == null) {
            backCallback = this::handleBack;
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT, backCallback);
        } else if (!wanted && backCallback != null) {
            getOnBackInvokedDispatcher().unregisterOnBackInvokedCallback(backCallback);
            backCallback = null;
        }
    }

    /** Back before Android 13, where the callback above is not available. */
    @Override
    @SuppressWarnings("deprecation")
    public void onBackPressed() {
        if (!handleBack()) {
            super.onBackPressed();
        }
    }

    // Helpers.

    private GradientDrawable rounded(int colour, int radius) {
        GradientDrawable shape = new GradientDrawable();
        shape.setColor(colour);
        shape.setCornerRadius(dp(radius));
        return shape;
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
}
