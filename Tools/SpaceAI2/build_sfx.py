"""Rebuild only the rocket launch, three explosions and engine loop.

Run with Python 3, NumPy and SciPy. Leave the seven original weapon cues
untouched, including the two weapon clips used for shield and hull hits.
"""
from pathlib import Path
import numpy as np
from scipy import signal
from scipy.io.wavfile import write

RATE = 48000
AUDIO = Path(__file__).resolve().parents[2] / "Assets" / "SpaceAI2" / "Audio"
TAU = np.pi * 2


class Sound:
    def __init__(self, duration, seed):
        self.rng = np.random.default_rng(seed)
        self.t = np.arange(round(duration * RATE)) / RATE
        self.mix = np.zeros_like(self.t)

    def air(self, low, high):
        sos = signal.butter(2, (low, high), btype="bandpass", fs=RATE, output="sos")
        x = signal.sosfilt(sos, self.rng.normal(size=len(self.t)))
        return x / x.std()

    def layer(self, x, gain, decay, start=0, attack=.0008):
        offset = round(start * RATE)
        env = -np.expm1(-self.t / attack) * np.exp(-self.t / decay)
        self.mix[offset:] += (gain * x * env)[:len(self.t) - offset]

    def sweep(self, start, end, fall, gain, decay, delay=0, edge=.08):
        phase = TAU * (end * self.t - (start - end) * fall * np.expm1(-self.t / fall))
        self.layer(np.sin(phase + edge * np.sin(2.07 * phase)), gain, decay, delay)

    def print_clip(self, name, drive=1.35, room=.08):
        dry = np.tanh(self.mix * drive)
        # Diffuse reflections with an off-axis first return.
        if room:
            ir = self.air(170, 5100) * np.exp(-self.t / min(.22, self.t[-1] * .18))
            ir[:int(.017 * RATE)] = 0
            ir /= np.linalg.norm(ir)
            dry += room * signal.oaconvolve(dry, ir)[:len(dry)]
            dry = signal.sosfilt(signal.butter(2, 30, fs=RATE, btype="high", output="sos"), dry)
            dry *= np.minimum(1, (self.t[-1] - self.t) / .04)
        # Set the oversampled peak to -2 dBFS to leave room for resampling.
        peak = np.max(np.abs(signal.resample_poly(dry, 4, 1)))
        y = np.round(dry * (32767 * 10 ** (-2 / 20) / peak)).astype("<i2")
        write(AUDIO / (name + ".wav"), RATE, y)
        print(name, round(self.t[-1], 3), "s   rms", round(20*np.log10(np.std(y)/32768), 2))


def blast(name, seed, size, duration):
    s = Sound(duration, seed)
    s.layer(s.air(500, 9300), .8, .019 * size, attack=.0003)
    s.layer(s.air(170, 2700), .45, .082 * size, .005)
    s.sweep(185, 49/size**.32, .035 * size, .93, .12 * size, .002)
    s.layer(s.air(38, 130), .62, .31 * size, .018, .012)
    s.layer(s.air(90, 490), .32, .23 * size, .03, .014)
    s.layer(s.air(37, 84), .30, .49 * size, .075, .085)
    # Secondary pressure fronts and individual fragments arrive at different delays.
    for i in range(round(4 * size)):
        delay = s.rng.uniform(.045, .43) * size
        gain = .42 * np.exp(-delay / (.25 * size))
        s.layer(s.air(77, 530), gain, .105 * size, delay, .006)
        s.layer(s.air(620, 6700), gain * .63, .024, delay)
    for i in range(round(29 * size)):
        delay = s.rng.exponential(.23) * size + .062
        if delay < duration * .85:
            s.layer(s.air(880, 9100), .14*np.exp(-delay/size), s.rng.uniform(.002, .018), delay)
    s.print_clip(name, 1.85, .24)


def engine():
    s = Sound(4, 240)
    # Whole-cycle partials and circular noise filtering keep the loop continuous.
    phase = TAU * s.t / 4
    warp = .28*np.sin(phase*3) + .11*np.sin(phase*7)
    for n, amp in [(188, .36), (191, .22), (376, .09), (566, .065), (1199, .027), (2412, .009)]:
        s.mix += amp * np.sin(n*phase + warp * (n / 188))
    for lo, hi, gain in [(36, 140, .22), (115, 680, .12), (560, 2200, .044), (2000, 7500, .013)]:
        f = np.fft.rfftfreq(len(s.t), 1 / RATE)
        x = np.fft.rfft(s.rng.normal(size=len(s.t)))
        x *= (1 - np.exp(-(f / lo)**4)) * np.exp(-(f / hi)**2)
        noise = np.fft.irfft(x)
        s.mix += gain * (1 + .08*np.sin(phase*9)) * noise / noise.std()
    s.print_clip("Thruster_1", .93, 0)


def launch():
    s = Sound(1.38, 87)
    s.sweep(490, 57, .012, .87, .044)
    s.layer(s.air(390, 8700), .4, .024)
    s.layer(s.air(70, 650), .55, .187, .057, .028)
    s.layer(s.air(720, 3400), .28, .18, .046, .02)
    s.sweep(220, 1470, .12, .16, .22, .052, .5)
    s.layer(s.air(90, 350), .24, .26, .17, .044)
    s.print_clip("weapon_rocket", 1.78, .15)


if __name__ == "__main__":
    launch()
    blast("Explosion_4", 77, .77, 1.95)
    blast("Explosion_2", 112, 1.31, 3.47)
    blast("Explosion_1", 49, 1.94, 4.68)
    engine()
