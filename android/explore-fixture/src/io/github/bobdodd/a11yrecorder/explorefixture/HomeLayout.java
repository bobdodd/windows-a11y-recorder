package io.github.bobdodd.a11yrecorder.explorefixture;

import android.animation.ValueAnimator;
import android.content.Context;
import android.graphics.Rect;
import android.os.Bundle;
import android.view.MotionEvent;
import android.view.VelocityTracker;
import android.view.View;
import android.view.ViewGroup;
import android.view.accessibility.AccessibilityEvent;
import android.view.accessibility.AccessibilityNodeInfo;
import android.view.animation.DecelerateInterpolator;

/**
 * The home screen's page, built as the real app's is: one container filling
 * the window that is the scrollable node, holding the map, a grip, the
 * sheet and the round buttons. The divider between the map and the sheet
 * decides the layout (HomeGeometry): the map runs from the top to the
 * divider, so it grows and shrinks as the divider moves, the grip sits on
 * the divider over the map's foot, the sheet runs from the divider to the
 * window's foot, and the round buttons ride above the grip.
 *
 * The divider moves when:
 * - an accessibility service sends the page a scroll action: forward
 *   expands the sheet to the window's top, so the map has no height, and
 *   backward collapses it until only its header shows. Each is animated over
 *   ANIMATION_MS, and neither brings the first layout back;
 * - a row below the window's foot takes the keyboard's focus, which expands
 *   the sheet;
 * - a finger drags the grip or the sheet. The divider does not follow the
 *   first drag_loss_px, as touch slop does, carries on by fling_px after a
 *   fast release, and rests where it is left, at whole steps of
 *   panel_step_px and never at its first place again. A drag that starts on
 *   the map above the grip is the map's, and moves nothing.
 *
 * By default no TYPE_VIEW_SCROLLED event says the divider moved.
 */
final class HomeLayout extends ViewGroup {
    interface Listener {
        /** The divider has moved; the activity moves what lies outside the page. */
        void onDivider(int divider);
    }

    static final long ANIMATION_MS = 250;

    private final Switches switches;
    private final Listener listener;
    private View map;
    private View grip;
    private View sheet;
    private View buttons;
    private int navigation;
    private HomeGeometry geometry;
    private int divider = -1;
    /** True until something moves the divider, so a change of window keeps it at its first place. */
    private boolean first = true;
    private ValueAnimator animation;
    private boolean tracking;
    private boolean dragging;
    private float startY;
    private int startDivider;
    private VelocityTracker velocity;

    HomeLayout(Context context, Switches switches, Listener listener) {
        super(context);
        this.switches = switches;
        this.listener = listener;
    }

    void setParts(View map, View sheet, View grip, View buttons) {
        this.map = map;
        this.sheet = sheet;
        this.grip = grip;
        this.buttons = buttons;
        addView(map);
        addView(sheet);
        addView(grip);
        addView(buttons);
    }

    /** The navigation bar's height over the window's foot, from the window's insets. */
    void setNavigation(int pixels) {
        if (pixels != navigation) {
            navigation = pixels;
            requestLayout();
        }
    }

    int divider() {
        return divider;
    }

    HomeGeometry geometry() {
        return geometry;
    }

    @Override
    protected void onMeasure(int widthSpec, int heightSpec) {
        int width = MeasureSpec.getSize(widthSpec);
        int height = MeasureSpec.getSize(heightSpec);
        setMeasuredDimension(width, height);
        geometry = new HomeGeometry(height, navigation, getResources().getDisplayMetrics().density,
            switches.dragLoss(), switches.panelStep(), switches.fling());
        if (divider < 0 || first) {
            divider = geometry.anchor();
        } else if (divider > geometry.collapsed()) {
            divider = geometry.collapsed();
        }
        map.measure(exactly(width), exactly(geometry.mapBottom(divider)));
        sheet.measure(exactly(width), exactly(Math.max(0, height - divider)));
        grip.measure(exactly(width), exactly(geometry.px(HomeGeometry.GRIP_DP)));
        buttons.measure(MeasureSpec.makeMeasureSpec(width, MeasureSpec.AT_MOST),
            MeasureSpec.makeMeasureSpec(height, MeasureSpec.AT_MOST));
    }

