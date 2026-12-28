package io.github.bobdodd.a11yrecorder.explorefixture;

/**
 * Where the home screen's parts are for a given place of the divider, the
 * line between the map and the sheet, as the real app's home screen lays
 * them out. Plain Java, so HomeGeometryCheck can check it with no Android.
 *
 * The map runs from the window's top to the divider. A grip sits on the
 * divider, drawn over the map's foot, and the sheet runs from the divider to
 * the window's foot. The round buttons ride on the divider. The divider
 * starts 42% of the way down, and rests anywhere from the window's top
 * (expanded: the map has no height) to where only the sheet's header shows
 * above the navigation bar (collapsed). A scroll action moves it to one end
 * or the other, never back to where it started; only a drag can bring it
 * near there.
 */
final class HomeGeometry {
    /** The share of the window above the divider at first. */
    static final float ANCHOR_SHARE = 0.42f;
    static final int HEADER_DP = 75;
    static final int GRIP_DP = 19;
    static final int GAP_DP = 8;

    private final int height;
    private final int navigation;
    private final float density;
    private final int loss;
    private final int step;
    private final int fling;

    /**
     * @param height the window's height in pixels
     * @param navigation the height of the navigation bar over the window's foot
     * @param loss pixels of a drag the divider does not follow, as touch slop
     * @param step with more than 0, a dragged divider rests only at whole steps of this many pixels, and never where it started
     * @param fling pixels the divider carries on after a fast release
     */
    HomeGeometry(int height, int navigation, float density, int loss, int step, int fling) {
        this.height = height;
        this.navigation = navigation;
        this.density = density;
        this.loss = loss;
        this.step = step;
        this.fling = fling;
    }

    int px(int dp) {
        return (int) (dp * density);
    }

    int anchor() {
        return Math.round(height * ANCHOR_SHARE);
    }

    int collapsed() {
        return Math.max(0, height - navigation - px(HEADER_DP));
    }

    int expanded() {
        return 0;
    }

    int clamp(int divider) {
        return Math.max(expanded(), Math.min(collapsed(), divider));
    }

    int mapBottom(int divider) {
        return divider;
    }

    int gripTop(int divider) {
        return divider - px(GRIP_DP);
    }

    int buttonsBottom(int divider) {
        return gripTop(divider) - px(GAP_DP);
    }

    /** Where a scroll action takes the divider: forward expands the sheet, backward collapses it. */
    int scrolled(boolean forward, int divider) {
        return forward ? expanded() : collapsed();
    }

    /** Whether the page offers a scroll action that way with the divider here. */
    boolean offers(boolean forward, int divider) {
        return forward ? divider > expanded() : divider < collapsed();
    }

    /** Whether a touch at this height starts on the grip or the sheet, so that a drag from it moves the divider. */
    boolean isSheetTouch(float y, int divider) {
        return y >= gripTop(divider);
    }

    /** Where a drag that started with the divider at start and has moved this far puts the divider, before it rests. */
    int dragTarget(int start, float moved) {
        if (Math.abs(moved) <= loss) {
            return start;
        }
        return clamp(Math.round(start + moved - Math.signum(moved) * loss));
    }

    /** Where the divider carries on to after a fast release in this direction. */
    int flung(int divider, float speed) {
        return clamp(Math.round(divider + Math.signum(speed) * fling));
    }

    /** Where a dragged divider rests: with a step, the nearest whole step, and never where it started. */
    int rest(int divider) {
        if (step <= 0) {
            return clamp(divider);
        }
        int rested = Math.round(divider / (float) step) * step;
        if (rested == anchor()) {
            rested -= step;
        }
        return clamp(rested);
    }

    /** How far the top bar is pushed up, so the rising sheet pushes it off the top. */
    int topBarShift(int divider, int barBottom) {
        return Math.min(0, gripTop(divider) - (barBottom + px(GAP_DP)));
    }

    /** A marker's height on the map: the map keeps its centre, so a marker moves by half the map's change. */
    int markerY(int divider, int offsetDp) {
        return mapBottom(divider) / 2 + px(offsetDp);
    }
}
