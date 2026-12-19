
package bomberman.ui;

import bomberman.model.BlockView;
import bomberman.model.Bomb;
import bomberman.model.EnemyView;
import bomberman.model.Explosion;
import bomberman.model.GameState;
import bomberman.network.NetworkManager;
import bomberman.ui.visual.*;

import javax.swing.*;
import java.awt.*;
import java.awt.event.ActionEvent;
import java.util.HashSet;
import java.util.Map;
import java.util.Set;

public class GamePanel extends JPanel {
    private static final TileAppearanceFactory TILE_APPEARANCES = new TileAppearanceFactory();

    private final GameState gameState;
    private final NetworkManager networkManager;
    private final Timer movementTimer;

    private IVisualFactory visualFactory;
    private PlayerVisual playerVisual;
    private BombVisual bombVisual;
    private BlockVisual blockVisual;
    private ExplosionVisual explosionVisual;
    private boolean neonTheme = false;

    private int moveDx;
    private int moveDy;
    private final Set<String> heldMovementKeys = new HashSet<>();

    public GamePanel(GameState gameState, NetworkManager networkManager) {
        this.gameState = gameState;
        this.networkManager = networkManager;

        // The 11x9 arena remains 660x540; the extra 70px is a diagnostics footer.
        setPreferredSize(new Dimension(660, 610));
        setBackground(Color.WHITE);
        setFocusable(true);

        movementTimer = new Timer(30, e -> sendMovement());
        setVisualFactory(new StandardVisualFactory(TILE_APPEARANCES));
        setupKeyBindings();
    }

    // Abstract Factory chooses a consistent family of graphics products.
    // Decorator adds 3 independent layers around the factory-created player.
    public final void setVisualFactory(IVisualFactory factory) {
        this.visualFactory = java.util.Objects.requireNonNull(factory, "factory");
        playerVisual = new PlayerCoordinatesDecorator(
                new PlayerNameDecorator(
                        new PlayerFrameDecorator(factory.createPlayerVisual())));
        bombVisual = factory.createBombVisual();
        blockVisual = factory.createBlockVisual();
        explosionVisual = factory.createExplosionVisual();
        neonTheme = factory instanceof NeonVisualFactory;
        repaint();
    }

    private void setupKeyBindings() {
        for (String key : new String[]{"LEFT", "RIGHT", "UP", "DOWN", "W", "A", "S", "D"}) {
            bindMoveKey(key);
        }

        getInputMap(WHEN_IN_FOCUSED_WINDOW)
                .put(KeyStroke.getKeyStroke("pressed SPACE"), "DROP_BOMB");
        getActionMap().put("DROP_BOMB", new AbstractAction() {
            @Override
            public void actionPerformed(ActionEvent e) {
                networkManager.sendPlaceBomb();
            }
        });

        // T switches the Abstract Factory graphics family at runtime.
        getInputMap(WHEN_IN_FOCUSED_WINDOW)
                .put(KeyStroke.getKeyStroke("pressed T"), "CHANGE_THEME");
        getActionMap().put("CHANGE_THEME", new AbstractAction() {
            @Override public void actionPerformed(ActionEvent e) {
                setVisualFactory(neonTheme
                        ? new StandardVisualFactory(TILE_APPEARANCES)
                        : new NeonVisualFactory(TILE_APPEARANCES));
            }
        });

        // Live Visitor and Memento commands, while playing in the normal game window.
        bindArenaKey("F6", "ARENA_STATS", networkManager::inspectArenaStatistics);
        bindArenaKey("F7", "ARENA_SAVE", networkManager::saveArenaCheckpoint);
        bindArenaKey("F8", "ARENA_RESTORE", networkManager::restoreArenaCheckpoint);
        bindArenaKey("F9", "ARENA_VALIDATE", networkManager::validateCurrentArena);
        bindArenaKey("F10", "ARENA_REMOVE_WALL", networkManager::removeOneDestructibleForInspection);

        //UNDO
        getInputMap(WHEN_IN_FOCUSED_WINDOW)
                .put(KeyStroke.getKeyStroke("pressed Z"), "UNDO");
        getActionMap().put("UNDO", new AbstractAction() {
            @Override
            public void actionPerformed(ActionEvent e) {
                networkManager.sendUndo();
            }
        });
    }

    private void bindArenaKey(String key, String action, Runnable command) {
        getInputMap(WHEN_IN_FOCUSED_WINDOW)
                .put(KeyStroke.getKeyStroke("pressed " + key), action);
        getActionMap().put(action, new AbstractAction() {
            @Override public void actionPerformed(ActionEvent e) { command.run(); }
        });
    }

