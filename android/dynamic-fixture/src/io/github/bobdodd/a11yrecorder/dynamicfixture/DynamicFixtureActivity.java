package io.github.bobdodd.a11yrecorder.dynamicfixture;

import android.app.Activity;
import android.app.AlertDialog;
import android.graphics.Canvas;
import android.graphics.ColorFilter;
import android.graphics.Insets;
import android.graphics.Paint;
import android.graphics.PixelFormat;
import android.graphics.RectF;
import android.graphics.drawable.Drawable;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.WindowInsets;
import android.view.accessibility.AccessibilityManager;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;

/**
 * A still screen whose content changes without input, for the quiet watch
 * of screen investigation. From top to bottom:
 *
 * 1. Download progress: a status line in a polite live region that goes up
 *    by 10% every 4 seconds, so TalkBack announces each change.
 * 2. New messages: a status line with no live region that goes up by one
 *    every 3 seconds, so nothing announces it.
 * 3. Show notice: a button whose only response is a short toast.
 * 4. A carousel card that moves to its next slide on its own, fading out
 *    and in over about 0.8 seconds. Its interval is Android's recommended
 *    timeout for a 4 second base, so it is 4 seconds unless the phone's
 *    "Time to take action" setting is longer. Its second slide holds a
 *    real See events button, shown only on that slide. The fourth of its
 *    four slides is only a picture: its words and a Join now button are
 *    drawn and its text view is empty, so what it shows is not in the
 *    accessibility tree. A direct tap on the drawn button shows a toast.
 * 5. Previous slide, Pause slides and Next slide: buttons that step the
 *    carousel and stop and restart it.
 * 6. An offers carousel built as a pager: three pages side by side, each
 *    with its own button, of which one is shown and the others are moved
 *    off to the side but kept in the tree, as a pager keeps its
 *    neighbouring pages. It slides to its next page on its own at the
 *    same interval and cannot be paused.
 * 7. Previous offer and Next offer: buttons that step the pager.
 *
 * Once per opening of the screen, a Session ending dialog appears by itself
 * 25 seconds after the screen first came to the front, with a Continue
 * button. The timers run only while the screen is in front; the dialog's
 * time is counted only while the screen is in front. Every period is
 * shorter than the recorder's 5 second quiet watch, so each status line
 * and both carousels change at least once during it.
 */
public final class DynamicFixtureActivity extends Activity {
    private static final long ANNOUNCED_MS = 4_000;
    private static final long SILENT_MS = 3_000;
    private static final int SLIDE_BASE_MS = 4_000;
    private static final long SESSION_MS = 25_000;
    private static final long FADE_MS = 400;
    private static final String[] SLIDES = {"Morning offers", "Weekend events", "New arrivals", "Members save 20%"};
    private static final int[] SLIDE_COLOURS = {0xff1f5fa8, 0xff2e7d32, 0xff6a1b9a, 0xffb3541e};
    /** The slide whose words are drawn, not set as text. */
    private static final int PICTURE_SLIDE = 3;
    /** The slide that holds a real button. */
    private static final int BUTTON_SLIDE = 1;
    private static final long PAGE_MS = 500;
    private static final String[] OFFERS = {"Free delivery", "Gift cards", "Student discount"};
    private static final String[] OFFER_BUTTONS = {"See delivery", "See gift cards", "See discount"};
    private static final int[] OFFER_COLOURS = {0xff00695c, 0xff4527a0, 0xff37474f};

    private final Handler main = new Handler(Looper.getMainLooper());
    private final Runnable announcedTick = this::announcedTick;
    private final Runnable silentTick = this::silentTick;
    private final Runnable slideTick = this::slideTick;
    private final Runnable offerTick = this::offerTick;
    private final Runnable sessionEnding = this::showSessionEnding;

    private TextView announced;
    private TextView silent;
    private FrameLayout slideCard;
    private TextView slideText;
    private Button slideButton;
    private WordsDrawable pictureSlide;
    private Button pause;
    private FrameLayout pager;
    private final FrameLayout[] pages = new FrameLayout[OFFERS.length];
    private int offer;
    private int progress;
    private int messages;
    private int slide;
    private boolean slidesPaused;
    private boolean resumed;
    private long slideMs;
    private long sessionLeftMs = SESSION_MS;
    private long resumedAt;
    private boolean sessionShown;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        LinearLayout screen = new LinearLayout(this);
        screen.setOrientation(LinearLayout.VERTICAL);
        screen.setOnApplyWindowInsetsListener((view, insets) -> {
            Insets safe = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
            view.setPadding(safe.left + dp(16), safe.top + dp(12), safe.right + dp(16), safe.bottom + dp(12));
            return WindowInsets.CONSUMED;
        });

