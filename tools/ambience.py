"""Rebuild the original stereo ambience with Python and NumPy."""
import wave
from pathlib import Path

import numpy as np

RATE = 32000
N = RATE * 30
F = np.fft.rfftfreq(N, 1 / RATE)
rng = np.random.default_rng(21690)
uniform = rng.uniform


def rms(x):
    return np.sqrt(np.mean(x ** 2))


def filter_loop(x, low, high, slope):
    # Circular filtering keeps the tail of every sound across the loop point.
    h = (F / (low + 1e-8)) ** 4
    gain = np.sqrt(h / (1 + h) / (1 + (F / high) ** (2 * slope)))
    return np.fft.irfft(np.fft.rfft(x, axis=0) * gain.reshape((-1,) + (1,) * (x.ndim - 1)), axis=0)


def noise(low, high, slope=1):
    y = filter_loop(rng.normal(size=N), low, high, slope)
    return y / rms(y)


def breeze(rate):
    return np.tanh(noise(.03, rate, 2))[:, None]


def bed(low, high, slope, spread):
    return (np.sqrt(1 - spread**2) * noise(low, high, slope)[:, None]
            + spread * np.column_stack([noise(low, high, slope) for _ in range(2)]))


def add(x, start, pan, sound):
    idx = np.arange(len(sound)) + start
    x[idx % N] += sound[:, None] * np.sqrt([1 - pan, 1 + pan])


def rain():
    gust = breeze(.24)
    x = bed(100, 550, 1.4, .57) * (.66 + .11 * gust)
    x += bed(800, 3900, 1.1, .84) * (.49 + .08 * gust + .04 * breeze(1.3))
    # Wet leaves, near splashes and occasional bubbles on a puddle.
    hits = np.zeros_like(x)
    for _ in range(8600):
        i = rng.integers(N)
        pan = uniform(-.94, .94)
        size = uniform() ** 3
        decay = uniform(.002, .008) * (1 + size)
        t = np.arange(int(7 * decay * RATE)) / RATE
        env = (1 - np.exp(-t / .00036)) * np.exp(-t / decay)
        f = uniform(1200, 4900) / (1 + 1.8 * size)
        water = np.sin(2 * np.pi * f * t * (1 + uniform(.02, .15) * t / decay))
        splash = rng.normal(size=len(t)) + water * uniform(.15, 1.15)
        amp = (.24 + size * uniform(.4, 1.8)) * (1 + .21 * gust[i, 0])
        add(hits, i, pan, splash * env * amp)
        if size > .8:
            add(hits, i + rng.integers(140, 760), pan, splash[::-1] * env * amp * .32)
    return x + filter_loop(hits, 350, 5400, 2)


def fire():
    draft = breeze(.39)
    x = bed(48, 170, 1.8, .36) * (.75 + .2 * draft + .13 * breeze(2.6))
    x += bed(170, 610, 1.7, .56) * (.43 + .13 * draft + .11 * breeze(4.5))
    x += bed(950, 3400, 1.2, .75) * (.115 + .05 * draft + .03 * breeze(1.5))
    embers = np.zeros_like(x)
    # A splitting log creates clusters of progressively smaller crackles.
    for _ in range(700):
        i = rng.integers(N)
        pan = uniform(-.86, .86)
        size = uniform() ** 4
        amp = (.16 + 2.45 * size) * uniform(.55, 1.2)
        for _ in range(1 + rng.poisson(2 + size * 4)):
            decay = uniform(.0012, .0045) * (1 + size)
            t = np.arange(int(8 * decay * RATE)) / RATE
            f = uniform(540, 1900) / (1 + size * 2.4)
            snap = rng.normal(size=len(t)) * np.exp(-2 * t / decay)
            snap += .86 * np.sin(2 * np.pi * f * t) * np.exp(-t / decay)
            snap += .22 * rng.normal(size=len(t)) * np.exp(-.4 * t / decay)
            add(embers, i, pan, amp * snap)
            i += int(RATE * rng.exponential(.029))
            amp *= uniform(.43, .96)
    return x + filter_loop(embers, 135, 4800, 2)


def save(name, x):
    x = filter_loop(x, 38, 8000, 5)
    # Approximate K weighting to balance bass-heavy fire against rain.
    weight = F**2 / (F**2 + 38**2) * np.sqrt(1 + 1.51 * F**4 / (F**4 + 1600**4))
    def level(y):
        return 20 * np.log10(rms(np.fft.irfft(np.fft.rfft(y, axis=0) * weight[:, None], axis=0)))
    def limit(gain):
        return .72 * np.tanh(gain * x / .72)
    gain = 10 ** ((-24 - level(x)) / 20)
    gain *= 10 ** ((-24 - level(limit(gain))) / 20)
    pcm = np.rint(limit(gain) * 32767).astype('<i2')
    path = Path(__file__).resolve().parents[1] / 'assets' / (name + '.wav')
    with wave.open(str(path), 'wb') as out:
        out.setparams((2, 2, RATE, N, 'NONE', ''))
        out.writeframes(pcm.tobytes())
    with wave.open(str(path)) as src:
        y = np.frombuffer(src.readframes(N), '<i2').reshape(N, 2) / 32768
    db = lambda v: round(float(20 * np.log10(v)), 2)
    print(name, 'peak', db(abs(y).max()), 'RMS', db(rms(y)), 'weighted', round(level(y), 2),
          'seam delta / RMS delta', round(float(rms(y[0] - y[-1]) / rms(np.diff(y, axis=0))), 2))


if __name__ == '__main__':
    save('rain', rain())
    save('fire', fire())
