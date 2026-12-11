package bomberman.ui.visual;

import java.awt.Graphics2D;


public abstract class BlockVisual {
    private final ITileAppearance floor;
    private final ITileAppearance wall;
    private final ITileAppearance crate;

    protected BlockVisual(ITileAppearance floor, ITileAppearance wall, ITileAppearance crate) {
        this.floor = floor;
        this.wall = wall;
        this.crate = crate;
    }

    public void drawFloor(Graphics2D g, int x, int y) {
        floor.draw(g, x, y);
    }

    public void drawIndestructible(Graphics2D g, int x, int y) {
        wall.draw(g, x, y);
    }

    public void drawDestructible(Graphics2D g, int x, int y) {
        crate.draw(g, x, y);
    }
}