    private static int exactly(int size) {
        return MeasureSpec.makeMeasureSpec(Math.max(0, size), MeasureSpec.EXACTLY);
    }

    @Override
    protected void onLayout(boolean changed, int left, int top, int right, int bottom) {
        int width = right - left;
        map.layout(0, 0, width, geometry.mapBottom(divider));
        sheet.layout(0, divider, width, divider + sheet.getMeasuredHeight());
        int gripTop = geometry.gripTop(divider);
        grip.layout(0, gripTop, width, gripTop + grip.getMeasuredHeight());
        int foot = geometry.buttonsBottom(divider);
        int end = width - geometry.px(16);
        buttons.layout(end - buttons.getMeasuredWidth(), foot - buttons.getMeasuredHeight(), end, foot);
        listener.onDivider(divider);
    }

    /** Puts the divider at once at this place, within its range. */
    private void place(int to) {
        int before = divider;
        int after = geometry.clamp(to);
        if (after == before) {
            return;
        }
        first = false;
        divider = after;
        requestLayout();
        if (switches.on(Switches.SHEET_SCROLL_EVENTS)) {
            AccessibilityEvent event = new AccessibilityEvent(AccessibilityEvent.TYPE_VIEW_SCROLLED);
            event.setScrollDeltaY(after - before);
            onInitializeAccessibilityEvent(event);
            sendAccessibilityEventUnchecked(event);
        }
    }

    /** Moves the divider to this place over ANIMATION_MS, as the sheet's own settling does. */
    private void animateTo(int to) {
        stopAnimation();
        int from = divider;
        int target = geometry.clamp(to);
        if (from == target) {
            return;
        }
        animation = ValueAnimator.ofInt(from, target);
        animation.setDuration(ANIMATION_MS);
        animation.setInterpolator(new DecelerateInterpolator());
        animation.addUpdateListener(running -> place((Integer) running.getAnimatedValue()));
        animation.start();
    }

    private void stopAnimation() {
        if (animation != null) {
            animation.cancel();
            animation = null;
        }
    }

    @Override
    public CharSequence getAccessibilityClassName() {
        return android.widget.ScrollView.class.getName();
    }

    @Override
    public void onInitializeAccessibilityNodeInfo(AccessibilityNodeInfo info) {
        super.onInitializeAccessibilityNodeInfo(info);
        info.setScrollable(true);
        if (geometry == null) {
            return;
        }
        if (geometry.offers(true, divider)) {
            info.addAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_FORWARD);
        }
        if (geometry.offers(false, divider)) {
            info.addAction(AccessibilityNodeInfo.AccessibilityAction.ACTION_SCROLL_BACKWARD);
        }
    }

    @Override
    public boolean performAccessibilityAction(int action, Bundle arguments) {
        if (geometry != null && (action == AccessibilityNodeInfo.ACTION_SCROLL_FORWARD
                || action == AccessibilityNodeInfo.ACTION_SCROLL_BACKWARD)) {
            // Accepted even at the end it would move to, where nothing moves.
            animateTo(geometry.scrolled(action == AccessibilityNodeInfo.ACTION_SCROLL_FORWARD, divider));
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
        if (geometry != null && place.bottom > getHeight()) {
            animateTo(geometry.expanded());
        }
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
                if (geometry == null || !geometry.isSheetTouch(event.getY(), divider)) {
                    break;
                }
                stopAnimation();
                tracking = true;
                startY = event.getRawY();
                startDivider = divider;
                velocity = VelocityTracker.obtain();
                velocity.addMovement(event);
                break;
            case MotionEvent.ACTION_MOVE:
                if (!tracking) {
                    break;
                }
                velocity.addMovement(event);
                float moved = event.getRawY() - startY;
                if (!dragging && Math.abs(moved) > Math.max(switches.dragLoss(), 1)) {
                    dragging = true;
                }
                if (dragging) {
                    place(geometry.dragTarget(startDivider, moved));
                }
                break;
            case MotionEvent.ACTION_UP:
                if (tracking && dragging) {
                    velocity.addMovement(event);
                    velocity.computeCurrentVelocity(1000);
                    float speed = velocity.getYVelocity();
                    int left = divider;
                    if (Math.abs(speed) > 300 * getResources().getDisplayMetrics().density) {
                        left = geometry.flung(left, speed);
                    }
                    place(geometry.rest(left));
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