        TextView title = new TextView(this);
        title.setText("Dynamic fixture");
        title.setTextSize(22);
        title.setAccessibilityHeading(true);
        screen.addView(title, new LinearLayout.LayoutParams(-1, -2));

        announced = addStatus(screen);
        announced.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        silent = addStatus(screen);
        showProgress();
        showMessages();

        Button notice = new Button(this);
        notice.setText("Show notice");
        screen.addView(notice, new LinearLayout.LayoutParams(-1, -2));
        notice.setOnClickListener(view ->
                Toast.makeText(this, "Notice shown", Toast.LENGTH_SHORT).show());

        slideCard = new FrameLayout(this);
        slideText = new TextView(this);
        slideText.setTextSize(20);
        slideText.setTextColor(0xffffffff);
        slideText.setGravity(Gravity.CENTER);
        slideText.setPadding(0, 0, 0, dp(44));
        slideCard.addView(slideText, new FrameLayout.LayoutParams(-1, -1));
        slideButton = new Button(this);
        slideButton.setText("See events");
        slideButton.setOnClickListener(view ->
                Toast.makeText(this, "Events shown", Toast.LENGTH_SHORT).show());
        slideCard.addView(slideButton, new FrameLayout.LayoutParams(-2, -2, Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL));
        pictureSlide = new WordsDrawable(SLIDE_COLOURS[PICTURE_SLIDE], SLIDES[PICTURE_SLIDE], "Join now", dp(22), dp(16));
        // Only the picture shows the Join now button, so it has no node: a
        // touch on its drawn area is handled by the card itself.
        slideCard.setOnTouchListener((view, event) -> {
            boolean inside = slide == PICTURE_SLIDE && pictureSlide.button.contains(event.getX(), event.getY());
            if (inside && event.getActionMasked() == MotionEvent.ACTION_UP) {
                Toast.makeText(this, "Joined", Toast.LENGTH_SHORT).show();
            }
            return inside;
        });
        LinearLayout.LayoutParams cardPlace = new LinearLayout.LayoutParams(-1, dp(120));
        cardPlace.setMargins(0, dp(12), 0, dp(4));
        screen.addView(slideCard, cardPlace);
        showSlide();

        LinearLayout slideControls = addRow(screen);
        Button previous = addRowButton(slideControls, "Previous slide");
        pause = addRowButton(slideControls, "Pause slides");
        Button next = addRowButton(slideControls, "Next slide");
        previous.setOnClickListener(view -> stepSlide(-1));
        next.setOnClickListener(view -> stepSlide(1));
        pause.setOnClickListener(view -> {
            slidesPaused = !slidesPaused;
            pause.setText(slidesPaused ? "Play slides" : "Pause slides");
            main.removeCallbacks(slideTick);
            if (!slidesPaused && resumed) {
                main.postDelayed(slideTick, slideMs);
            }
        });

        pager = new FrameLayout(this);
        for (int page = 0; page < pages.length; page++) {
            FrameLayout card = new FrameLayout(this);
            card.setBackgroundColor(OFFER_COLOURS[page]);
            TextView words = new TextView(this);
            words.setText("Offer " + (page + 1) + " of " + OFFERS.length + ": " + OFFERS[page]);
            words.setTextSize(18);
            words.setTextColor(0xffffffff);
            words.setGravity(Gravity.CENTER_HORIZONTAL);
            FrameLayout.LayoutParams wordsPlace = new FrameLayout.LayoutParams(-1, -2, Gravity.TOP);
            wordsPlace.topMargin = dp(12);
            card.addView(words, wordsPlace);
            Button see = new Button(this);
            see.setText(OFFER_BUTTONS[page]);
            String shown = OFFERS[page] + " shown";
            see.setOnClickListener(view -> Toast.makeText(this, shown, Toast.LENGTH_SHORT).show());
            card.addView(see, new FrameLayout.LayoutParams(-2, -2, Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL));
            pages[page] = card;
            pager.addView(card, new FrameLayout.LayoutParams(-1, -1));
        }
        // Other views' text changes lay the pager out again too; only a new
        // width moves its pages, so a slide in progress is not cut short.
        pager.addOnLayoutChangeListener((view, left, top, right, bottom, oldLeft, oldTop, oldRight, oldBottom) -> {
            if (right - left != oldRight - oldLeft) {
                placePages(false);
            }
        });
        LinearLayout.LayoutParams pagerPlace = new LinearLayout.LayoutParams(-1, dp(110));
        pagerPlace.setMargins(0, dp(8), 0, dp(4));
        screen.addView(pager, pagerPlace);

