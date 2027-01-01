"""Cuts the sounds of the USB drive out of real recordings: python tools/sounds/cut_usb.py   (needs numpy and ffmpeg)
They are from Freesound, all CC0 (public domain), so nobody has to be named: 551315 by Firecat_the_potato_YT, 265755 by vacuumfan7072,
155544 and 155545 by BigKahuna360, 737898 by mm.802. The files in the folder usb are Freesound's own previews of them."""
import pathlib, subprocess, wave
import numpy as np

HERE, SR = pathlib.Path(__file__).parent, 48000
OUT = HERE.parent.parent / "assets/sounds"

# From, to: seconds in the recording. Click: where its last click is there. At: where that is in our sound. StickMotion's cue Touch is 0.23 s before the
# drive is all the way in, and Out is 0.14 s before it is free. Peak in dB. Last: what is lower than this many Hz goes, the rumble of the desk, that a small
# speaker would make a thump of. The first of the clicks had so much of it that it popped.
CUTS = {
    "pda_usb_in1": ("551315", .190, .470, .321, .200, -8, 380),
    "pda_usb_in2": ("265755", .300, .527, .456, .200, -8, 160),
    "pda_usb_out1": ("155545", .050, .302, .155, .135, -11, 160),
    "pda_usb_out2": ("155544", .045, .330, .170, .140, -11, 160),
    "pda_usb_rub": ("737898", .000, .070, .005, .010, -17, 160),
}

for name, (source, start, end, click, at, peak, low) in CUTS.items():
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", str(HERE / "usb" / f"{source}.mp3"), "-ac", "1", "-ar", str(SR), "-f", "f32le", "-"], check=True, capture_output=True).stdout
    x = np.frombuffer(raw, "<f4").astype(float)
    f = np.fft.rfftfreq(len(x), 1 / SR)
    x = np.fft.irfft(np.fft.rfft(x) / np.sqrt(1 + (low / np.maximum(f, 1)) ** 6), len(x))
    lead = max(0, round((at - (click - start)) * SR))
    first = round((click - at) * SR) + lead
    s = x[first:round(end * SR)].copy()
    rise, fall = min(240, len(s) // 8), min(2400, len(s) // 3)
    s[:rise] *= np.linspace(0, 1, rise); s[-fall:] *= np.linspace(1, 0, fall) ** 2
    s = np.concatenate([np.zeros(lead), s * 10 ** (peak / 20) / np.abs(s).max()])
    with wave.open(str(OUT / f"{name}.wav"), "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes((s * 32767).astype("<i2").tobytes())
    loud = [20 * np.log10(np.sqrt((s[i:i + 240] ** 2).mean()) + 1e-5) for i in range(0, len(s) - 240, 240)]
    print(f"{name:13} {len(s) / SR:.3f} s  loudest 5 ms at", " ".join(f"{i * 5} ms" for i in sorted(np.argsort(loud)[-4:])))
