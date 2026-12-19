package bomberman.network;

import bomberman.model.GameState;
import bomberman.sound.ClientSoundEvents;
import bomberman.sound.GameEvent;

import javax.swing.SwingUtilities;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Objects;

/**
 * Bomberman networking without Maven or third-party libraries.
 * Uses Java 17's WebSocket and the SignalR JSON hub protocol implemented in
 * SignalRWebSocket. The C# GameHub API remains unchanged.
 */
public final class NetworkManager {
    private static final String DEFAULT_ENDPOINT = "ws://localhost:5000/game";

    private final GameState gameState;
    private final Runnable onStateUpdated;
    private final ClientSoundEvents soundEvents;
    private final String endpoint;
    private volatile SignalRWebSocket hub;
    private volatile boolean ready;
    private volatile boolean joined;
    private volatile String connectionStatus = "Connecting to server...";
    private volatile boolean connectionEnded;
    private volatile boolean closing;
    private volatile boolean waitingForPosition;
    private volatile boolean monitorArenaStatistics;

    public NetworkManager(GameState gameState, Runnable onStateUpdated,
                          ClientSoundEvents soundEvents) {
        this(gameState, onStateUpdated, soundEvents,
                System.getProperty("bomberman.server", DEFAULT_ENDPOINT));
    }

    public NetworkManager(GameState gameState, Runnable onStateUpdated,
                          ClientSoundEvents soundEvents, String endpoint) {
        this.gameState = Objects.requireNonNull(gameState, "gameState");
        this.onStateUpdated = onStateUpdated;
        this.soundEvents = Objects.requireNonNull(soundEvents, "soundEvents");
        this.endpoint = Objects.requireNonNull(endpoint, "endpoint");
    }

    private static int integer(List<?> args, int index) {
        Object result = args.get(index);
        if (!(result instanceof Number value)) {
            throw new IllegalArgumentException("Expected integer SignalR argument at index " + index);
        }
        return value.intValue();
    }

    private static String string(List<Object> args, int index) {
        Object result = args.get(index);
        if (!(result instanceof String text)) {
            throw new IllegalArgumentException("Expected text SignalR argument at index " + index);
        }
        return text;
    }

    private void onServerInvocation(String target, List<Object> args) {
        switch (target) {
            case "RoundState" -> {
                gameState.setRoundState(string(args, 0));
                waitingForPosition = false;
            }
            case "ArenaSnapshot" -> {
                gameState.applyArenaSnapshot(string(args, 0), integer(args, 1),
                        integer(args, 2), string(args, 3));
                refreshArenaStatisticsIfEnabled();
            }
            case "ArenaStatistics" -> gameState.setArenaStatisticsMessage(
                    "Visitor: floor=" + integer(args, 0) + "  breakable=" + integer(args, 1)
                    + "  solid=" + integer(args, 2) + "  groups=" + integer(args, 3)
                    + "  total=" + integer(args, 4));
            case "ArenaDiagnostics" -> {
                String message = string(args, 0);
                gameState.setArenaDiagnosticMessage(message);
                System.out.println("[Bomberman arena] " + message);
            }
            case "PlayerSlot" -> gameState.setLocalPlayerSlot(integer(args, 0));
            case "GameFull" -> endConnection(args.isEmpty()
                    ? "This game already has two players." : string(args, 0));
            case "Position" -> {
                gameState.setPlayerPosition(integer(args, 0), integer(args, 1));
                waitingForPosition = false;
            }
            case "PlayerHealth" -> {
                gameState.setPlayerHealth(integer(args, 0));
                joined = true;
            }
            case "OtherPlayerSpawned" -> {
                String id = string(args, 0);
                gameState.updateOtherPlayer(id, integer(args, 1), integer(args, 2));
                gameState.setOtherPlayerSlot(id, integer(args, 3));
            }
            case "OtherPlayerPosition" -> gameState.updateOtherPlayer(
                    string(args, 0), integer(args, 1), integer(args, 2));
            case "PlayerLeft" -> gameState.removeOtherPlayer(string(args, 0));
            case "PlayerDied" -> soundEvents.onGameEvent(GameEvent.PLAYER_DIED);
            case "MatchResults" -> {
                gameState.setMatchResults(integer(args, 0), readResultRows(args.get(1)));
                ready = false;
                hub.close();
            }
            case "BombPlaced" -> {
                gameState.addBomb(integer(args, 1), integer(args, 2), 60, string(args, 0));
                soundEvents.onGameEvent(GameEvent.BOMB_PLACED);
            }
            case "BombRemoved" ->
                    gameState.removeBomb(integer(args, 1), integer(args, 2), string(args, 0));
            case "Exploded" -> {
                int[][] cells = readBlastCells(args.get(4));
                String ownerId = string(args, 0);
                gameState.removeBomb(integer(args, 1), integer(args, 2), ownerId);
                gameState.addExplosion(ownerId, cells);
                soundEvents.onGameEvent(GameEvent.EXPLOSION);
            }
            case "ExplosionFinished" ->
                    gameState.removeExplosion(string(args, 0));
            case "EnemyPosition" -> gameState.updateEnemyPosition(
                    string(args, 0), integer(args, 1), integer(args, 2));
            case "EnemySpawned" -> gameState.updateEnemy(
                    string(args, 0), integer(args, 1), integer(args, 2), integer(args, 3));
            case "EnemyHealth" -> gameState.updateEnemyHealth(string(args, 0), integer(args, 1));
            case "EnemyRemoved" -> gameState.removeEnemy(string(args, 0));
            case "BlockDestroyed" -> {
                gameState.removeBlock(integer(args, 0), integer(args, 1));
                refreshArenaStatisticsIfEnabled();
            }
            default -> System.out.println("Unknown SignalR event: " + target);
        }
        notifyUI();
    }