    private void bindMoveKey(String key) {
        String pressed = key + "_PRESSED";
        String released = key + "_RELEASED";

        getInputMap(WHEN_IN_FOCUSED_WINDOW).put(
                KeyStroke.getKeyStroke("pressed " + key), pressed);

        getInputMap(WHEN_IN_FOCUSED_WINDOW).put(
                KeyStroke.getKeyStroke("released " + key), released);

        getActionMap().put(pressed, new AbstractAction() {
            @Override
            public void actionPerformed(ActionEvent e) {
                if (heldMovementKeys.add(key)) updateMovementDirection(true);
            }
        });

        getActionMap().put(released, new AbstractAction() {
            @Override
            public void actionPerformed(ActionEvent e) {
                if (heldMovementKeys.remove(key)) updateMovementDirection(false);
            }
        });
    }

    private boolean isDirectionHeld(String arrow, String letter) {
        return heldMovementKeys.contains(arrow) || heldMovementKeys.contains(letter);
    }

    private void updateMovementDirection(boolean keyPressed) {
        int dx = (isDirectionHeld("RIGHT", "D") ? 1 : 0) - (isDirectionHeld("LEFT", "A") ? 1 : 0);
        int dy = (isDirectionHeld("DOWN", "S") ? 1 : 0) - (isDirectionHeld("UP", "W") ? 1 : 0);
        int step = dx != 0 && dy != 0 ? 3 : 4;
        boolean directionChanged = moveDx != dx * step || moveDy != dy * step;
        moveDx = dx * step;
        moveDy = dy * step;

        if (moveDx == 0 && moveDy == 0) {
            movementTimer.stop();
        } else {
            if (!movementTimer.isRunning()) movementTimer.start();
            if (keyPressed && directionChanged) sendMovement();
        }
    }

    private void sendMovement() {
        Window window = SwingUtilities.getWindowAncestor(this);
        if (window == null || !window.isFocused()) {
            stopMovement();
            return;
        }

        synchronized (gameState) {
            networkManager.sendMove(gameState.getPlayerX() + moveDx, gameState.getPlayerY() + moveDy);
        }
    }

    private void stopMovement() {
        movementTimer.stop();
        heldMovementKeys.clear();
        moveDx = 0;
        moveDy = 0;
    }

    @Override
    public void removeNotify() {
        stopMovement();
        super.removeNotify();
    }