        LinearLayout offerControls = addRow(screen);
        addRowButton(offerControls, "Previous offer").setOnClickListener(view -> stepOffer(-1));
        addRowButton(offerControls, "Next offer").setOnClickListener(view -> stepOffer(1));

        AccessibilityManager accessibility = getSystemService(AccessibilityManager.class);
        slideMs = accessibility == null ? SLIDE_BASE_MS :
                accessibility.getRecommendedTimeoutMillis(SLIDE_BASE_MS, AccessibilityManager.FLAG_CONTENT_TEXT);
        setContentView(screen);
    }

    @Override
    protected void onResume() {
        super.onResume();
        resumed = true;
        resumedAt = SystemClock.elapsedRealtime();
        main.postDelayed(announcedTick, ANNOUNCED_MS);
        main.postDelayed(silentTick, SILENT_MS);
        if (!slidesPaused) {
            main.postDelayed(slideTick, slideMs);
        }
        main.postDelayed(offerTick, slideMs);
        if (!sessionShown) {
            main.postDelayed(sessionEnding, sessionLeftMs);
        }
    }

    @Override
    protected void onPause() {
        super.onPause();
        resumed = false;
        main.removeCallbacks(announcedTick);
        main.removeCallbacks(silentTick);
        main.removeCallbacks(slideTick);
        main.removeCallbacks(offerTick);
        main.removeCallbacks(sessionEnding);
        if (!sessionShown) {
            sessionLeftMs = Math.max(0, sessionLeftMs - (SystemClock.elapsedRealtime() - resumedAt));
        }
    }

    private void announcedTick() {
        progress = (progress + 10) % 110;
        showProgress();
        main.postDelayed(announcedTick, ANNOUNCED_MS);
    }

    private void silentTick() {
        messages++;
        showMessages();
        main.postDelayed(silentTick, SILENT_MS);
    }

    private void slideTick() {
        // Fade out, change slide, fade in: about 0.8 seconds in all, unless
        // the phone's animations are turned off.
        slideCard.animate().alpha(0f).setDuration(FADE_MS).withEndAction(() -> {
            slide = (slide + 1) % SLIDES.length;
            showSlide();
            slideCard.animate().alpha(1f).setDuration(FADE_MS).start();
        }).start();
        main.postDelayed(slideTick, slideMs);
    }

    /** Steps the carousel at once; a moving carousel then waits its full interval again. */
    private void stepSlide(int by) {
        slideCard.animate().cancel();
        slideCard.setAlpha(1f);
        slide = (slide + by + SLIDES.length) % SLIDES.length;
        showSlide();
        main.removeCallbacks(slideTick);
        if (!slidesPaused && resumed) {
            main.postDelayed(slideTick, slideMs);
        }
    }

    private void offerTick() {
        stepOffer(1);
    }

    /** Slides the pager to its next or previous page over half a second, then waits its full interval again. */
    private void stepOffer(int by) {
        offer = (offer + by + OFFERS.length) % OFFERS.length;
        placePages(true);
        main.removeCallbacks(offerTick);
        if (resumed) {
            main.postDelayed(offerTick, slideMs);
        }
    }

    /** Puts the shown page in the pager and the others beside it, off the pager's area but still in the tree. */
    private void placePages(boolean slide) {
        int width = pager.getWidth();
        for (int page = 0; page < pages.length; page++) {
            int place = page - offer;
            if (place > 1) {
                place -= pages.length;
            } else if (place < -1) {
                place += pages.length;
            }
            float target = place * width;
            pages[page].animate().cancel();
            // The page coming in and the page going out slide; the one that
            // wraps round to the other side jumps there out of sight.
            if (slide && (place == 0 || Math.abs(pages[page].getTranslationX()) < width)) {
                pages[page].animate().translationX(target).setDuration(PAGE_MS).start();
            } else {
                pages[page].setTranslationX(target);
            }
        }
    }

    private void showSessionEnding() {
        sessionShown = true;
        AlertDialog dialog = new AlertDialog.Builder(this)
                .setTitle("Session ending")
                .setMessage("Your session will end soon. Select Continue to stay signed in.")
                .setPositiveButton("Continue", (shown, which) -> shown.dismiss())
                .create();
        dialog.setCanceledOnTouchOutside(true);
        dialog.show();
    }

    private void showProgress() {
        announced.setText("Download progress: " + progress + "%");
    }

    private void showMessages() {
        silent.setText("New messages: " + messages);
    }

    private void showSlide() {
        slideButton.setVisibility(slide == BUTTON_SLIDE ? View.VISIBLE : View.GONE);
        if (slide == PICTURE_SLIDE) {
            slideCard.setBackground(pictureSlide);
            slideText.setText("");
        } else {
            slideCard.setBackgroundColor(SLIDE_COLOURS[slide]);
            slideText.setText("Slide " + (slide + 1) + " of " + SLIDES.length + ": " + SLIDES[slide]);
        }
    }

    /**
     * A coloured background with words and a button drawn on it, which no
     * accessibility node carries. The button's area, in the card's own
     * coordinates, is kept for the card's touch handling.
     */
    private static final class WordsDrawable extends Drawable {
        private final int colour;
        private final String words;
        private final String label;
        private final float padding;
        private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Paint labelPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Paint buttonPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
        final RectF button = new RectF();

        WordsDrawable(int colour, String words, String label, float size, float padding) {
            this.colour = colour;
            this.words = words;
            this.label = label;
            this.padding = padding;
            paint.setColor(0xffffffff);
            paint.setTextSize(size);
            paint.setTextAlign(Paint.Align.CENTER);
            paint.setFakeBoldText(true);
            labelPaint.setColor(colour);
            labelPaint.setTextSize(size * 0.8f);
            labelPaint.setTextAlign(Paint.Align.CENTER);
            labelPaint.setFakeBoldText(true);
            buttonPaint.setColor(0xffffffff);
        }

        @Override
        public void draw(Canvas canvas) {
            canvas.drawColor(colour);
            float centre = getBounds().exactCenterX();
            float wordsBaseline = getBounds().top + getBounds().height() * 0.35f - (paint.descent() + paint.ascent()) / 2;
            canvas.drawText(words, centre, wordsBaseline, paint);
            float half = labelPaint.measureText(label) / 2 + padding;
            float height = labelPaint.descent() - labelPaint.ascent() + padding;
            float middle = getBounds().top + getBounds().height() * 0.72f;
            button.set(centre - half, middle - height / 2, centre + half, middle + height / 2);
            canvas.drawRoundRect(button, padding / 2, padding / 2, buttonPaint);
            canvas.drawText(label, centre, middle - (labelPaint.descent() + labelPaint.ascent()) / 2, labelPaint);
        }

        @Override
        public void setAlpha(int alpha) {
            paint.setAlpha(alpha);
            labelPaint.setAlpha(alpha);
            buttonPaint.setAlpha(alpha);
        }

        @Override
        public void setColorFilter(ColorFilter filter) {
            paint.setColorFilter(filter);
            labelPaint.setColorFilter(filter);
            buttonPaint.setColorFilter(filter);
        }

        @Override
        public int getOpacity() {
            return PixelFormat.OPAQUE;
        }
    }

    private TextView addStatus(LinearLayout parent) {
        TextView status = new TextView(this);
        status.setTextSize(18);
        status.setMinHeight(dp(48));
        status.setGravity(Gravity.CENTER_VERTICAL);
        parent.addView(status, new LinearLayout.LayoutParams(-1, -2));
        return status;
    }

    private LinearLayout addRow(LinearLayout parent) {
        LinearLayout row = new LinearLayout(this);
        row.setOrientation(LinearLayout.HORIZONTAL);
        parent.addView(row, new LinearLayout.LayoutParams(-1, -2));
        return row;
    }

    private Button addRowButton(LinearLayout row, String text) {
        Button button = new Button(this);
        button.setText(text);
        row.addView(button, new LinearLayout.LayoutParams(0, -2, 1f));
        return button;
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
}
