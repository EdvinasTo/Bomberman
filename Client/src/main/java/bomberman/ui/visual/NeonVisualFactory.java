package bomberman.ui.visual;

public final class NeonVisualFactory implements IVisualFactory {
    private final TileAppearanceFactory tileAppearanceFactory;

    public NeonVisualFactory(TileAppearanceFactory tileAppearanceFactory) {
        this.tileAppearanceFactory = tileAppearanceFactory;
    }

    @Override public PlayerVisual createPlayerVisual() { return new NeonPlayerVisual(); }
    @Override public BombVisual createBombVisual() { return new NeonBombVisual(); }

    @Override
    public BlockVisual createBlockVisual() {
        return new NeonBlockVisual(
                tileAppearanceFactory.get(TileTheme.NEON, TileKind.FLOOR),
                tileAppearanceFactory.get(TileTheme.NEON, TileKind.WALL),
                tileAppearanceFactory.get(TileTheme.NEON, TileKind.CRATE));
    }

    @Override public ExplosionVisual createExplosionVisual() { return new NeonExplosionVisual(); }
}
