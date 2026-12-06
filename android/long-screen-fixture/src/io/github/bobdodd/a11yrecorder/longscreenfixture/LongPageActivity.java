package io.github.bobdodd.a11yrecorder.longscreenfixture;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.RectF;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewTreeObserver;
import android.view.accessibility.AccessibilityManager;
import android.view.accessibility.AccessibilityNodeInfo;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.FrameLayout;
import android.widget.HorizontalScrollView;
import android.widget.ImageButton;
import android.widget.LinearLayout;
import android.widget.RadioButton;
import android.widget.RadioGroup;
import android.widget.ScrollView;
import android.widget.SeekBar;
import android.widget.Switch;
import android.widget.TextView;

/**
 * A page several screens long for the recorder's scrolling stage. The page
 * scrolls under a fixed top bar and a fixed bottom bar, so an item can be
 * inside the page's scrolling area and still be covered. It holds about 30
 * controls of mixed kinds, a row of cards that scrolls sideways, and a slide
 * show that moves by itself and starts low on the first screen, so the
 * first screen shows only part of it and none of its controls.
 *
 * Deliberate faults, all synthetic:
 * 1. A tips control that only a touch reaches: it is clickable but hidden
 *    from accessibility services, so neither a swipe nor Tab finds it.
 * 2. A terms box that scrolls by touch but offers no scroll actions, so the
 *    button at its end is out of reach without a finger.
 * 3. A list of recent orders built from plain rows, with no list or
 *    collection information.
 */
public final class LongPageActivity extends Activity {
    private static final String[] HIGHLIGHTS = {"Winter coats", "New in store", "Gift ideas", "Last chance"};
    private static final int[] HIGHLIGHT_COLOURS = {0xff2e5e8c, 0xff6b3fa0, 0xff2f7d4f, 0xff9c4221};
    /** The slide holding a real button. */
    private static final int BUTTON_SLIDE = 1;
    private static final long SLIDE_BASE_MS = 4000;
    private static final long FADE_MS = 400;

    private final Handler main = new Handler(Looper.getMainLooper());
    private final Runnable slideTick = this::slideTick;
    private Bars bars;
    private ScrollView page;
    private LinearLayout column;
    private View spacer;
    private LinearLayout show;
    private FrameLayout slideCard;
    private TextView slideWords;
    private Button slideButton;
    private Button pause;
    private int slide;
    private boolean paused, resumed;
    private long slideMs = SLIDE_BASE_MS;
    private int barTop, barBottom;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        bars = new Bars(this, "Long page");
        bars.topButton("Help", view -> bars.toast("Help shown"));
        bars.bottomButton("List", view -> startActivity(new Intent(this, ProductListActivity.class)));
        bars.bottomButton("Feed", view -> startActivity(new Intent(this, FeedActivity.class)));
        bars.bottomButton("Loop", view -> startActivity(new Intent(this, LoopActivity.class)));

        page = new ScrollView(this);
        page.setClipToPadding(false);
        column = new LinearLayout(this);
        column.setOrientation(LinearLayout.VERTICAL);
        page.addView(column, new FrameLayout.LayoutParams(-1, -2));

        heading("Account");
        button("Edit profile", "Profile shown");
        CheckBox updates = new CheckBox(this);
        updates.setText("Email updates");
        add(updates, -2);
        Switch dark = new Switch(this);
        dark.setText("Dark theme");
        add(dark, -2);

        // Sized once the bars are measured, so the slide show starts low on
        // the first screen of any phone.
        spacer = text("Welcome back. The highlights below change every few seconds.");

        addShow();

        heading("Browse cards");
        HorizontalScrollView sideways = new HorizontalScrollView(this);
        LinearLayout cards = new LinearLayout(this);
        cards.setOrientation(LinearLayout.HORIZONTAL);
        for (int card = 1; card <= 8; card++) {
            LinearLayout one = new LinearLayout(this);
            one.setOrientation(LinearLayout.VERTICAL);
            one.setBackgroundColor(Color.rgb(0xE8, 0xEE, 0xF5));
            one.setPadding(dp(12), dp(12), dp(12), dp(12));
            TextView words = new TextView(this);
            words.setText("Card " + card + " of 8");
            words.setTextSize(16);
            one.addView(words);
            Button open = new Button(this);
            open.setText("Open card " + card);
            open.setAllCaps(false);
            String shown = "Card " + card + " opened";
            open.setOnClickListener(view -> bars.toast(shown));
            one.addView(open, new LinearLayout.LayoutParams(-2, dp(48)));
            LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(dp(160), -2);
            place.setMarginEnd(dp(12));
            cards.addView(one, place);
        }
        sideways.addView(cards);
        add(sideways, -2);

