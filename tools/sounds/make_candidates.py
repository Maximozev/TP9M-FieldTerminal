"""Makes the synthesised sounds for the sound questionnaire. No samples are used.
Run: python make_candidates.py <output folder>   (needs numpy)
Also holds the levelling (finish, save) that the questionnaire's other sounds went through."""
import sys, os, wave
import numpy as np

SR = 48000
rng = np.random.default_rng(11)

# How loud every sound of an event is made, in dB: A-weighted level of its loudest 100 ms.
# Short clicks and long rustles then compare fairly. Peaks stay under PEAK, which leaves room for the louder half of the slider.
TARGET = dict(reach=-33, pull=-31, grip=-31, power=-31, unlock=-28, off=-28, pouch=-30, pad=-32, ok=-32, scroll=-38, refused=-29, entry=-26, hands=-33, hum=-46)
PEAK = 10 ** (-4.2 / 20)

def t(sec): return np.arange(int(round(SR * sec))) / SR
def noise(sec): return rng.standard_normal(len(t(sec)))
def mix(total, *parts):
    a = np.zeros(int(round(SR * total)))
    for at, s in parts:
        i = int(at * SR); n = min(len(s), len(a) - i); a[i:i + n] += s[:n]
    return a
def band(x, lo, hi, order=6):
    f = np.fft.rfftfreq(len(x), 1 / SR)
    return np.fft.irfft(np.fft.rfft(x) / np.sqrt(1 + (lo / np.maximum(f, 1)) ** order) / np.sqrt(1 + (f / hi) ** order), len(x))
def curve(sec, *points):
    """Straight lines through (time, level), slightly rounded."""
    at, v = zip(*points); e = np.interp(t(sec), at, v); k = int(.006 * SR); return np.convolve(e, np.hanning(k) / np.hanning(k).sum(), "same")

def loudness(x):
    f = np.maximum(np.fft.rfftfreq(max(len(x), 9600), 1 / SR), 1) ** 2
    a = 1.2589 * (12194 ** 2 * f ** 2) / ((f + 20.6 ** 2) * np.sqrt((f + 107.7 ** 2) * (f + 737.9 ** 2)) * (f + 12194 ** 2))
    n = max(len(x), 9600); y = np.fft.irfft(np.fft.rfft(x, n) * a, n); c = np.cumsum(np.r_[0, y * y]); w = 4800
    return 10 * np.log10((c[w:] - c[:-w]).max() / w + 1e-15)
