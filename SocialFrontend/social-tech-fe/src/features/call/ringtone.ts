/** Plays a soft two-tone ring until the returned function is called. Needs no audio file. */
export function startRingtone() {
    const audio = new AudioContext();
    const ring = () => {
        [440, 554].forEach((frequency, index) => {
            const oscillator = audio.createOscillator();
            const gain = audio.createGain();
            const startAt = audio.currentTime + index * 0.35;
            oscillator.frequency.value = frequency;
            gain.gain.setValueAtTime(0.08, startAt);
            gain.gain.exponentialRampToValueAtTime(0.0001, startAt + 0.3);
            oscillator.connect(gain).connect(audio.destination);
            oscillator.start(startAt);
            oscillator.stop(startAt + 0.3);
        });
    };
    ring();
    const timer = setInterval(ring, 2000);
    return () => {
        clearInterval(timer);
        void audio.close();
    };
}
