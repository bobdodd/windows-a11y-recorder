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
 */
final class FixtureMapView extends TextureView implements TextureView.SurfaceTextureListener {
    interface Listener {
        void onMarker(int index);

        void onMapTap();
    }

    /** The markers' centres, as fractions of the surface's width and height. */
    static final float[][] MARKERS = { { 0.30f, 0.30f }, { 0.62f, 0.42f }, { 0.45f, 0.58f } };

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
        Canvas canvas = lockCanvas();
        if (canvas == null) {
            return;
        }
        try {
            canvas.drawColor(0xFFEDEAE2);
            Paint street = new Paint(Paint.ANTI_ALIAS_FLAG);
            street.setColor(Color.WHITE);
            street.setStrokeWidth(6 * density);
            float step = 64 * density;
            for (float x = step / 2; x < width; x += step) {
                canvas.drawLine(x, 0, x + step / 3, height, street);
            }
            for (float y = step / 2; y < height; y += step) {
                canvas.drawLine(0, y, width, y - step / 4, street);
            }
            Paint marker = new Paint(Paint.ANTI_ALIAS_FLAG);
            marker.setColor(0xFFC62828);
            for (float[] at : MARKERS) {
                canvas.drawCircle(at[0] * width, at[1] * height, radius(), marker);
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

    private int markerAt(float x, float y) {
        float reach = radius() * 2;
        for (int index = 0; index < MARKERS.length; index++) {
            float centreX = MARKERS[index][0] * getWidth();
            float centreY = MARKERS[index][1] * getHeight();
            if (Math.hypot(x - centreX, y - centreY) <= reach) {
                return index;
            }
        }
        return -1;
    }
}