        heading("Recent orders");
        // Plain rows in a plain column: no list or collection information.
        for (int order = 1001; order <= 1005; order++) {
            TextView row = new TextView(this);
            row.setText("Order " + order + ": " + (order % 2 == 0 ? "Delivered" : "On its way"));
            row.setTextSize(16);
            row.setGravity(Gravity.CENTER_VERTICAL);
            row.setPadding(dp(8), 0, dp(8), 0);
            row.setBackgroundColor(order % 2 == 0 ? Color.rgb(0xF4, 0xF4, 0xF4) : Color.WHITE);
            String shown = "Order " + order + " shown";
            row.setOnClickListener(view -> bars.toast(shown));
            add(row, dp(52));
        }

        heading("Delivery");
        RadioGroup delivery = new RadioGroup(this);
        String[] choices = {"Standard delivery", "Express delivery", "Collect in store"};
        for (int choice = 0; choice < choices.length; choice++) {
            RadioButton radio = new RadioButton(this);
            radio.setText(choices[choice]);
            radio.setId(View.generateViewId());
            delivery.addView(radio, new RadioGroup.LayoutParams(-1, dp(48)));
            if (choice == 0) {
                delivery.check(radio.getId());
            }
        }
        add(delivery, -2);

        text("Text size");
        SeekBar size = new SeekBar(this);
        size.setMax(4);
        size.setProgress(2);
        size.setContentDescription("Text size");
        add(size, dp(48));

        ImageButton refresh = new ImageButton(this);
        refresh.setImageResource(android.R.drawable.ic_popup_sync);
        refresh.setContentDescription("Refresh orders");
        refresh.setOnClickListener(view -> bars.toast("Orders refreshed"));
        LinearLayout.LayoutParams refreshPlace = new LinearLayout.LayoutParams(dp(56), dp(56));
        refreshPlace.topMargin = dp(12);
        refreshPlace.setMarginStart(dp(16));
        column.addView(refresh, refreshPlace);

        heading("Terms");
        TermsBox terms = new TermsBox(this);
        terms.setBackgroundColor(Color.rgb(0xF4, 0xF4, 0xF4));
        terms.setNestedScrollingEnabled(true);
        LinearLayout termsColumn = new LinearLayout(this);
        termsColumn.setOrientation(LinearLayout.VERTICAL);
        termsColumn.setPadding(dp(8), dp(8), dp(8), dp(8));
        for (int clause = 1; clause <= 8; clause++) {
            TextView words = new TextView(this);
            words.setText("Clause " + clause + ". These are sample terms for a fixture app. They say nothing and bind no one.");
            words.setPadding(0, 0, 0, dp(8));
            termsColumn.addView(words);
        }
        Button full = new Button(this);
        full.setText("Read full terms");
        full.setAllCaps(false);
        full.setOnClickListener(view -> bars.toast("Full terms shown"));
        termsColumn.addView(full, new LinearLayout.LayoutParams(-2, dp(48)));
        terms.addView(termsColumn);
        add(terms, dp(140));
        CheckBox agree = new CheckBox(this);
        agree.setText("I have read the terms");
        add(agree, -2);

        heading("More");
        TipsControl tips = new TipsControl(this, "Tap for tips", () -> bars.toast("Tips shown"));
        add(tips, dp(56));
        button("Contact support", "Support details shown");
        Button back = button("Back to top", null);
        back.setOnClickListener(view -> page.smoothScrollTo(0, 0));
        text("End of page");

        bars.attach(page, (top, bottom) -> {
            barTop = top;
            barBottom = bottom;
            page.setPadding(0, top, 0, bottom + dp(16));
            page.post(this::placeShow);
        });

