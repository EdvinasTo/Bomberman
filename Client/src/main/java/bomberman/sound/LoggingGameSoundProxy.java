package bomberman.sound;

import java.util.Objects;

public final class LoggingGameSoundProxy implements IGameSound {
    private final IGameSound delegate;

    public LoggingGameSoundProxy(IGameSound delegate) {
        this.delegate = Objects.requireNonNull(delegate, "delegate");
    }

    @Override
    public void play() {
        System.out.println("Game sound playback requested.");
        delegate.play();
    }

    @Override
    public void close() {
        delegate.close();
    }
}
