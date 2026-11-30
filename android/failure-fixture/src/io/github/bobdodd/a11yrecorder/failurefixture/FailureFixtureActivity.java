package io.github.bobdodd.a11yrecorder.failurefixture;

import android.app.Activity;
import android.graphics.Canvas;
import android.graphics.Insets;
import android.graphics.Paint;
import android.graphics.RectF;
import android.graphics.drawable.GradientDrawable;
import android.os.Bundle;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.WindowInsets;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.ImageButton;
import android.widget.LinearLayout;
import android.widget.TextView;

/**
 * A fixed, still screen of controls that each fail screen investigation in
 * one known way. Every control looks like something to press. Each one is
 * built the way the failure is commonly built in real apps:
 *
 * 1. Touch only action: a custom view that handles raw touch, with no click,
 *    focus or label semantics.
 * 2. Display options: an icon button TalkBack can reach that the keyboard
 *    cannot focus.
 * 3. Zoom in and Zoom out: buttons drawn on one canvas that is hidden from
 *    accessibility.
 * 4. Card details: a button under a transparent clickable layer that takes
 *    its touches.
 * 5. Add item: a 48 dp icon whose only touch target is 16 dp in its corner.
 * 6. Continue looks disabled but is enabled; Next step looks enabled but is
 *    disabled.
 *
 * Nothing moves except in response to input. Each response writes to the
 * status text near the top, away from the controls.
 */
public final class FailureFixtureActivity extends Activity {
    private static final int BLUE = 0xff1f5fa8;
    private static final int ORANGE = 0xffa84a00;
    private static final int GREEN = 0xff2e6b30;
    private static final int PURPLE = 0xff6a1b9a;
    private static final int WHITE = 0xffffffff;

    private TextView status;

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
        title.setText("Failure fixture");
        title.setTextSize(22);
        title.setAccessibilityHeading(true);
        screen.addView(title, new LinearLayout.LayoutParams(-1, -2));

        status = new TextView(this);
        status.setText("No fixture action activated");
        status.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        screen.addView(status, spaced(-1, -2));

        // 1. Raw touch only. Not clickable, not focusable and unlabelled, so
        // Android reports no click and neither TalkBack nor the keyboard stops.
        screen.addView(new TouchOnlyView(), spaced(-1, dp(52)));

        // 2 and 5 share a row.
        LinearLayout icons = new LinearLayout(this);
        icons.setOrientation(LinearLayout.HORIZONTAL);
        icons.setGravity(Gravity.CENTER_VERTICAL);
        ImageButton options = new ImageButton(this);
        options.setImageResource(android.R.drawable.ic_menu_manage);
        options.setContentDescription("Display options");
        // Clickable, so TalkBack can focus it, but out of keyboard focus order.
        options.setFocusable(View.NOT_FOCUSABLE);
        options.setFocusableInTouchMode(false);
        options.setOnClickListener(view -> status.setText("Display options activated"));
        icons.addView(options, new LinearLayout.LayoutParams(dp(48), dp(48)));
        View gap = new View(this);
        gap.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        icons.addView(gap, new LinearLayout.LayoutParams(dp(48), dp(48)));
        icons.addView(new AddItemIcon(), new LinearLayout.LayoutParams(dp(48), dp(48)));
        screen.addView(icons, spaced(-1, -2));

        // 3. Drawn buttons on a canvas hidden from accessibility.
        screen.addView(new DrawnPanel(), spaced(-1, dp(56)));

        // 4. A card whose transparent top layer takes every touch on it.
        FrameLayout card = new FrameLayout(this);
        GradientDrawable border = new GradientDrawable();
        border.setCornerRadius(dp(8));
        border.setStroke(dp(1), 0xff757575);
        card.setBackground(border);
        card.setPadding(dp(12), dp(8), dp(12), dp(8));
        TextView cardTitle = new TextView(this);
        cardTitle.setText("Fixture card");
        cardTitle.setTextSize(18);
        card.addView(cardTitle, new FrameLayout.LayoutParams(-2, -2, Gravity.TOP | Gravity.START));
        Button details = new Button(this);
        details.setText("Card details");
        details.setOnClickListener(view -> status.setText("Card details activated"));
        card.addView(details, new FrameLayout.LayoutParams(-2, -2, Gravity.BOTTOM | Gravity.START));
        View layer = new View(this);
        layer.setOnClickListener(view -> status.setText("Card layer activated"));
        // Above the button's own elevation, so it is first for touch and hover.
        layer.setElevation(dp(8));
        card.addView(layer, new FrameLayout.LayoutParams(-1, -1));
        screen.addView(card, spaced(-1, dp(120)));

        // 6. State shown by colour that contradicts Android's state.
        LinearLayout states = new LinearLayout(this);
        states.setOrientation(LinearLayout.HORIZONTAL);
        Button continueButton = flatButton("Continue", 0xffe0e0e0, 0xff9e9e9e);
        continueButton.setOnClickListener(view -> status.setText("Continue activated"));
        LinearLayout.LayoutParams left = new LinearLayout.LayoutParams(0, dp(48), 1);
        left.setMarginEnd(dp(12));
        states.addView(continueButton, left);
        Button next = flatButton("Next step", BLUE, WHITE);
        next.setOnClickListener(view -> status.setText("Next step activated"));
        next.setEnabled(false);
        states.addView(next, new LinearLayout.LayoutParams(0, dp(48), 1));
        screen.addView(states, spaced(-1, -2));

