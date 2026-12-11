package bomberman.ui.visual;

import java.awt.Color;
import java.awt.Graphics2D;
import java.awt.image.BufferedImage;
import java.util.EnumMap;
import java.util.Map;

public final class TileAppearanceFactory {
    private static final int TILE_SIZE = 60;

    private final Map<TileTheme, Map<TileKind, ITileAppearance>> appearances =
            new EnumMap<>(TileTheme.class);

    public synchronized ITileAppearance get(TileTheme theme, TileKind kind) {
        return appearances.computeIfAbsent(theme, key -> new EnumMap<>(TileKind.class))
                .computeIfAbsent(kind, key -> new TileAppearance(renderTile(theme, key)));
    }

    private BufferedImage renderTile(TileTheme theme, TileKind kind) {
        BufferedImage image = new BufferedImage(TILE_SIZE, TILE_SIZE, BufferedImage.TYPE_INT_RGB);
        Graphics2D g = image.createGraphics();
        try {
            switch (theme) {
                case STANDARD -> drawStandardTile(g, kind);
                case NEON -> drawNeonTile(g, kind);
            }
        } finally {
            g.dispose();
        }
        return image;
    }

    private void drawStandardTile(Graphics2D g, TileKind kind) {
        switch (kind) {
            case FLOOR -> {
                g.setColor(new Color(246, 246, 246));
                g.fillRect(0, 0, TILE_SIZE, TILE_SIZE);
                g.setColor(new Color(230, 230, 230));
                g.drawRect(0, 0, TILE_SIZE - 1, TILE_SIZE - 1);
            }
            case WALL -> {
                g.setColor(new Color(90, 95, 105));
                g.fillRect(0, 0, TILE_SIZE, TILE_SIZE);
                g.setColor(new Color(55, 60, 70));
                g.drawRect(3, 3, 53, 53);
            }
            case CRATE -> {
                g.setColor(new Color(160, 100, 45));
                g.fillRect(0, 0, TILE_SIZE, TILE_SIZE);
                g.setColor(new Color(100, 55, 25));
                g.drawLine(8, 8, 52, 52);
                g.drawLine(52, 8, 8, 52);
            }
        }
    }

    private void drawNeonTile(Graphics2D g, TileKind kind) {
        switch (kind) {
            case FLOOR -> {
                g.setColor(new Color(20, 25, 45));
                g.fillRect(0, 0, TILE_SIZE, TILE_SIZE);
                g.setColor(new Color(42, 50, 75));
                g.drawRect(0, 0, TILE_SIZE - 1, TILE_SIZE - 1);
            }
            case WALL -> {
                g.setColor(new Color(40, 50, 82));
                g.fillRect(0, 0, TILE_SIZE, TILE_SIZE);
                g.setColor(new Color(0, 225, 245));
                g.drawRect(3, 3, 53, 53);
                g.drawLine(3, 29, 56, 29);
            }
            case CRATE -> {
                g.setColor(new Color(82, 34, 108));
                g.fillRect(0, 0, TILE_SIZE, TILE_SIZE);
                g.setColor(new Color(255, 65, 194));
                g.drawRect(3, 3, 53, 53);
                g.drawLine(10, 10, 50, 50);
                g.drawLine(50, 10, 10, 50);
            }
        }
    }
}