    private static int[][] readBlastCells(Object argument) {
        if (!(argument instanceof List<?> cells)) {
            throw new IllegalArgumentException("Expected a list of blast cells");
        }
        int[][] coordinates = new int[cells.size()][2];
        for (int i = 0; i < cells.size(); i++) {
            if (!(cells.get(i) instanceof List<?> cell) || cell.size() != 2) {
                throw new IllegalArgumentException("Expected two blast cell coordinates");
            }
            coordinates[i][0] = integer(cell, 0);
            coordinates[i][1] = integer(cell, 1);
        }
        return coordinates;
    }

    private static List<Map<String, Integer>> readResultRows(Object argument) {
        if (!(argument instanceof List<?> rows) || rows.isEmpty()) {
            throw new IllegalArgumentException("Expected player rows in match results");
        }
        List<Map<String, Integer>> results = new ArrayList<>();
        for (Object row : rows) {
            if (!(row instanceof Map<?, ?> fields)) {
                throw new IllegalArgumentException("Expected a match result for each player");
            }
            Map<String, Integer> result = new HashMap<>();
            for (String column : List.of("slot", "health", "blocks", "enemies", "opponents", "points")) {
                if (!(fields.get(column) instanceof Number value)) {
                    throw new IllegalArgumentException("Missing match result: " + column);
                }
                result.put(column, value.intValue());
            }
            results.add(Map.copyOf(result));
        }
        return results;
    }

    private void notifyUI() {
        if (onStateUpdated != null) SwingUtilities.invokeLater(onStateUpdated);
    }

    public boolean isConnected() {
        return ready && joined && !connectionEnded;
    }

    public boolean hasConnectionEnded() {
        return connectionEnded;
    }

    public String getConnectionStatus() {
        return connectionStatus;
    }

    public void connect() {
        connect(null);
    }

    public void connect(String arenaChoice) {
        String address = arenaChoice == null ? endpoint
                : endpoint + (endpoint.contains("?") ? "&" : "?") + "arena=" + arenaChoice;
        Thread thread = new Thread(() -> {
            if (closing) return;
            try {
                SignalRWebSocket connection = new SignalRWebSocket(
                        address, this::onServerInvocation, this::onDisconnected);
                hub = connection;
                if (closing) {
                    connection.close();
                    return;
                }
                connection.connect();
                synchronized (this) {
                    if (closing || connectionEnded) return;
                    ready = true;
                    connectionStatus = joined ? "Connected" : "Joining match...";
                }
                notifyUI();
            } catch (Exception e) {
                if (closing || connectionEnded) return;
                System.err.println("Bomberman connection failed: " + e.getMessage());
                endConnection("Cannot connect to the server. Check that the server is running.");
            }
        }, "signalr-connect");
        thread.setDaemon(true);
        thread.start();
    }

    private void onDisconnected(String reason) {
        endConnection("Disconnected: " + reason);
    }

    private synchronized void endConnection(String status) {
        if (closing || connectionEnded) return;
        ready = false;
        connectionStatus = status;
        connectionEnded = true;
        notifyUI();
    }

    private boolean canPlay() {
        return isConnected() && "InProgress".equals(gameState.getRoundState()) &&
                gameState.getPlayerHealth() > 0 && gameState.getMatchResults().isEmpty();
    }

    public void sendMove(int targetX, int targetY) {
        SignalRWebSocket connection = hub;
        if (canPlay() && connection != null && !waitingForPosition) {
            waitingForPosition = true;
            connection.send("Move", targetX, targetY);
        }
    }

    public void sendPlaceBomb() {
        SignalRWebSocket connection = hub;
        if (canPlay() && connection != null) connection.send("PlaceBomb");
    }

    public void sendUndo() {
        SignalRWebSocket connection = hub;
        if (canPlay() && connection != null) connection.send("Undo");
    }

    // F6 activates live statistics: refresh automatically after walls or arena change.
    public void inspectArenaStatistics() {
        monitorArenaStatistics = true;
        sendArenaInspection("InspectArenaStatistics");
    }

    public void validateCurrentArena() { sendArenaInspection("ValidateCurrentArena"); }
    public void saveArenaCheckpoint() { sendArenaInspection("SaveArenaCheckpoint"); }
    public void restoreArenaCheckpoint() { sendArenaInspection("RestoreArenaCheckpoint"); }
    public void removeOneDestructibleForInspection() {
        sendArenaInspection("RemoveOneDestructibleForInspection");
    }

    private void sendArenaInspection(String command) {
        SignalRWebSocket connection = hub;
        if (isConnected() && connection != null) connection.send(command);
        else {
            gameState.setArenaDiagnosticMessage("Arena inspection: connect to the server first.");
            notifyUI();
        }
    }

    private void refreshArenaStatisticsIfEnabled() {
        if (!monitorArenaStatistics) return;
        SignalRWebSocket connection = hub;
        if (connection != null && isConnected()) connection.send("InspectArenaStatistics");
    }

    public void disconnect() {
        closing = true;
        ready = false;
        soundEvents.close();
        SignalRWebSocket connection = hub;
        if (connection != null) connection.close();
    }
}
