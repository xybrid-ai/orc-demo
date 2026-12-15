"""Package five four-way blind trials as an offline listening page and anonymous WAVs."""
import base64
import io
import json
import random
import wave
from pathlib import Path

import numpy as np
import pyloudnorm

RATE = 24000


def wav(samples):
    data = io.BytesIO()
    with wave.open(data, "wb") as out:
        out.setparams((1, 2, RATE, 0, "NONE", ""))
        out.writeframes(np.rint(samples * 32768).astype("<i2").tobytes())
    return data.getvalue()


def package(output, speaker, question, scenes, shuffle, **metadata):
    meter = pyloudnorm.Meter(RATE)
    seed = shuffle if shuffle is not None else random.SystemRandom().getrandbits(32)
    rng = random.Random(seed)
    clips = {}
    trials = []
    for index, (key, title, variants) in enumerate(scenes, 1):
        rng.shuffle(variants)
        takes = []
        for number, (samples, text, label) in enumerate(variants, 1):
            name = f"{index}-{number}"
            level = meter.integrated_loudness(samples)
            if not np.isfinite(level):
                raise ValueError(f"Silent or invalid audio for {name}")
            clips[name] = samples, level
            takes.append(dict(id=name, label=label, text=text))
        trials.append(dict(title=title, key=key, takes=takes))

    # One constant gain per clip. Lower the common target if any peak needs more headroom.
    target = min(-20, *(level + 20 * np.log10(0.95 / np.max(np.abs(x))) for x, level in clips.values()))
    output.mkdir(parents=True, exist_ok=True)
    info = dict(shuffle=seed, lufs=target, trials=trials, **metadata)
    (output / "key.json").write_text(json.dumps(info, indent=2) + "\n")
    audio = {}
    for name, (samples, level) in clips.items():
        data = wav(samples * 10 ** ((target - level) / 20))
        (output / f"{name}.wav").write_bytes(data)
        audio[name] = base64.b64encode(data).decode("ascii")
    template = Path(__file__).with_name("listening.html").read_text()
    template = template.replace("{{speaker}}", speaker).replace("{{question}}", question)
    payload = json.dumps(dict(trials=trials, audio=audio)).replace("<", r"\u003c")
    (output / "index.html").write_text(template.replace("/*DATA*/", payload))
    print(f"{len(audio)} clips at {target:.1f} LUFS, shuffle {seed} · {output / 'index.html'}")
