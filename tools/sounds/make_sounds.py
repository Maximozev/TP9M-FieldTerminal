"""Makes the PDA's own sounds from scratch (no samples). The belt and pouch sounds come from the game itself.
Run: blender -b --factory-startup -P make_sounds.py -- <output folder>   (Blender is only used for its numpy)"""
import sys, os, wave
import numpy as np

SR = 48000
out = sys.argv[-1]; os.makedirs(out, exist_ok=True)
rng = np.random.default_rng(7)

def t(sec): return np.arange(int(SR * sec)) / SR
def silence(sec): return np.zeros(int(SR * sec))
def place(total, *parts):
    a = silence(total)
    for at, s in parts:
        i = int(at * SR); n = min(len(s), len(a) - i); a[i:i + n] += s[:n]
    return a
def band(x, lo, hi):
    """Smooth band-pass, done on the spectrum."""
    f = np.fft.rfftfreq(len(x), 1 / SR); X = np.fft.rfft(x)
    g = 1 / np.sqrt(1 + (lo / np.maximum(f, 1)) ** 6) / np.sqrt(1 + (f / hi) ** 6)
    return np.fft.irfft(X * g, len(x))

def tone(freq, sec, decay=0.0, attack=.006, release=.03):
    """A dull field-radio tone: two slightly detuned sines with a little breath. One flat pitch, never a tune."""
    x = t(sec); wob = 1 + .0025 * np.sin(2 * np.pi * 5.3 * x)
    s = np.sin(2 * np.pi * np.cumsum(freq * wob) / SR) + .5 * np.sin(2 * np.pi * freq * 1.006 * x) + .16 * np.sin(2 * np.pi * freq * 2.01 * x)
    s += .10 * band(rng.standard_normal(len(x)), freq * .6, freq * 1.8)
    return s * np.clip(x / attack, 0, 1) * np.clip((sec - x) / release, 0, 1) * np.exp(-decay * x)
def clunk(weight=1.0, sec=.13, bright=1.0):
    """A stiff military switch: snap, metal plate, then the body of the case."""
    x = t(sec); n = rng.standard_normal(len(x))
    snap = band(n, 900, 4200) * np.exp(-700 * x)
    plate = sum(g * np.sin(2 * np.pi * f * x + p) * np.exp(-k * x) for f, g, k, p in ((640, .30, 95, 0), (1130, .16, 150, 1), (1790, .08, 220, 2)))
    body = np.sin(2 * np.pi * (92 + 60 * np.exp(-90 * x)) * x) * np.exp(-38 * x) + .5 * band(n, 120, 420) * np.exp(-60 * x)
    return bright * (.9 * snap + plate) + 1.1 * weight * body
def static(sec, lo=350, hi=2300):
    """Receiver noise, uneven, with crackle."""
    x = t(sec); n = band(rng.standard_normal(len(x)), lo, hi); k = max(3, int(sec * 26))
    flutter = .4 + .6 * np.interp(x, np.linspace(0, sec, k), rng.random(k))
    pops = np.zeros(len(x)); pops[rng.integers(0, len(x), int(sec * 28))] = rng.uniform(-9, 9, int(sec * 28))
    return 1.6 * n * flutter + .6 * band(pops, 400, 3000)
def hum(sec):
    """Power supply under load."""
    x = t(sec); return np.sin(2*np.pi*100*x) + .6 * np.sin(2*np.pi*200*x + 1) + .3 * np.sin(2*np.pi*300*x + 2) + .12 * np.sin(2*np.pi*500*x)
def fade(s, a, b):
    n = len(s); x = np.arange(n) / SR; return s * np.clip(x / a, 0, 1) * np.clip((n / SR - x) / b, 0, 1)

def speaker(s, lo=190, hi=2300):
    """Small speaker behind a steel grille: muffled, slightly overdriven, with a short case echo."""
    s = band(s, lo, hi); s = s + .5 * band(s, 450, 950); e = np.zeros(len(s))
    for d, g in ((.0017, .28), (.0043, .20), (.0091, .12), (.017, .06)):
        k = int(d * SR); e[k:] += g * s[:-k]
    return np.tanh(1.5 * (s + e)) / 1.2