def fades(x, a=.002, b=.012):
    x = x - x.mean(); i, j = min(int(a * SR), len(x) // 4), min(int(b * SR), len(x) // 3)
    x[:i] *= np.linspace(0, 1, i); x[-j:] *= np.linspace(1, 0, j) ** 1.5; return x
def finish(x, event):
    """Levels a sound for its event. Returns it with the plain gain used and how far (dB) it stays below the event's level."""
    gain = 10 ** ((TARGET[event] - loudness(x)) / 20); gain = min(gain, PEAK / np.abs(x).max()); y = x * gain
    return y, gain, TARGET[event] - loudness(y)
def save(path, x):
    with wave.open(path, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(np.round(np.clip(x, -1, 1) * 32767).astype("<i2").tobytes())

# --- building blocks
def cloth(sec, points, lo=350, hi=3200, grain=70):
    """Fabric: soft noise broken up by the weave catching."""
    n = len(t(sec)); g = np.interp(np.arange(n), np.linspace(0, n, max(4, int(sec * grain))), rng.random(max(4, int(sec * grain))) ** 1.7)
    return (band(noise(sec), lo, hi, 4) * (.25 + 1.4 * g) + .5 * band(noise(sec), 120, 420)) * curve(sec, *points)
def velcro(sec, rate=520, lo=1300, hi=6500):
    """Hook tape coming apart: hundreds of tiny snaps, uneven in time and strength."""
    n = len(t(sec)); p = np.zeros(n); k = int(sec * rate); at = np.sort(rng.random(k) ** .85 * n * .99).astype(int); p[at] = rng.lognormal(0, .7, k) * rng.choice((-1, 1), k)
    d = t(.004); p = np.convolve(p, np.exp(-900 * d) * np.sin(2 * np.pi * 2600 * d + .4), "full")[:n]
    return band(p, lo, hi, 4) * curve(sec, (0, 0), (.015, 1), (sec * .7, .8), (sec, 0))
def thud(f, k, sec=.12, grit=.3): x = t(sec); return .45 * np.sin(2 * np.pi * (f + .5 * f * np.exp(-110 * x)) * x) * np.exp(-1.3 * k * x) + 2.6 * grit * band(noise(sec), f, f * 6, 4) * np.exp(-1.2 * k * x)
def tick(modes, snap=.7, lo=900, hi=5000, sec=.07, k=900):
    """A small hard part meeting another: a snap and the few tones the part rings with (Hz, level, decay)."""
    x = t(sec); return snap * band(noise(sec), lo, hi) * np.exp(-k * x) + sum(g * np.sin(2 * np.pi * f * x + i) * np.exp(-d * x) for i, (f, g, d) in enumerate(modes))
def tone(f, sec, decay=0., attack=.005, release=.03):
    x = t(sec); s = np.sin(2 * np.pi * f * x) + .4 * np.sin(2 * np.pi * f * 1.005 * x) + .14 * np.sin(2 * np.pi * 2.01 * f * x)
    return s * np.clip(x / attack, 0, 1) * np.clip((sec - x) / release, 0, 1) * np.exp(-decay * x)
def glide(f0, f1, sec, bend=2.): x = t(sec); return np.sin(2 * np.pi * np.cumsum(f1 + (f0 - f1) * (1 - x / sec) ** bend) / SR)
def speaker(s, lo=220, hi=2600):
    """A small speaker behind a grille in a hard case."""
    s = band(s, lo, hi); e = np.zeros(len(s))
    for d, g in ((.0015, .25), (.0041, .18), (.0088, .10)): k = int(d * SR); e[k:] += g * s[:-k]
    return np.tanh(1.3 * (s + .4 * band(s, 500, 1000) + e))
def loop_noise(sec, lo, hi):
    """Noise that repeats without a seam."""
    return band(noise(sec), lo, hi)
def steady(sec, *parts): x = t(sec); return sum(g * np.sin(2 * np.pi * f * x + i) for i, (f, g) in enumerate(parts))

RUBBER = ((210, .35, 75), (540, .22, 120), (930, .12, 170)); PLASTIC = ((1250, .25, 190), (2100, .16, 260), (640, .3, 130)); STEEL = ((640, .30, 95), (1130, .2, 140), (1790, .12, 200), (3150, .06, 260))

def make():
    C = {}
    C["reach-made-brush"] = cloth(.36, ((0, 0), (.05, .8), (.12, .3), (.20, 1), (.36, 0)))
    C["reach-made-pat"] = mix(.30, (0, cloth(.24, ((0, 0), (.08, .6), (.24, 0)), 250, 1800)), (.12, 1.1 * thud(120, 45, .14, .5)))
    C["pull-made-velcro"] = mix(.58, (0, 1.2 * velcro(.24)), (.20, 1.1 * cloth(.34, ((0, 0), (.10, 1), (.34, 0)), 400, 2600)), (.47, .35 * thud(170, 55, .10)))
    C["pull-made-slide"] = mix(.50, (0, cloth(.44, ((0, 0), (.30, 1), (.36, .8), (.44, 0)), 500, 4200, 45)), (.37, .5 * tick(PLASTIC, .5)), (.37, .5 * thud(150, 45, .12)))
    C["grip-made-gloves"] = mix(.32, (0, .9 * thud(165, 60, .10, .5)), (.005, .25 * tick(PLASTIC, .4)), (.15, 1.0 * thud(140, 55, .12, .5)), (.156, .3 * tick(PLASTIC, .5)))
    C["grip-made-firm"] = mix(.24, (0, .5 * cloth(.10, ((0, 0), (.03, 1), (.10, 0)), 500, 2500)), (.05, 1.2 * thud(150, 42, .16, .4)), (.052, .45 * tick(((880, .3, 120), (1420, .2, 170)), .5)), (.105, .2 * tick(PLASTIC, .6)))
    C["power-made-rubber"] = mix(.20, (0, tick(RUBBER, .55, 500, 2600, .09, 500)), (.095, .35 * tick(RUBBER, .4, 500, 2600, .07, 600)))
    C["power-made-switch"] = mix(.17, (0, .35 * tick(STEEL, .5)), (.028, 1.1 * tick(STEEL, .9, 900, 4600, .12)), (.028, .6 * thud(130, 60, .12)))
    C["unlock-made-two"] = speaker(mix(.27, (0, .5 * tone(622, .07, 4)), (.085, .55 * tone(932, .16, 9))))
    C["unlock-made-one"] = speaker(mix(.16, (0, .6 * tone(880, .14, 14, .003))))
    C["unlock-made-coil"] = mix(.24, (0, .7 * tick(((2300, .25, 300), (3400, .12, 360)), .6, 1500, 6000, .03)), (.01, .13 * glide(700, 2900, .20, .6) * curve(.20, (0, 0), (.05, 1), (.20, 0))), (.01, .10 * band(noise(.2), 400, 2200) * curve(.2, (0, 0), (.02, 1), (.2, 0))))
    C["off-made-two"] = mix(.32, (0, .5 * tick(RUBBER, .5, 500, 2600)), (.05, speaker(mix(.25, (0, .5 * tone(622, .07, 4)), (.085, .5 * tone(415, .15, 9))))))
    C["off-made-coil"] = mix(.34, (0, tick(STEEL, .8)), (.02, .30 * glide(3000, 180, .28, 2.4) * curve(.28, (0, 0), (.01, 1), (.28, 0))), (.17, .35 * tick(RUBBER, .3)))
    C["pouch-made-flap"] = mix(.55, (0, cloth(.27, ((0, 0), (.06, .9), (.20, .7), (.27, 0)), 400, 2600)), (.24, .9 * thud(105, 38, .16, .4)), (.38, .45 * velcro(.12, 700, 900, 3800)), (.385, .5 * thud(130, 60, .1)))
    C["pouch-made-drop"] = mix(.38, (0, cloth(.20, ((0, 0), (.14, 1), (.20, 0)), 500, 3600)), (.16, 1.2 * thud(95, 32, .2, .4)), (.165, .25 * tick(PLASTIC, .5)))
    C["pad-made-rubber"] = mix(.12, (0, tick(((260, .3, 100), (780, .22, 160)), .8, 600, 3000, .06, 700)), (.062, .25 * tick(((310, .6, 110),), .4, 600, 3000, .05, 800)))
    C["pad-made-dry"] = mix(.10, (0, tick(PLASTIC, .9, 1200, 5600, .05, 1000)), (.055, .35 * tick(((1500, .3, 260),), .7, 1500, 6000, .04, 1200)))
    C["ok-made-tap"] = mix(.10, (0, tick(((430, .7, 110), (1080, .25, 170)), .45, 700, 3200, .08, 1000)))
    C["ok-made-blip"] = mix(.12, (0, .8 * tick(PLASTIC, .8, 1200, 5200, .05, 1000)), (.022, .5 * speaker(tone(988, .06, 22, .002, .02))))
    C["scroll-made-wheel"] = tick(((1900, .35, 420), (900, .3, 300)), .8, 1500, 6500, .028, 1500)
    C["scroll-made-blip"] = speaker(np.r_[tone(1175, .022, 40, .001, .008), np.zeros(480)])
    C["refused-made-double"] = speaker(mix(.30, (0, .7 * np.tanh(2 * tone(175, .10, release=.02))), (.155, .7 * np.tanh(2 * tone(175, .12, release=.03)))), 120, 1700)
    C["refused-made-dead"] = mix(.20, (0, .8 * tick(RUBBER, .3, 400, 1600, .09, 400)), (0, .9 * thud(140, 45, .16, .4)), (.10, .5 * thud(130, 50, .09, .4)))
    C["entry-made-radio"] = speaker(mix(.72, (0, .5 * tick(PLASTIC, .8)), (.02, .22 * band(noise(.12), 500, 2400) * curve(.12, (0, 0), (.01, 1), (.12, .2))), (.14, .5 * tone(587, .13, 2)), (.30, .5 * tone(784, .22, 6)), (.56, .14 * band(noise(.1), 500, 2400) * curve(.1, (0, 1), (.1, 0))), (.65, .35 * tick(PLASTIC, .7))))
    C["entry-made-counter"] = mix(.66, *[(a, g * tick(((2600, .3, 500), (1500, .2, 400)), .9, 1500, 7000, .02, 1800)) for a, g in ((0, .7), (.05, .5), (.082, .8), (.17, .6), (.195, .7))], (.27, speaker(.6 * tone(740, .32, 7))))
    C["hands-made-slide"] = mix(.32, (0, .7 * cloth(.26, ((0, 0), (.10, 1), (.26, 0)), 450, 2600)), (.20, .7 * thud(155, 60, .1, .4)), (.203, .22 * tick(PLASTIC, .5)))
    C["hum-made-mains"] = steady(3, (100, 1), (200, .55), (300, .35), (400, .2), (500, .14), (700, .08)) + .25 * loop_noise(3, 200, 900)
    C["hum-made-coil"] = steady(3, (2200, .25), (2201, .2), (120, .5), (240, .3)) + .5 * loop_noise(3, 1200, 4200)
    C["hum-made-air"] = loop_noise(3, 250, 1500) * (1 + .3 * steady(3, (1 / 3, 1), (2 / 3, .5)))
    C["pull-made-lift"] = mix(.46, (0, cloth(.38, ((0, 0), (.22, 1), (.38, 0)), 300, 2400)), (.30, .35 * thud(150, 55, .10)), (.303, .15 * tick(PLASTIC, .5)))
    C["pouch-made-sleeve"] = cloth(.42, ((0, 0), (.10, .9), (.24, .6), (.42, 0)), 280, 2200)
    del C["pull-made-velcro"], C["pouch-made-flap"]                         # nothing is opened or closed. They are still drawn above, so that the noise in all others stays the same
    return C

if __name__ == "__main__":
    out = sys.argv[1]; os.makedirs(out, exist_ok=True)
    for name, x in make().items():
        event = name.split("-")[0]; y, gain, short = finish(x if event == "hum" else fades(x, .0006, .012), event); save(os.path.join(out, name + ".wav"), y)
        print(f"{name:22} {len(y) / SR:.2f} s  {loudness(y):6.1f} dB  peak {np.abs(y).max():.2f}" + (f"  {short:.1f} dB under its event" if short > .5 else ""))
