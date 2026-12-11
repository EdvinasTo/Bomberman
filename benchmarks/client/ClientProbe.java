import bomberman.Main;
import bomberman.model.GameState;
import bomberman.network.NetworkManager;
import bomberman.ui.GamePanel;
import java.awt.Component;
import java.awt.Container;
import java.awt.Window;
import java.awt.event.ActionEvent;
import java.lang.management.ManagementFactory;
import java.lang.reflect.Field;
import javax.swing.JButton;
import javax.swing.JComboBox;
import javax.swing.JFrame;
import javax.swing.RepaintManager;
import javax.swing.Timer;

public class ClientProbe {
    private static final long IDLE_END_NANOS = 20_000_000_000L;
    private static final long ACTIVE_MILLIS = 20_000L;

    private final String arena;
    private JFrame frame;
    private GamePanel panel;
    private GameState state;
    private NetworkManager network;
    private long playAt;
    private long joinedAt;
    private long activeAt;
    private long lastHeap;
    private String key;
    private int lastX;
    private int lastY;
    private int moved;
    private boolean bombPressed;
    private boolean bombObserved;
    private boolean explosionObserved;
    private boolean finished;

    private ClientProbe(String arena) {
        this.arena = arena;
    }

    public static void main(String[] args) {
        if (args.length != 1 || !(args[0].equals("Easy") || args[0].equals("Hard"))) {
            throw new IllegalArgumentException("Expected one arena argument: Easy or Hard");
        }
        ClientProbe probe = new ClientProbe(args[0]);
        probe.emit("process", Long.toString(ProcessHandle.current().pid()));
        RepaintManager.setCurrentManager(new RepaintManager() {
            @Override
            public void paintDirtyRegions() {
                boolean arenaPaint = probe.joinedAt == 0 && probe.network != null
                        && probe.network.isConnected() && !probe.state.getBlocks().isEmpty()
                        && !getDirtyRegion(probe.panel).isEmpty();
                super.paintDirtyRegions();
                if (probe.frame == null) {
                    for (Window window : Window.getWindows()) {
                        if (window instanceof JFrame candidate && candidate.isShowing()
                                && findPlay(candidate) != null) {
                            probe.frame = candidate;
                            probe.emit("menu", "");
                            break;
                        }
                    }
                } else if (arenaPaint) {
                    probe.markJoined();
                }
            }
        });
        Main.main(new String[0]);
        new Timer(25, event -> {
            try {
                probe.tick();
            } catch (Exception error) {
                error.printStackTrace();
                System.exit(2);
            }
        }).start();
    }

    private static JButton findPlay(Container container) {
        for (Component component : container.getComponents()) {
            if (component instanceof JButton button && "Play".equals(button.getText())) {
                return button;
            }
            if (component instanceof Container child) {
                JButton result = findPlay(child);
                if (result != null) return result;
            }
        }
        return null;
    }

    private static JComboBox<?> findArenaSelector(Container container) {
        for (Component component : container.getComponents()) {
            if (component instanceof JComboBox<?> selector) return selector;
            if (component instanceof Container child) {
                JComboBox<?> result = findArenaSelector(child);
                if (result != null) return result;
            }
        }
        return null;
    }

    private static Object field(GamePanel panel, String name) throws ReflectiveOperationException {
        Field field = GamePanel.class.getDeclaredField(name);
        field.setAccessible(true);
        return field.get(panel);
    }

    private void markJoined() {
        joinedAt = System.nanoTime();
        emit("joined", "arena=" + state.getArenaDifficulty());
    }

    private void tick() throws Exception {
        if (frame == null || finished) return;
        if (playAt == 0) {
            JButton play = findPlay(frame);
            JComboBox<?> selector = findArenaSelector(frame);
            if (selector == null) throw new IllegalStateException("Arena chooser is missing");
            selector.setSelectedItem(arena);
            playAt = System.nanoTime();
            emit("play", "");
            play.doClick(0);
            panel = (GamePanel) frame.getContentPane();
            state = (GameState) field(panel, "gameState");
            network = (NetworkManager) field(panel, "networkManager");
            return;
        }
        long now = System.nanoTime();
        if (joinedAt == 0) {
            if (now - playAt > 10_000_000_000L) throw new IllegalStateException(network.getConnectionStatus());
            return;
        }
        if (!network.isConnected() || frame.getContentPane() != panel) {
            throw new IllegalStateException("Round ended during the measurement");
        }
        if (!arena.equals(state.getArenaDifficulty())) {
            throw new IllegalStateException("Expected " + arena + " arena, got " + state.getArenaDifficulty());
        }
        if (now - lastHeap >= 1_000_000_000L) {
            lastHeap = now;
            long heap = ManagementFactory.getMemoryMXBean().getHeapMemoryUsage().getUsed();
            emit("heap", heap + " " + state.getPlayerHealth() + " " + state.getEnemies().size());
        }
        if (now - joinedAt < IDLE_END_NANOS) return;
        if (activeAt == 0) {
            if (!frame.isFocused()) throw new IllegalStateException("The game window is not focused");
            activeAt = now;
            lastX = state.getPlayerX();
            lastY = state.getPlayerY();
            emit("active", "");
        }
        long elapsed = (now - activeAt) / 1_000_000;
        int x = state.getPlayerX();
        int y = state.getPlayerY();
        if (x != lastX || y != lastY) {
            moved++;
            lastX = x;
            lastY = y;
        }
        if (!state.getBombs().isEmpty()) bombObserved = true;
        if (!state.getExplosions().isEmpty()) explosionObserved = true;
        if (elapsed >= ACTIVE_MILLIS) {
            setKey(null);
            if (moved < 25 || !bombObserved || !explosionObserved) {
                throw new IllegalStateException("Incomplete workload: changes=" + moved
                        + " bomb=" + bombObserved + " explosion=" + explosionObserved);
            }
            emit("done", "changes=" + moved + " bomb=" + bombObserved
                    + " explosion=" + explosionObserved + " health=" + state.getPlayerHealth());
            finished = true;
            frame.dispatchEvent(new java.awt.event.WindowEvent(frame, java.awt.event.WindowEvent.WINDOW_CLOSING));
        } else {
            if (!frame.isFocused()) {
                setKey(null);
                throw new IllegalStateException("The game window lost focus");
            }
            if (!bombPressed && elapsed >= 8_000) {
                bombPressed = true;
                invokeAction("DROP_BOMB");
            }
            String direction = (elapsed / 400 % 2 == 0) ? "RIGHT" : "LEFT";
            setKey(direction);
        }
    }

    private void setKey(String next) {
        if (java.util.Objects.equals(key, next)) return;
        if (key != null) invokeAction(key + "_RELEASED");
        key = next;
        if (key != null) invokeAction(key + "_PRESSED");
    }

    private void invokeAction(String action) {
        panel.getActionMap().get(action).actionPerformed(
                new ActionEvent(panel, ActionEvent.ACTION_PERFORMED, action));
    }

    private void emit(String event, String details) {
        System.out.println(System.currentTimeMillis() + "," + event + "," + details);
    }
}
