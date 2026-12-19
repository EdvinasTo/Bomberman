package bomberman;

import bomberman.model.GameState;
import bomberman.network.NetworkManager;
import bomberman.ui.GamePanel;
import bomberman.sound.ClientSoundEvents;

import javax.swing.*;
import java.awt.BorderLayout;
import java.awt.Dimension;
import java.awt.Font;
import java.awt.event.WindowAdapter;
import java.awt.event.WindowEvent;
import java.util.List;
import java.util.Map;

public class Main {
    public static void main(String[] args) {
        SwingUtilities.invokeLater(() -> {
            JFrame frame = new JFrame("Bomberman Prototipas");
            frame.setDefaultCloseOperation(JFrame.DO_NOTHING_ON_CLOSE);

            JPanel menu = new JPanel(new BorderLayout());
            menu.setPreferredSize(new Dimension(660, 540));
            JPanel controls = new JPanel();
            controls.setLayout(new BoxLayout(controls, BoxLayout.Y_AXIS));
            controls.setBorder(BorderFactory.createEmptyBorder(128, 24, 24, 24));
            JLabel title = new JLabel("Bomberman");
            title.setFont(title.getFont().deriveFont(Font.BOLD, 32f));
            title.setAlignmentX(0.5f);
            JComboBox<String> arena = new JComboBox<>(new String[]{"Easy", "Hard"});
            arena.setMaximumSize(new Dimension(180, 32));
            JLabel arenaLabel = new JLabel("Arena choice");
            arenaLabel.setLabelFor(arena);
            arenaLabel.setAlignmentX(0.5f);
            JLabel arenaNote = new JLabel("The first player chooses the arena for both players.");
            arenaNote.setAlignmentX(0.5f);
            JButton play = new JButton("Play");
            play.setAlignmentX(0.5f);
            JLabel status = new JLabel(" ");
            status.setAlignmentX(0.5f);
            controls.add(title);
            controls.add(Box.createVerticalStrut(24));
            controls.add(arenaLabel);
            controls.add(arena);
            controls.add(Box.createVerticalStrut(8));
            controls.add(arenaNote);
            controls.add(Box.createVerticalStrut(20));
            controls.add(play);
            controls.add(Box.createVerticalStrut(12));
            controls.add(status);
            menu.add(controls, BorderLayout.CENTER);

            NetworkManager[] session = new NetworkManager[1];
            Runnable returnToMenu = () -> {
                if (session[0] != null) session[0].disconnect();
                session[0] = null;
                showScreen(frame, menu, play);
            };
            play.addActionListener(event -> {
                status.setText(" ");
                GameState gameState = new GameState();
                GamePanel[] panel = new GamePanel[1];
                NetworkManager network = new NetworkManager(gameState, () -> {
                    if (!frame.isDisplayable() || frame.getContentPane() != panel[0]) return;

                    if (!gameState.getMatchResults().isEmpty()) {
                        showResults(frame, gameState, returnToMenu);
                    } else if (session[0].hasConnectionEnded()) {
                        status.setText(session[0].getConnectionStatus());
                        returnToMenu.run();
                    } else {
                        panel[0].repaint();
                    }
                }, ClientSoundEvents.createDefault());
                session[0] = network;
                panel[0] = new GamePanel(gameState, network);
                showScreen(frame, panel[0], null);
                panel[0].requestFocusInWindow();
                network.connect((String) arena.getSelectedItem());
            });

            returnToMenu.run();
            frame.pack();
            frame.setResizable(false);
            frame.setLocationRelativeTo(null);

            frame.addWindowListener(new WindowAdapter() {
                @Override
                public void windowClosing(WindowEvent e) {
                    NetworkManager network = session[0];
                    frame.dispose();
                    new Thread(() -> {
                        if (network != null) network.disconnect();
                        System.exit(0);
                    }, "signalr-close").start();
                }
            });

            frame.setVisible(true);
        });
    }

    private static void showResults(JFrame frame, GameState state, Runnable returnToMenu) {
        List<Map<String, Integer>> results = state.getMatchResults();
        int localSlot = state.getLocalPlayerSlot();
        int winner = state.getWinningPlayerSlot();
        int localRow = 0;
        Object[][] rows = new Object[results.size()][];
        for (int i = 0; i < results.size(); i++) {
            Map<String, Integer> row = results.get(i);
            int slot = row.get("slot");
            boolean local = slot == localSlot;
            if (local) localRow = i;
            rows[i] = new Object[]{"Player " + slot + (local ? " (You)" : ""),
                    row.get("health"), row.get("blocks"), row.get("enemies"),
                    row.get("opponents"), row.get("points")};
        }
        JTable table = new JTable(rows, new String[]{
                "Player", "Health", "Blocks destroyed", "Enemies defeated", "Opponents defeated", "Points"
        });
        int[] widths = {90, 55, 105, 105, 125, 55};
        for (int i = 0; i < widths.length; i++) {
            table.getColumnModel().getColumn(i).setPreferredWidth(widths[i]);
        }
        table.setRowHeight(28);
        table.setEnabled(false);
        table.setRowSelectionInterval(localRow, localRow);
        table.getTableHeader().setReorderingAllowed(false);

        String outcome = winner == localSlot ? "You won"
                : winner == 0 && results.size() > 1 ? "Draw" : "You lost";
        JLabel title = new JLabel("Match Results");
        title.setFont(title.getFont().deriveFont(Font.BOLD, 28f));
        JLabel summary = new JLabel(outcome + "  |  " + state.getArenaDifficulty()
                + " arena  |  Your points: " + results.get(localRow).get("points"));
        JPanel header = new JPanel(new BorderLayout(0, 10));
        header.add(title, BorderLayout.NORTH);
        header.add(summary, BorderLayout.SOUTH);

        JPanel resultsPanel = new JPanel(new BorderLayout(0, 16));
        resultsPanel.setBorder(BorderFactory.createEmptyBorder(30, 24, 24, 24));
        resultsPanel.add(header, BorderLayout.NORTH);
        resultsPanel.add(new JScrollPane(table), BorderLayout.CENTER);
        JButton back = new JButton("Back to menu");
        back.addActionListener(e -> returnToMenu.run());
        JPanel footer = new JPanel();
        footer.add(back);
        resultsPanel.add(footer, BorderLayout.SOUTH);
        showScreen(frame, resultsPanel, back);
    }

    private static void showScreen(JFrame frame, JPanel panel, JButton defaultButton) {
        frame.setContentPane(panel);
        frame.getRootPane().setDefaultButton(defaultButton);
        frame.pack(); // Recalculate when switching 540px menu to 610px game with HUD.
        frame.validate();
        frame.repaint();
    }
}
