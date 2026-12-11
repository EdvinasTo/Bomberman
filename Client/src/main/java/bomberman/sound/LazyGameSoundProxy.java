package bomberman.sound;

import javax.sound.sampled.LineUnavailableException;
import javax.sound.sampled.UnsupportedAudioFileException;
import java.io.IOException;
import java.util.Objects;

public final class LazyGameSoundProxy implements IGameSound {
    private final String soundUrl;
    private ClipSoundAdapter realSound;
    private boolean closed;

    public LazyGameSoundProxy(String soundUrl) {
        this.soundUrl = Objects.requireNonNull(soundUrl, "soundUrl");
    }

    @Override
    public synchronized void play() {
        if (closed) {
            return;
        }
        if (realSound == null) {
            realSound = openRealSound();
        }
        if (realSound != null) {
            realSound.play();
        }
    }

    @Override
    public synchronized void close() {
        if (!closed) {
            closed = true;
            if (realSound != null) {
                realSound.close();
                realSound = null;
            }
        }
    }

    private ClipSoundAdapter openRealSound() {
        try {
            return ClipSoundAdapter.load(soundUrl);
        } catch (IOException | UnsupportedAudioFileException | LineUnavailableException
                 | IllegalArgumentException | SecurityException e) {
            closed = true;
            System.err.println("Sound disabled for " + GameEvent.EXPLOSION + ": " + e.getMessage());
            return null;
        }
    }
}
