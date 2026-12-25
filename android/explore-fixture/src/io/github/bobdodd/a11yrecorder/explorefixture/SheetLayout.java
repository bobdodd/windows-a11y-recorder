package io.github.bobdodd.a11yrecorder.explorefixture;

import android.content.Context;
import android.graphics.Rect;
import android.os.Bundle;
import android.view.MotionEvent;
import android.view.VelocityTracker;
import android.view.View;
import android.view.accessibility.AccessibilityEvent;
import android.view.accessibility.AccessibilityNodeInfo;
import android.widget.FrameLayout;

/**
 * A bottom sheet as many map apps build theirs: one panel that slides inside
 * a container covering the screen's lower part. The container is the
 * scrollable node; its content moves when the panel slides, but by default
 * no TYPE_VIEW_SCROLLED event says so.
 *
 * The panel slides when:
 * - an accessibility service sends the container a scroll action, which it
 *   accepts (TalkBack does this to reach the rows below the visible part);
 * - a row below the visible part takes the keyboard's focus;
 * - a finger drags it. The panel does not follow the first drag_loss_px of
 *   a drag, as touch slop does, and after a fast release it carries on by
 *   fling_px, as a fling does. A release after a hold carries on by nothing.
 *
 * Once moved, the panel rests only at whole steps of panel_step_px from the
 * container's top, and never at its down position again, as a sheet that
 * snaps to its own grid does: a put-back can come near the down position but
 * not reach it exactly, so the layout it leaves is a few pixels off.
 *
 * A touch above the panel is not taken, so it reaches the map behind.
 *
 * The panel starts down and stays down through later layouts until
 * something moves it, as a sheet that keeps its collapsed state does. The
 * container's height can change after the first layout, when the window
 * insets arrive or change, and the down position changes with it.
 */
final class SheetLayout extends FrameLayout {
    /** The share of the container the panel sits below when it is down. */
    static final float DOWN_SHARE = 0.62f;

    private final Switches switches;
    private final float density;
    private View panel;
    /** True while the panel rests at its down position, whatever the container's height. */
    private boolean resting = true;
    private boolean dragging;
    private boolean tracking;
    private float startY;
    private float startTranslation;
    private VelocityTracker velocity;

    SheetLayout(Context context, Switches switches) {
        super(context);
        this.switches = switches;
        density = context.getResources().getDisplayMetrics().density;
        setClipChildren(true);
    }

    void setPanel(View panel) {
        this.panel = panel;
        addView(panel, new LayoutParams(-1, -1));
    }

    private float down() {
        return Math.round(getHeight() * DOWN_SHARE);
    }

    @Override
    protected void onLayout(boolean changed, int left, int top, int right, int bottom) {
        boolean first = panel != null && panel.getWidth() == 0;
        super.onLayout(changed, left, top, right, bottom);
        if (panel == null) {
            return;
        }
        if (first || resting || panel.getTranslationY() > down()) {
            panel.setTranslationY(down());
            resting = true;
        }
    }

    /** Slides the panel to the given offset from the container's top, within its range. */
    void moveTo(float offset) {
        float before = panel.getTranslationY();
        float after = rest(Math.max(0, Math.min(down(), Math.round(offset))));
        resting = after == down();
        if (after == before) {
            return;
        }
        panel.setTranslationY(after);
        if (switches.on(Switches.SHEET_SCROLL_EVENTS)) {
            AccessibilityEvent event = new AccessibilityEvent(AccessibilityEvent.TYPE_VIEW_SCROLLED);
            event.setScrollDeltaY(Math.round(before - after));
            onInitializeAccessibilityEvent(event);
            sendAccessibilityEventUnchecked(event);
        }
    }

    /**
     * The place the panel rests at for an offset: with a step, the nearest
     * whole step at or above it and short of the down position.
     */
    private float rest(float offset) {
        int step = switches.panelStep();
        if (step <= 0) {
            return offset;
        }
        float highest = (float) Math.ceil(down() / step - 1) * step;
        return Math.min(Math.round(offset / step) * step, Math.max(0, highest));
    }

    boolean isUp() {
        return panel.getTranslationY() <= 0;
    }

    @Override
    public void onInitializeAccessibilityNodeInfo(AccessibilityNodeInfo info) {
        super.onInitializeAccessibilityNodeInfo(info);
        info.setScrollable(true);
        if (panel != null && panel.getTranslationY() > 0) {
            info.addAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_FORWARD);
        }
        if (panel != null && panel.getTranslationY() < down()) {
            info.addAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_BACKWARD);
        }
    }

    @Override
    public boolean performAccessibilityAction(int action, Bundle arguments) {
        if (action == AccessibilityNodeInfo.ACTION_SCROLL_FORWARD) {
            moveTo(0);
            return true;
        }
        if (action == AccessibilityNodeInfo.ACTION_SCROLL_BACKWARD) {
            moveTo(down());
            return true;
        }
        return super.performAccessibilityAction(action, arguments);
    }

    @Override
    public void requestChildFocus(View child, View focused) {
        super.requestChildFocus(child, focused);
        Rect place = new Rect();
        focused.getDrawingRect(place);
        offsetDescendantRectToMyCoords(focused, place);
        if (place.bottom + panel.getTranslationY() > getHeight()) {
            moveTo(0);
        }
    }

    @Override
    public boolean dispatchTouchEvent(MotionEvent event) {
        if (event.getActionMasked() == MotionEvent.ACTION_DOWN && event.getY() < panel.getTranslationY()) {
            return false;
        }
        return super.dispatchTouchEvent(event);
    }

    @Override
    public boolean onInterceptTouchEvent(MotionEvent event) {
        follow(event);
        return dragging;
    }

    @Override
    public boolean onTouchEvent(MotionEvent event) {
        follow(event);
        return tracking;
    }

    private void follow(MotionEvent event) {
        switch (event.getActionMasked()) {
            case MotionEvent.ACTION_DOWN:
                end();
                tracking = true;
                dragging = false;
                startY = event.getRawY();
                startTranslation = panel.getTranslationY();
                velocity = VelocityTracker.obtain();
                velocity.addMovement(event);
                break;
            case MotionEvent.ACTION_MOVE:
                if (!tracking) {
                    break;
                }
                velocity.addMovement(event);
                float moved = event.getRawY() - startY;
                int loss = switches.dragLoss();
                if (!dragging && Math.abs(moved) > Math.max(loss, 1)) {
                    dragging = true;
                }
                if (dragging) {
                    moveTo(startTranslation + moved - Math.signum(moved) * loss);
                }
                break;
            case MotionEvent.ACTION_UP:
                if (tracking && dragging) {
                    velocity.addMovement(event);
                    velocity.computeCurrentVelocity(1000);
                    float speed = velocity.getYVelocity();
                    if (Math.abs(speed) > 300 * density) {
                        moveTo(panel.getTranslationY() + Math.signum(speed) * switches.fling());
                    }
                }
                end();
                break;
            case MotionEvent.ACTION_CANCEL:
                end();
                break;
            default:
                break;
        }
    }

    private void end() {
        tracking = false;
        dragging = false;
        if (velocity != null) {
            velocity.recycle();
            velocity = null;
        }
    }
}
