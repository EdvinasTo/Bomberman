package bomberman.ui.visual;

import bomberman.model.Explosion;
import java.awt.Color;
import java.awt.Graphics2D;

public final class NeonExplosionVisual extends ExplosionVisual {
    @Override public void draw(Graphics2D g, Explosion explosion) {
        int x = explosion.getX() - 30;
        int y = explosion.getY() - 30;
        g.setColor(new Color(255, 35, 170, 225));
        g.fillRect(x, y, 60, 60);
        g.setColor(new Color(255, 248, 110));
        g.fillOval(x + 14, y + 14, 32, 32);
    }
}
