package io.github.bobdodd.a11yrecorder.motionfixture;

import android.animation.ValueAnimator;
import android.app.Activity;
import android.content.res.AssetFileDescriptor;
import android.graphics.Canvas;
import android.graphics.Insets;
import android.graphics.Paint;
import android.graphics.RectF;
import android.graphics.SurfaceTexture;
import android.media.MediaPlayer;
import android.os.Bundle;
import android.view.Gravity;
import android.view.Surface;
import android.view.TextureView;
import android.view.View;
import android.view.WindowInsets;
import android.view.animation.LinearInterpolator;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.Switch;
import android.widget.TextView;

import java.io.IOException;

/**
 * A fixed screen whose controls never move, with continuous motion beside
 * and below them: a spinning indicator next to the heading and a muted,
 * looping video that plays on its own in the bottom part of the screen.
 * The video holds scene cuts every two seconds and slow movement between
 * them, so a screen-stability check sees large, repeated pixel change in
 * one region while the controls stay where they are.
 */
public final class MotionFixtureActivity extends Activity {
    private static final String VIDEO = "fixture-motion.mp4";

    private TextView status;
    private Spinner spinner;
    private MediaPlayer player;
    private boolean prepared;
    private boolean motionPaused;
    private boolean resumed;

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

        LinearLayout header = new LinearLayout(this);
        header.setOrientation(LinearLayout.HORIZONTAL);
        header.setGravity(Gravity.CENTER_VERTICAL);
        TextView title = new TextView(this);
        title.setText("Motion fixture");
        title.setTextSize(22);
        title.setAccessibilityHeading(true);
        header.addView(title, new LinearLayout.LayoutParams(0, -2, 1));
        spinner = new Spinner();
        header.addView(spinner, new LinearLayout.LayoutParams(dp(32), dp(32)));
        screen.addView(header, new LinearLayout.LayoutParams(-1, -2));

        Button first = addButton(screen, "First motion action");
        Button second = addButton(screen, "Second motion action");
        Switch setting = new Switch(this);
        setting.setText("Fixture setting");
        setting.setMinHeight(dp(48));
        screen.addView(setting, new LinearLayout.LayoutParams(-1, -2));
        Button pause = addButton(screen, "Pause motion");

        status = new TextView(this);
        status.setText("No motion action activated");
        status.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        screen.addView(status, new LinearLayout.LayoutParams(-1, -2));

        // Empty space, so the video sits at the bottom of every screen size.
        View space = new View(this);
        space.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        screen.addView(space, new LinearLayout.LayoutParams(-1, 0, 1));

        FrameLayout videoArea = new FrameLayout(this);
        videoArea.setBackgroundColor(0xff000000);
        TextureView video = new TextureView(this);
        video.setContentDescription("Fixture video, plays automatically");
        video.setSurfaceTextureListener(new VideoSurface());
        videoArea.addView(video, new FrameLayout.LayoutParams(-1, -1));
        Button details = new Button(this);
        details.setText("Video details");
        FrameLayout.LayoutParams detailsPlace = new FrameLayout.LayoutParams(-2, -2, Gravity.BOTTOM | Gravity.START);
        detailsPlace.setMargins(dp(8), dp(8), dp(8), dp(8));
        videoArea.addView(details, detailsPlace);
        int videoHeight = Math.round(getResources().getDisplayMetrics().heightPixels * 0.35f);
        screen.addView(videoArea, new LinearLayout.LayoutParams(-1, videoHeight));

        first.setOnClickListener(view -> status.setText("First motion action activated"));
        second.setOnClickListener(view -> status.setText("Second motion action activated"));
        setting.setOnCheckedChangeListener((view, on) ->
                status.setText(on ? "Fixture setting on" : "Fixture setting off"));
        details.setOnClickListener(view -> status.setText("Video details activated"));
        pause.setOnClickListener(view -> {
            motionPaused = !motionPaused;
            pause.setText(motionPaused ? "Resume motion" : "Pause motion");
            status.setText(motionPaused ? "Motion paused" : "Motion playing");
            applyMotion();
        });
        setContentView(screen);
    }

    @Override
    protected void onResume() {
        super.onResume();
        resumed = true;
        applyMotion();
    }

    @Override
    protected void onPause() {
        super.onPause();
        resumed = false;
        applyMotion();
    }

    private void applyMotion() {
        boolean run = !motionPaused && resumed;
        if (run) {
            spinner.start();
        } else {
            spinner.stop();
        }
        if (player == null || !prepared) {
            return;
        }
        if (run && !player.isPlaying()) {
            player.start();
        } else if (!run && player.isPlaying()) {
            player.pause();
        }
    }

    private Button addButton(LinearLayout parent, String label) {
        Button button = new Button(this);
        button.setText(label);
        parent.addView(button, new LinearLayout.LayoutParams(-1, -2));
        return button;
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }

    /** Plays the bundled video, muted and looping, onto the texture. */
    private final class VideoSurface implements TextureView.SurfaceTextureListener {
        private Surface surface;

        @Override
        public void onSurfaceTextureAvailable(SurfaceTexture texture, int width, int height) {
            surface = new Surface(texture);
            MediaPlayer media = new MediaPlayer();
            try (AssetFileDescriptor file = getAssets().openFd(VIDEO)) {
                media.setDataSource(file);
            } catch (IOException e) {
                media.release();
                status.setText("The fixture video could not be opened");
                return;
            }
            media.setSurface(surface);
            media.setLooping(true);
            media.setVolume(0f, 0f);
            media.setOnPreparedListener(ready -> {
                prepared = true;
                applyMotion();
            });
            player = media;
            media.prepareAsync();
        }

        @Override
        public void onSurfaceTextureSizeChanged(SurfaceTexture texture, int width, int height) {
        }

        @Override
        public boolean onSurfaceTextureDestroyed(SurfaceTexture texture) {
            if (player != null) {
                player.release();
                player = null;
            }
            prepared = false;
            if (surface != null) {
                surface.release();
                surface = null;
            }
            return true;
        }

        @Override
        public void onSurfaceTextureUpdated(SurfaceTexture texture) {
        }
    }

    /**
     * A decorative arc that turns once every 1.2 seconds. Android's
     * animator duration scale applies, so it stands still when the phone's
     * animations are turned off.
     */
    private final class Spinner extends View {
        private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final RectF bounds = new RectF();
        private final ValueAnimator turn = ValueAnimator.ofFloat(0f, 360f);
        private float angle;

        Spinner() {
            super(MotionFixtureActivity.this);
            setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
            paint.setStyle(Paint.Style.STROKE);
            paint.setStrokeWidth(dp(4));
            paint.setStrokeCap(Paint.Cap.ROUND);
            paint.setColor(0xff1f5fa8);
            turn.setDuration(1200);
            turn.setRepeatCount(ValueAnimator.INFINITE);
            turn.setInterpolator(new LinearInterpolator());
            turn.addUpdateListener(animation -> {
                angle = (float) animation.getAnimatedValue();
                invalidate();
            });
        }

        void start() {
            if (!turn.isStarted()) {
                turn.start();
            } else if (turn.isPaused()) {
                turn.resume();
            }
        }

        void stop() {
            if (turn.isStarted() && !turn.isPaused()) {
                turn.pause();
            }
        }

        @Override
        protected void onDraw(Canvas canvas) {
            float inset = dp(4);
            bounds.set(inset, inset, getWidth() - inset, getHeight() - inset);
            canvas.drawArc(bounds, angle, 270f, false, paint);
        }
    }
}