        AccessibilityManager accessibility = getSystemService(AccessibilityManager.class);
        slideMs = accessibility == null ? SLIDE_BASE_MS :
                accessibility.getRecommendedTimeoutMillis((int) SLIDE_BASE_MS, AccessibilityManager.FLAG_CONTENT_TEXT);
    }

    private void addShow() {
        heading("Highlights");
        show = new LinearLayout(this);
        show.setOrientation(LinearLayout.VERTICAL);
        slideCard = new FrameLayout(this);
        slideWords = new TextView(this);
        slideWords.setTextSize(20);
        slideWords.setTextColor(Color.WHITE);
        slideWords.setGravity(Gravity.CENTER_HORIZONTAL);
        FrameLayout.LayoutParams wordsPlace = new FrameLayout.LayoutParams(-1, -2, Gravity.TOP);
        wordsPlace.topMargin = dp(16);
        slideCard.addView(slideWords, wordsPlace);
        slideButton = new Button(this);
        slideButton.setText("See new items");
        slideButton.setAllCaps(false);
        slideButton.setOnClickListener(view -> bars.toast("New items shown"));
        FrameLayout.LayoutParams buttonPlace = new FrameLayout.LayoutParams(-2, -2, Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL);
        buttonPlace.bottomMargin = dp(12);
        slideCard.addView(slideButton, buttonPlace);
        show.addView(slideCard, new LinearLayout.LayoutParams(-1, dp(200)));
        showSlide();

        LinearLayout controls = new LinearLayout(this);
        controls.setOrientation(LinearLayout.HORIZONTAL);
        Button previous = rowButton(controls, "Previous highlight");
        pause = rowButton(controls, "Pause highlights");
        Button next = rowButton(controls, "Next highlight");
        previous.setOnClickListener(view -> stepSlide(-1));
        next.setOnClickListener(view -> stepSlide(1));
        pause.setOnClickListener(view -> {
            paused = !paused;
            pause.setText(paused ? "Play highlights" : "Pause highlights");
            main.removeCallbacks(slideTick);
            if (!paused && resumed) {
                main.postDelayed(slideTick, slideMs);
            }
        });
        LinearLayout.LayoutParams controlsPlace = new LinearLayout.LayoutParams(-1, -2);
        controlsPlace.topMargin = dp(4);
        show.addView(controls, controlsPlace);
        add(show, -2);
    }

    /**
     * Sizes the slide card and the space above the show from the part of the
     * page between the bars, so on any phone the show's top sits at about 70%
     * of that part: the first screen shows the top of the slides and none of
     * the controls, yet the whole show fits once it is scrolled into view.
     */
    private void placeShow() {
        int visible = page.getHeight() - barTop - barBottom;
        if (visible <= 0) {
            return;
        }
        int card = Math.max(dp(160), visible * 45 / 100);
        LinearLayout.LayoutParams cardPlace = (LinearLayout.LayoutParams) slideCard.getLayoutParams();
        if (cardPlace.height != card) {
            cardPlace.height = card;
            slideCard.setLayoutParams(cardPlace);
        }
        show.getViewTreeObserver().addOnGlobalLayoutListener(new ViewTreeObserver.OnGlobalLayoutListener() {
            @Override
            public void onGlobalLayout() {
                show.getViewTreeObserver().removeOnGlobalLayoutListener(this);
                int wanted = visible * 70 / 100;
                int gap = wanted - show.getTop();
                if (gap != 0) {
                    int height = Math.max(dp(24), spacer.getHeight() + gap);
                    if (height != spacer.getHeight()) {
                        spacer.setMinimumHeight(height);
                        spacer.requestLayout();
                    }
                }
            }
        });
        column.requestLayout();
    }

    @Override
    protected void onResume() {
        super.onResume();
        resumed = true;
        if (!paused) {
            main.postDelayed(slideTick, slideMs);
        }
    }

    @Override
    protected void onPause() {
        super.onPause();
        resumed = false;
        main.removeCallbacks(slideTick);
    }

    private void slideTick() {
        slideCard.animate().alpha(0f).setDuration(FADE_MS).withEndAction(() -> {
            slide = (slide + 1) % HIGHLIGHTS.length;
            showSlide();
            slideCard.animate().alpha(1f).setDuration(FADE_MS).start();
        }).start();
        main.postDelayed(slideTick, slideMs);
    }

    private void stepSlide(int by) {
        slideCard.animate().cancel();
        slideCard.setAlpha(1f);
        slide = (slide + by + HIGHLIGHTS.length) % HIGHLIGHTS.length;
        showSlide();
        main.removeCallbacks(slideTick);
        if (!paused && resumed) {
            main.postDelayed(slideTick, slideMs);
        }
    }

    private void showSlide() {
        slideCard.setBackgroundColor(HIGHLIGHT_COLOURS[slide]);
        slideWords.setText("Highlight " + (slide + 1) + " of " + HIGHLIGHTS.length + ": " + HIGHLIGHTS[slide]);
        slideButton.setVisibility(slide == BUTTON_SLIDE ? View.VISIBLE : View.GONE);
    }

    private void heading(String words) {
        TextView heading = new TextView(this);
        heading.setText(words);
        heading.setTextSize(20);
        heading.setAccessibilityHeading(true);
        LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(-1, -2);
        place.setMargins(dp(16), dp(24), dp(16), 0);
        column.addView(heading, place);
    }

    private TextView text(String words) {
        TextView text = new TextView(this);
        text.setText(words);
        text.setTextSize(16);
        add(text, -2);
        return text;
    }

    private Button button(String label, String shown) {
        Button button = new Button(this);
        button.setText(label);
        button.setAllCaps(false);
        if (shown != null) {
            button.setOnClickListener(view -> bars.toast(shown));
        }
        add(button, dp(56));
        return button;
    }

    private Button rowButton(LinearLayout row, String label) {
        Button button = new Button(this);
        button.setText(label);
        button.setAllCaps(false);
        button.setTextSize(13);
        row.addView(button, new LinearLayout.LayoutParams(0, dp(56), 1));
        return button;
    }

    private void add(View view, int height) {
        LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(-1, height);
        place.setMargins(dp(16), dp(12), dp(16), 0);
        column.addView(view, place);
    }

    private int dp(int value) {
        return Bars.dp(this, value);
    }

    /**
     * A box that scrolls by touch but tells accessibility services nothing
     * about it: no scroll actions, not marked scrollable, and scroll requests
     * refused.
     */
    static final class TermsBox extends ScrollView {
        TermsBox(Context context) {
            super(context);
        }

        @Override
        public void onInitializeAccessibilityNodeInfo(AccessibilityNodeInfo info) {
            super.onInitializeAccessibilityNodeInfo(info);
            info.setScrollable(false);
            info.removeAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_FORWARD);
            info.removeAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_BACKWARD);
            info.removeAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_DOWN);
            info.removeAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_UP);
        }

        @Override
        public boolean performAccessibilityAction(int action, Bundle arguments) {
            if (action == AccessibilityNodeInfo.ACTION_SCROLL_FORWARD
                    || action == AccessibilityNodeInfo.ACTION_SCROLL_BACKWARD
                    || action == AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_DOWN.getId()
                    || action == AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_UP.getId()) {
                return false;
            }
            return super.performAccessibilityAction(action, arguments);
        }

        @Override
        public boolean requestChildRectangleOnScreen(View child, android.graphics.Rect rectangle, boolean immediate) {
            // Focus moving inside does not scroll the box either.
            return false;
        }
    }

    /**
     * A drawn control that answers a tap but is hidden from accessibility
     * services and from keyboard focus.
     */
    static final class TipsControl extends View {
        private final String label;
        private final Runnable action;
        private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Paint words = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final RectF shape = new RectF();

        TipsControl(Context context, String label, Runnable action) {
            super(context);
            this.label = label;
            this.action = action;
            setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO);
            setFocusable(false);
            fill.setColor(0xff1f3a5f);
            words.setColor(Color.WHITE);
            words.setTextAlign(Paint.Align.CENTER);
            words.setTextSize(16 * context.getResources().getDisplayMetrics().scaledDensity);
        }

        @Override
        protected void onDraw(Canvas canvas) {
            float corner = getHeight() / 4f;
            shape.set(0, 0, getWidth(), getHeight());
            canvas.drawRoundRect(shape, corner, corner, fill);
            float baseline = getHeight() / 2f - (words.descent() + words.ascent()) / 2f;
            canvas.drawText(label, getWidth() / 2f, baseline, words);
        }

        @Override
        public boolean onTouchEvent(MotionEvent event) {
            if (event.getActionMasked() == MotionEvent.ACTION_UP) {
                action.run();
            }
            return true;
        }
    }
}