def save(name, s, peak_db):
    s = s - s.mean(); s = s / np.max(np.abs(s)) * 10 ** (peak_db / 20)
    a, n = 10, int(.002 * SR); s[:a] *= np.linspace(0, 1, a); s[-n:] *= np.linspace(1, 0, n)
    with wave.open(os.path.join(out, name + ".wav"), "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes((s * 32767).astype("<i2").tobytes())
    f = np.fft.rfftfreq(len(s), 1 / SR); p = np.abs(np.fft.rfft(s)) ** 2
    print(f"{name:12} {len(s)/SR:5.2f}s  peak {20*np.log10(np.abs(s).max()):6.1f} dB  rms {20*np.log10(np.sqrt((s**2).mean())):6.1f} dB  centre {(f*p).sum()/p.sum():5.0f} Hz  above 2.5 kHz {100*p[f>2500].sum()/p.sum():4.1f}%")
    return s

S = {}
# power on: stiff switch, supply hum, receiver opens for a moment, one low acknowledge tone
S["on"] = save("pda_on", place(1.25, (0, 1.0 * clunk()), (.07, .13 * fade(hum(.95), .12, .5)), (.16, speaker(place(1.05,
    (0, .30 * fade(static(.42), .02, .22)), (.50, .42 * tone(415, .15, decay=3)))))), -7)
# power off: receiver cuts, lower tone, switch
S["off"] = save("pda_off", place(.62, (0, speaker(place(.45, (0, .38 * tone(311, .12, decay=3)), (.13, .22 * fade(static(.14), .004, .10))))),
    (.30, .9 * clunk(1.1, bright=.8)), (.02, .10 * fade(hum(.34), .02, .28))), -8)
# keys: mechanical only, no beeps
for i, b in enumerate((.9, 1.0, .8), 1):
    S[f"scroll{i}"] = save(f"pda_scroll{i}", clunk(.35, .035, b), -19)
# objective update: radio keys up, the same flat tone twice, radio drops
S["message"] = save("pda_message", speaker(place(.95, (0, .7 * clunk(.4, .05)), (.02, .30 * fade(static(.20), .004, .12)), (.24, .45 * tone(466, .11)), (.42, .45 * tone(466, .11)),
    (.58, .26 * fade(static(.24), .01, .16)), (.80, .5 * clunk(.3, .05)))), -8)
# refused: one low buzz
S["denied"] = save("pda_denied", speaker(place(.34, (0, .5 * np.tanh(2.2 * tone(147, .27, attack=.004, release=.04)))), lo=110, hi=1500), -10)

# a rubber key over a dome switch: a soft low thud and a short tick, down and up
for i, (low, tick) in enumerate(((150, 1.0), (138, .85), (162, .92)), 1):
    x = t(.055); down = np.sin(2*np.pi*low*x) * np.exp(-85*x) + tick * .55 * band(rng.standard_normal(len(x)), 500, 1900) * np.exp(-420*x)
    S[f"click{i}"] = save(f"pda_click{i}", place(.085, (0, down), (.048, .28 * down[:int(.03*SR)])), -15)

# camera: a small mechanical shutter, opens and closes
S["shutter"] = save("pda_shutter", place(.16, (0, .8 * clunk(.35, .03)), (.028, .22 * fade(static(.05), .004, .03)), (.078, .6 * clunk(.3, .035, .8))), -13)

# USB drive. In: the metal shell slides in and stops with a click, .20 s after the start. Out: it lets go, then slides.
def shell(sec, lo, hi): x = t(sec); return band(rng.standard_normal(len(x)), lo, hi) * (.55 + .45 * np.abs(np.sin(2 * np.pi * 31 * x + 1))) * np.clip(x / .03, 0, 1) * np.clip((sec - x) / .02, 0, 1)
S["usb_in"] = save("pda_usb_in", place(.36, (0, .5 * clunk(.12, .03, .35)), (.02, .20 * shell(.18, 900, 4200)), (.198, clunk(.55, .10, 1.0)), (.232, .22 * clunk(.2, .05, .8))), -9)
# out: no click, it only lets go. A dull rub that gets quicker, and a soft tap when it is free
S["usb_out"] = save("pda_usb_out", place(.30, (0, .22 * fade(shell(.17, 350, 1500), .09, .05)), (.155, .42 * clunk(.12, .035, .30))), -15)
# its window: the receiver ticks, two short pips of one pitch. Loading begins: one low one. Ready: one long one, and the receiver closes
S["usb_ask"] = save("pda_usb_ask", speaker(place(.52, (0, .5 * clunk(.3, .05)), (.02, .16 * fade(static(.12), .004, .08)), (.12, .42 * tone(523, .07)), (.24, .42 * tone(523, .07)), (.33, .12 * fade(static(.14), .01, .10)))), -11)
S["usb_load"] = save("pda_usb_load", speaker(place(.40, (0, .5 * clunk(.4, .05)), (.05, .40 * tone(349, .12, decay=4)), (.16, .14 * fade(static(.20), .02, .14)))), -12)
S["usb_done"] = save("pda_usb_done", speaker(place(.80, (0, .16 * fade(static(.16), .004, .10)), (.12, .45 * tone(466, .30, decay=2)), (.44, .20 * fade(static(.20), .01, .14)), (.66, .5 * clunk(.3, .05)))), -9)

# the game on the Snake drive, from the same small speaker: an apple, a golden one, the end, a new best. Quieter than what the PDA has to say
S["snake_eat"] = save("pda_snake_eat", speaker(place(.13, (0, .5 * tone(523, .04, attack=.003, release=.01)), (.045, .5 * tone(784, .06, decay=8, attack=.003))), hi=3000), -17)
S["snake_bonus"] = save("pda_snake_bonus", speaker(place(.30, *[(i * .06, .5 * tone(f, .06 if i < 3 else .10, decay=6, attack=.003, release=.015)) for i, f in enumerate((523, 659, 784, 1047))]), hi=3200), -15)
S["snake_crash"] = save("pda_snake_crash", speaker(place(.52, (0, .7 * clunk(.4, .05)), *[(.03 + i * .13, .45 * np.tanh(1.8 * tone(f, .12 if i < 2 else .20, decay=4, attack=.004))) for i, f in enumerate((311, 247, 175))])), -13)
S["snake_record"] = save("pda_snake_record", speaker(place(.85, *[(at, .5 * tone(f, long, decay=3, attack=.004)) for at, f, long in ((0, 523, .09), (.11, 523, .06), (.19, 659, .09), (.31, 784, .12), (.46, 1047, .30))]), hi=3200), -13)

gap = silence(.7)
order = ["on", "scroll1", "scroll2", "scroll3", "scroll1", "message", "denied", "usb_in", "usb_ask", "usb_load", "usb_done", "usb_out", "off"]
save("preview_all", np.concatenate([np.concatenate((S[k], silence(.09) if k.startswith("scroll") and k != "scroll1" else gap)) for k in order]), -7)