    @Override
    protected void paintComponent(Graphics g) {
        super.paintComponent(g);

        Graphics2D g2 = (Graphics2D) g.create();

        try {
            // Draw all floor cells; the Builder uses null for walkable cells.
            for (int row = 0; row < gameState.getArenaHeight(); row++) {
                for (int col = 0; col < gameState.getArenaWidth(); col++) {
                    blockVisual.drawFloor(g2, col * 60, row * 60);
                }
            }

            // Render the arena blocks selected by the server-side Builder.
            for (BlockView block : gameState.getBlocks().values()) {
                if (block.isDestructible()) {
                    blockVisual.drawDestructible(g2, block.getX(), block.getY());
                } else {
                    blockVisual.drawIndestructible(g2, block.getX(), block.getY());
                }
            }

            synchronized (gameState.getBombs()) {
                for (Bomb bomb : gameState.getBombs()) {
                    bombVisual.draw(g2, bomb);
                }
            }

            synchronized (gameState.getExplosions()) {
                for (Explosion explosion : gameState.getExplosions()) {
                    explosionVisual.draw(g2, explosion);
                }
            }


            for (EnemyView enemy : gameState.getEnemies().values()) {
                int x = enemy.getX();
                int y = enemy.getY();

                g2.setColor(new Color(180, 65, 210));
                g2.fillOval(x, y, 30, 30);

                g2.setColor(Color.DARK_GRAY);
                g2.setFont(new Font(Font.SANS_SERIF, Font.PLAIN, 11));
                g2.drawString("HP " + enemy.getHealth(), x, Math.max(55, y - 4));
            }

            // Both players use the same decorator chain, but distinct player slots.
            for (Map.Entry<String, Point> entry
                    : gameState.getOtherPlayers().entrySet()) {
                Point position = entry.getValue();
                int slot = gameState.getOtherPlayerSlot(entry.getKey());
                playerVisual.draw(g2, position.x, position.y, slot);
            }

            playerVisual.draw(g2,
                    gameState.getPlayerX(),
                    gameState.getPlayerY(),
                    gameState.getLocalPlayerSlot());

            // Health HUD.
            int health = Math.max(
                    0, Math.min(3, gameState.getPlayerHealth()));
            int maxHealth = 3;

            g2.setColor(new Color(0, 0, 0, 210));
            g2.fillRoundRect(8, 6, 165, 43, 12, 12);

            g2.setFont(new Font(
                    Font.SANS_SERIF, Font.BOLD, 15));
            g2.setColor(Color.WHITE);
            g2.drawString("HEALTH", 18, 23);

            int barX = 82;
            int barY = 14;
            int barWidth = 78;
            int barHeight = 12;

            g2.setColor(Color.GRAY);
            g2.fillRoundRect(
                    barX, barY, barWidth, barHeight, 6, 6);

            int filledWidth = barWidth * health / maxHealth;

            if (health == 3) {
                g2.setColor(new Color(50, 220, 100));
            } else if (health == 2) {
                g2.setColor(new Color(255, 190, 40));
            } else {
                g2.setColor(Color.RED);
            }

            if (filledWidth > 0) {
                g2.fillRoundRect(
                        barX, barY, filledWidth, barHeight, 6, 6);
            }

            g2.setColor(Color.WHITE);
            g2.setFont(new Font(
                    Font.SANS_SERIF, Font.BOLD, 12));
            g2.drawString(health + " / " + maxHealth, 82, 41);

            g2.setFont(new Font(Font.SANS_SERIF, Font.BOLD, 12));
            g2.setColor(neonTheme ? new Color(255, 230, 100) : Color.WHITE);
            g2.drawString("Arena: " + gameState.getArenaDifficulty()
                    + "   Theme: " + (neonTheme ? "Neon" : "Standard"), 210, 24);

            // Non-overlapping HUD: keep visitor results and Memento feedback visible
            // without drawing over the lower rows of the arena.
            g2.setColor(new Color(17, 22, 32));
            g2.fillRect(0, gameState.getArenaHeight() * 60, getWidth(), 70);
            g2.setFont(new Font(Font.SANS_SERIF, Font.PLAIN, 11));
            g2.setColor(new Color(170, 197, 226));
            g2.drawString("F6 Stats  |  F7 Save  |  F8 Restore  |  F9 Validate  |  F10 Remove 1 wall (local)",
                    12, 558);
            g2.setColor(Color.WHITE);
            drawFittedHudLine(g2, gameState.getArenaStatisticsMessage(), 581);
            g2.setColor(new Color(236, 205, 132));
            drawFittedHudLine(g2, gameState.getArenaDiagnosticMessage(), 599);

            // A visible connection indicator makes startup failures easier to diagnose.
            if (!networkManager.isConnected()) {
                g2.setFont(new Font(Font.SANS_SERIF, Font.BOLD, 12));
                g2.setColor(new Color(40, 40, 40, 225));
                g2.fillRoundRect(112, getHeight() / 2 - 22,
                        getWidth() - 224, 44, 12, 12);
                g2.setColor(Color.WHITE);
                String status = networkManager.getConnectionStatus();
                FontMetrics metrics = g2.getFontMetrics();
                g2.drawString(status, (getWidth() - metrics.stringWidth(status)) / 2,
                        getHeight() / 2 + 5);
            } else if (!"InProgress".equals(gameState.getRoundState())) {
                String status = switch (gameState.getRoundState()) {
                    case "Starting" -> "Starting match...";
                    case "Finished" -> "Match finished";
                    default -> "Waiting for second player...";
                };
                g2.setFont(new Font(Font.SANS_SERIF, Font.BOLD, 16));
                g2.setColor(new Color(40, 40, 40, 225));
                g2.fillRoundRect(112, getHeight() / 2 - 26,
                        getWidth() - 224, 52, 12, 12);
                g2.setColor(Color.WHITE);
                FontMetrics metrics = g2.getFontMetrics();
                g2.drawString(status, (getWidth() - metrics.stringWidth(status)) / 2,
                        getHeight() / 2 + 5);
            }

        } finally {
            g2.dispose();
        }
    }
    private void drawFittedHudLine(Graphics2D g, String message, int baseline) {
        if (message == null || message.isBlank()) return;
        FontMetrics metrics = g.getFontMetrics();
        int maxWidth = getWidth() - 24;
        String visible = message;
        while (visible.length() > 4 && metrics.stringWidth(visible) > maxWidth)
            visible = visible.substring(0, visible.length() - 4) + "...";
        g.drawString(visible, 12, baseline);
    }

}
