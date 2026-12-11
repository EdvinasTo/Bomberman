package bomberman.ui.visual;

import java.awt.Graphics;
import java.awt.image.BufferedImage;

public final class TileAppearance implements ITileAppearance {
    private final BufferedImage image;

    public TileAppearance(BufferedImage image) {
        this.image = image;
    }

    @Override
    public void draw(Graphics g, int x, int y) {
        g.drawImage(image, x, y, null);
    }
}
