package io.github.bobdodd.a11yrecorder.explorefixture;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.SurfaceTexture;
import android.view.MotionEvent;
import android.view.TextureView;

/**
 * A map drawn on a TextureView, as map libraries draw theirs: a grid of
 * streets and three markers, none of them in the accessibility tree. The
 * only node is the whole surface, labelled "Map".
 *
 * A tap on a marker opens that marker's place. Any other tap goes to the
 * listener, which the home screen uses to close its layers card, so a tap
 * outside the card that lands on the map both closes the card and can open
 * a place.
 *
 * The surface runs from the window's top to the sheet's divider, so it grows
 * and shrinks as the divider moves. As a map library does when its view is
 * resized, the map keeps its centre: the streets and markers stay put
 * against the surface's middle, so each marker moves by half of the change,
 * and a marker past the surface's edge is not drawn and cannot be tapped.
 */
final class FixtureMapView extends TextureView implements TextureView.SurfaceTextureListener {
    interface Listener {
        void onMarker(int index);

        void onMapTap();
    }

    /** The markers' centres: a fraction of the surface's width, and dp from its middle (as HomeGeometry.markerY). */
    static final float[] MARKER_X = { 0.30f, 0.62f, 0.45f };
    static final int[] MARKER_DY = { -120, -40, 60 };

    private final Listener listener;
    private final float density;
    private float downX;
    private float downY;

    FixtureMapView(Context context, Listener listener) {
        super(context);
        this.listener = listener;
        density = context.getResources().getDisplayMetrics().density;
        setSurfaceTextureListener(this);
        setContentDescription("Map");
        setClickable(true);
    }

    @Override
    public void onSurfaceTextureAvailable(SurfaceTexture surface, int width, int height) {
        draw(width, height);
    }

    @Override
    public void onSurfaceTextureSizeChanged(SurfaceTexture surface, int width, int height) {
        draw(width, height);
    }

    @Override
    public boolean onSurfaceTextureDestroyed(SurfaceTexture surface) {
        return true;
    }

    @Override
    public void onSurfaceTextureUpdated(SurfaceTexture surface) {
    }

    private void draw(int width, int height) {
        if (width <= 0 || height <= 0) {
            return;
        }
        Canvas canvas = lockCanvas();
        if (canvas == null) {
            return;
        }
        try {
            canvas.drawColor(0xFFEDEAE2);
            Paint street = new Paint(Paint.ANTI_ALIAS_FLAG);
            street.setColor(Color.WHITE);
            street.setStrokeWidth(6 * density);
            // The streets are laid from the middle out, so they keep their place against it.
            float step = 64 * density;
            float middle = height / 2f;
            for (float x = step / 2; x < width; x += step) {
                canvas.drawLine(x, 0, x + step / 3, height, street);
            }
            float first = middle - (float) Math.ceil(middle / step) * step;
            for (float y = first; y < height + step; y += step) {
                canvas.drawLine(0, y, width, y - step / 4, street);
            }
            Paint marker = new Paint(Paint.ANTI_ALIAS_FLAG);
            marker.setColor(0xFFC62828);
            for (int index = 0; index < MARKER_X.length; index++) {
                float y = markerY(index, height);
                if (y >= 0 && y <= height) {
                    canvas.drawCircle(MARKER_X[index] * width, y, radius(), marker);
                }
            }
        } finally {
            unlockCanvasAndPost(canvas);
        }
    }

    private float radius() {
        return 14 * density;
    }

    @Override
    public boolean onTouchEvent(MotionEvent event) {
        if (event.getActionMasked() == MotionEvent.ACTION_DOWN) {
            downX = event.getX();
            downY = event.getY();
            return true;
        }
        if (event.getActionMasked() == MotionEvent.ACTION_UP
                && Math.hypot(event.getX() - downX, event.getY() - downY) < 12 * density) {
            performClick();
            int hit = markerAt(event.getX(), event.getY());
            listener.onMapTap();
            if (hit >= 0) {
                listener.onMarker(hit);
            }
            return true;
        }
        return super.onTouchEvent(event);
    }

    @Override
    public boolean performClick() {
        return super.performClick();
    }

    private float markerY(int index, int height) {
        return height / 2f + MARKER_DY[index] * density;
    }

    private int markerAt(float x, float y) {
        float reach = radius() * 2;
        for (int index = 0; index < MARKER_X.length; index++) {
            float centreX = MARKER_X[index] * getWidth();
            float centreY = markerY(index, getHeight());
            if (centreY < 0 || centreY > getHeight()) {
                continue;
            }
            if (Math.hypot(x - centreX, y - centreY) <= reach) {
                return index;
            }
        }
        return -1;
    }
}
