package bomberman.ui.visual;

import bomberman.model.Explosion;
import java.awt.Color;
import java.awt.Graphics2D;

public final class StandardExplosionVisual extends ExplosionVisual {
    @Override public void draw(Graphics2D g, Explosion explosion) {
        g.setColor(new Color(230, 65, 28, 210));
        g.fillRect(explosion.getX() - 30, explosion.getY() - 30, 60, 60);
        g.setColor(new Color(255, 210, 65));
        g.fillRect(explosion.getX() - 14, explosion.getY() - 14, 28, 28);
    }
}
