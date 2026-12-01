package io.github.bobdodd.a11yrecorder.dynamicfixture;

import android.app.Activity;
import android.app.AlertDialog;
import android.graphics.Canvas;
import android.graphics.ColorFilter;
import android.graphics.Insets;
import android.graphics.Paint;
import android.graphics.PixelFormat;
import android.graphics.drawable.Drawable;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.view.Gravity;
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
 *    "Time to take action" setting is longer. The fourth of its four
 *    slides is only a picture: its words are drawn and its text view is
 *    empty, so what it shows is not in the accessibility tree.
 * 5. Pause slides: a button that stops and restarts the carousel.
 *
 * Once per opening of the screen, a Session ending dialog appears by itself
 * 25 seconds after the screen first came to the front, with a Continue
 * button. The timers run only while the screen is in front; the dialog's
 * time is counted only while the screen is in front. Every period is
 * shorter than the recorder's 5 second quiet watch, so each status line
 * and the carousel change at least once during it.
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

    private final Handler main = new Handler(Looper.getMainLooper());
    private final Runnable announcedTick = this::announcedTick;
    private final Runnable silentTick = this::silentTick;
    private final Runnable slideTick = this::slideTick;
    private final Runnable sessionEnding = this::showSessionEnding;

    private TextView announced;
    private TextView silent;
    private FrameLayout slideCard;
    private TextView slideText;
    private Button pause;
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
        slideCard.addView(slideText, new FrameLayout.LayoutParams(-1, -1));
        LinearLayout.LayoutParams cardPlace = new LinearLayout.LayoutParams(-1, dp(140));
        cardPlace.setMargins(0, dp(16), 0, dp(8));
        screen.addView(slideCard, cardPlace);
        showSlide();

        pause = new Button(this);
        pause.setText("Pause slides");
        screen.addView(pause, new LinearLayout.LayoutParams(-1, -2));
        pause.setOnClickListener(view -> {
            slidesPaused = !slidesPaused;
            pause.setText(slidesPaused ? "Play slides" : "Pause slides");
            main.removeCallbacks(slideTick);
            if (!slidesPaused && resumed) {
                main.postDelayed(slideTick, slideMs);
            }
        });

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
        if (slide == PICTURE_SLIDE) {
            slideCard.setBackground(new WordsDrawable(SLIDE_COLOURS[slide], SLIDES[slide], dp(24)));
            slideText.setText("");
        } else {
            slideCard.setBackgroundColor(SLIDE_COLOURS[slide]);
            slideText.setText("Slide " + (slide + 1) + " of " + SLIDES.length + ": " + SLIDES[slide]);
        }
    }

    /** A coloured background with words drawn on it, which no accessibility node carries. */
    private static final class WordsDrawable extends Drawable {
        private final int colour;
        private final String words;
        private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);

        WordsDrawable(int colour, String words, float size) {
            this.colour = colour;
            this.words = words;
            paint.setColor(0xffffffff);
            paint.setTextSize(size);
            paint.setTextAlign(Paint.Align.CENTER);
            paint.setFakeBoldText(true);
        }

        @Override
        public void draw(Canvas canvas) {
            canvas.drawColor(colour);
            float baseline = getBounds().exactCenterY() - (paint.descent() + paint.ascent()) / 2;
            canvas.drawText(words, getBounds().exactCenterX(), baseline, paint);
        }

        @Override
        public void setAlpha(int alpha) {
            paint.setAlpha(alpha);
        }

        @Override
        public void setColorFilter(ColorFilter filter) {
            paint.setColorFilter(filter);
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

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
}