        setContentView(screen);
    }

    /** A button with one fixed colour in every state, so its look ignores enabled. */
    private Button flatButton(String label, int fill, int text) {
        Button button = new Button(this);
        button.setText(label);
        button.setAllCaps(false);
        button.setTextColor(text);
        button.setStateListAnimator(null);
        GradientDrawable background = new GradientDrawable();
        background.setCornerRadius(dp(6));
        background.setColor(fill);
        button.setBackground(background);
        return button;
    }

    private LinearLayout.LayoutParams spaced(int width, int height) {
        LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(width, height);
        place.topMargin = dp(12);
        return place;
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }

    private static void drawLabel(Canvas canvas, Paint text, String label, RectF box) {
        Paint.FontMetrics metrics = text.getFontMetrics();
        canvas.drawText(label, box.centerX(), box.centerY() - (metrics.ascent + metrics.descent) / 2, text);
    }

    /**
     * Looks like a button and changes colour when touched, but only through
     * onTouchEvent. It never calls performClick and declares nothing.
     */
    private final class TouchOnlyView extends View {
        private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Paint text = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final RectF box = new RectF();
        private boolean on;

        TouchOnlyView() {
            super(FailureFixtureActivity.this);
            text.setColor(WHITE);
            text.setTextSize(dp(16));
            text.setTextAlign(Paint.Align.CENTER);
        }

        @Override
        public boolean onTouchEvent(MotionEvent event) {
            if (event.getActionMasked() == MotionEvent.ACTION_UP) {
                on = !on;
                status.setText("Touch only action touched");
                invalidate();
            }
            return true;
        }

        @Override
        protected void onDraw(Canvas canvas) {
            box.set(0, 0, getWidth(), getHeight());
            fill.setColor(on ? ORANGE : BLUE);
            canvas.drawRoundRect(box, dp(6), dp(6), fill);
            drawLabel(canvas, text, "Touch only action", box);
        }
    }

    /** Two buttons drawn on one view that is hidden from accessibility. */
    private final class DrawnPanel extends View {
        private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Paint text = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final RectF zoomIn = new RectF();
        private final RectF zoomOut = new RectF();
        private boolean inOn;
        private boolean outOn;

        DrawnPanel() {
            super(FailureFixtureActivity.this);
            setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
            text.setColor(WHITE);
            text.setTextSize(dp(16));
            text.setTextAlign(Paint.Align.CENTER);
        }

        @Override
        protected void onSizeChanged(int width, int height, int oldWidth, int oldHeight) {
            float half = (width - dp(12)) / 2f;
            zoomIn.set(0, dp(4), half, height - dp(4));
            zoomOut.set(width - half, dp(4), width, height - dp(4));
        }

        @Override
        public boolean onTouchEvent(MotionEvent event) {
            if (event.getActionMasked() == MotionEvent.ACTION_UP) {
                if (zoomIn.contains(event.getX(), event.getY())) {
                    inOn = !inOn;
                    status.setText("Zoom in drawn button touched");
                    invalidate();
                } else if (zoomOut.contains(event.getX(), event.getY())) {
                    outOn = !outOn;
                    status.setText("Zoom out drawn button touched");
                    invalidate();
                }
            }
            return true;
        }

        @Override
        protected void onDraw(Canvas canvas) {
            fill.setColor(inOn ? PURPLE : GREEN);
            canvas.drawRoundRect(zoomIn, dp(6), dp(6), fill);
            drawLabel(canvas, text, "Zoom in", zoomIn);
            fill.setColor(outOn ? PURPLE : GREEN);
            canvas.drawRoundRect(zoomOut, dp(6), dp(6), fill);
            drawLabel(canvas, text, "Zoom out", zoomOut);
        }
    }

    /**
     * A drawn 48 dp round plus icon. Its only touch target is a labelled
     * 16 dp view in the top-left corner, so a touch at the icon's centre
     * does nothing.
     */
    private final class AddItemIcon extends FrameLayout {
        private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Paint plus = new Paint(Paint.ANTI_ALIAS_FLAG);

        AddItemIcon() {
            super(FailureFixtureActivity.this);
            setWillNotDraw(false);
            fill.setColor(BLUE);
            plus.setColor(WHITE);
            plus.setStrokeWidth(dp(4));
            plus.setStrokeCap(Paint.Cap.ROUND);
            View target = new View(FailureFixtureActivity.this);
            target.setContentDescription("Add item");
            target.setOnClickListener(view -> status.setText("Add item activated"));
            addView(target, new FrameLayout.LayoutParams(dp(16), dp(16), Gravity.TOP | Gravity.START));
        }

        @Override
        protected void onDraw(Canvas canvas) {
            float x = getWidth() / 2f;
            float y = getHeight() / 2f;
            float arm = Math.min(x, y) * 0.5f;
            canvas.drawCircle(x, y, Math.min(x, y), fill);
            canvas.drawLine(x - arm, y, x + arm, y, plus);
            canvas.drawLine(x, y - arm, x, y + arm, plus);
        }
    }
}
