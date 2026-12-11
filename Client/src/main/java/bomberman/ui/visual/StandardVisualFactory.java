package bomberman.ui.visual;

public final class StandardVisualFactory implements IVisualFactory {
    private final TileAppearanceFactory tileAppearanceFactory;

    public StandardVisualFactory(TileAppearanceFactory tileAppearanceFactory) {
        this.tileAppearanceFactory = tileAppearanceFactory;
    }

    @Override public PlayerVisual createPlayerVisual() { return new StandardPlayerVisual(); }
    @Override public BombVisual createBombVisual() { return new StandardBombVisual(); }

    @Override
    public BlockVisual createBlockVisual() {
        return new StandardBlockVisual(
                tileAppearanceFactory.get(TileTheme.STANDARD, TileKind.FLOOR),
                tileAppearanceFactory.get(TileTheme.STANDARD, TileKind.WALL),
                tileAppearanceFactory.get(TileTheme.STANDARD, TileKind.CRATE));
    }

    @Override public ExplosionVisual createExplosionVisual() { return new StandardExplosionVisual(); }
}
