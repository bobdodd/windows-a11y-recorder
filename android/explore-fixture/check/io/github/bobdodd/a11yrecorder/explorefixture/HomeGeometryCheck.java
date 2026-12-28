package io.github.bobdodd.a11yrecorder.explorefixture;

import java.util.ArrayList;
import java.util.List;

/**
 * Checks the home screen's geometry against the shape of the real app's
 * home screen, as its recorded trees show it on a 1080 by 2404 phone with a
 * 161 pixel status bar, a 117 pixel navigation bar and a density of 2.625:
 *
 * - The map runs from the window's top to the divider, so its height is the
 *   divider's place. At first the divider is 42% of the way down (the map
 *   ended at y 1010), with a 49 pixel grip drawn over the map's foot.
 * - The two round buttons ride on the divider, 20 pixels above the grip.
 * - The sheet's header, the tabs, is 197 pixels tall. Collapsed, the
 *   divider stops with the header just above the navigation bar (y 2091);
 *   expanded, it is at the window's top and the map has no height.
 * - A scroll action forward expands the sheet and a scroll action backward
 *   collapses it, from any place. Collapsed, only forward is offered;
 *   expanded, only backward. No scroll action brings the first layout back.
 * - A drag that starts on the grip or the sheet moves the divider, less the
 *   touch slop (a slow drag from y 2104 up 1081 pixels left the divider at
 *   y 1030, not 1010). A drag that starts on the map above the grip does not.
 * - The top buttons are pushed off the top as the sheet rises over them.
 *
 * It needs no Android: run it with a JDK from the fixture's folder,
 *   javac -d out src/io/github/bobdodd/a11yrecorder/explorefixture/HomeGeometry.java check/io/github/bobdodd/a11yrecorder/explorefixture/HomeGeometryCheck.java
 *   java -cp out io.github.bobdodd.a11yrecorder.explorefixture.HomeGeometryCheck
 * It prints each failed expectation and exits 1 if any failed.
 */
public final class HomeGeometryCheck {
    private static final List<String> FAILED = new ArrayList<>();

    private HomeGeometryCheck() {
    }

    public static void main(String[] arguments) {
        float density = 2.625f;
        HomeGeometry home = new HomeGeometry(2404, 117, density, 20, 7, 10);

        near("the first divider", home.anchor(), 1010, 2);
        near("the grip's top at first", home.gripTop(home.anchor()), 961, 2);
        near("the round buttons' foot at first", home.buttonsBottom(home.anchor()), 941, 2);
        near("the collapsed divider", home.collapsed(), 2091, 2);
        same("the expanded divider", home.expanded(), 0);
        same("the map's foot is the divider", home.mapBottom(1500), 1500);

        same("backward from the first layout collapses", home.scrolled(false, home.anchor()), home.collapsed());
        same("forward from the first layout expands", home.scrolled(true, home.anchor()), home.expanded());
        same("forward from part way expands", home.scrolled(true, 1298), home.expanded());
        same("backward from expanded collapses", home.scrolled(false, home.expanded()), home.collapsed());
        truth("both ways are offered at first", home.offers(true, home.anchor()) && home.offers(false, home.anchor()));
        truth("collapsed offers only forward", home.offers(true, home.collapsed()) && !home.offers(false, home.collapsed()));
        truth("expanded offers only backward", !home.offers(true, home.expanded()) && home.offers(false, home.expanded()));
        int[] starts = { home.anchor(), home.collapsed(), home.expanded(), 1298, 1500 };
        for (int start : starts) {
            truth("no scroll action from " + start + " returns to the first layout",
                home.scrolled(true, start) != home.anchor() && home.scrolled(false, start) != home.anchor());
        }

        int dragged = home.rest(home.dragTarget(home.collapsed(), 1023 - 2104));
        near("a slow drag up 1081 from collapsed", dragged, 1030, 3);
        truth("a drag never rests at the first layout", home.rest(home.anchor()) != home.anchor());
        truth("a drag on the grip is the sheet's", home.isSheetTouch(2050, home.collapsed()));
        truth("a drag on the header is the sheet's", home.isSheetTouch(2104, home.collapsed()));
        truth("a drag on the map above the grip is not the sheet's", !home.isSheetTouch(2028, home.collapsed()));

        same("the top buttons stay at first", home.topBarShift(home.anchor(), 337), 0);
        truth("the top buttons are pushed off when expanded", home.topBarShift(home.expanded(), 337) <= -337);

        int first = home.markerY(home.anchor(), 40);
        int later = home.markerY(home.collapsed(), 40);
        near("a marker moves by half the map's growth", later - first, (home.collapsed() - home.anchor()) / 2, 1);

        if (FAILED.isEmpty()) {
            System.out.println("All home geometry checks passed.");
            return;
        }
        for (String failure : FAILED) {
            System.out.println("FAILED: " + failure);
        }
        System.exit(1);
    }

    private static void near(String what, int got, int want, int within) {
        if (Math.abs(got - want) > within) {
            FAILED.add(what + ": " + got + ", not within " + within + " of " + want);
        }
    }

    private static void same(String what, int got, int want) {
        if (got != want) {
            FAILED.add(what + ": " + got + ", not " + want);
        }
    }

    private static void truth(String what, boolean met) {
        if (!met) {
            FAILED.add(what);
        }
    }
}
