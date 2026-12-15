# /// script
# requires-python = ">=3.11,<3.14"
# dependencies = ["ptts==0.6.0", "pythonnet==3.2.1", "pyloudnorm==0.1.1", "numpy", "safetensors"]
# ///
"""Render five blind Vesper comparisons using a Phonon export or an offline blend."""
import argparse
import base64
import hashlib
import io
import json
import random
import wave
from pathlib import Path

import numpy as np
import ptts
import pyloudnorm
import pythonnet
from safetensors import safe_open
from safetensors.numpy import save_file

ROOT = Path(__file__).resolve().parents[2]
MODEL = ROOT / "Assets/StreamingAssets/Phonon"
SNOW = MODEL / "spirit-voices/snow_queen.safetensors"
OUTPUT = ROOT / ".context/vesper"
RATE = 24000
DELTA = "-0.06"
# Freeze the blind comparison so adopting the winners does not erase its baseline.
LINES = [
    ("read.good.warm", "A little trust",
     "He's warming to you. Don't spoil it.",
     "Oh, I think he's warming to you, so don't spoil it now."),
    ("read.bad.level", "Too much charm",
     "Too slick. He can smell it.",
     "You're laying it on a little thick, and I think he can tell."),
    ("feeling.sour", "Before the verdict",
     "He's holding himself very still. I don't like where this is going.",
     "You know, I really don't like how still he's gone."),
    ("through.Passed", "The gate opens",
     "We're through. Breathe, and mind your tongue in there.",
     "Well, we're through, so you can breathe again. Just mind your tongue in there."),
    ("defeat_first", "After the fall",
     "Stay down. You threatened his camp; he wasn't going to bargain.",
     "Oh, stay down, will you? You threatened his entire camp."),
]


def local_blend():
    # Mix the speaker prompts before synthesis. Keep the model's encoder identity intact.
    with safe_open(SNOW, framework="np") as snow, safe_open(SNOW.with_name("bryony.safetensors"), framework="np") as bryony:
        if snow.metadata() != bryony.metadata():
            raise ValueError("Expected matching Phonon voice encoders")
        mix = 0.68 * bryony.get_tensor("speaker_wavs") + 0.32 * snow.get_tensor("speaker_wavs")
        path = ROOT / ".context/tmp/vesper/vesper-blend.safetensors"
        path.parent.mkdir(parents=True, exist_ok=True)
        save_file({"speaker_wavs": mix}, path, metadata=snow.metadata())
    return path


def game_trim():
    # Use the project's actual trim, including its fades and internal pause cap.
    assembly = ROOT / "Library/ScriptAssemblies/Assembly-CSharp.dll"
    if not assembly.exists():
        raise SystemExit("Open the project in Unity 6000.6.4f1 first to compile Assembly-CSharp.")
    pythonnet.load("coreclr")
    import clr  # noqa: F401  registers .NET imports
    import System

    dll = System.Reflection.Assembly.LoadFile(str(assembly))
    method = dll.GetType("GatekeeperSpeechTrim", True).GetMethod("Tighten")

    def tighten(samples):
        if not np.isfinite(samples).all() or not samples.size:
            raise ValueError("Invalid Phonon output")
        pcm = np.clip(np.rint(samples * 32768), -32768, 32767).astype("<i2")
        raw = System.Array[System.Byte](pcm.tobytes())
        data = bytes(method.Invoke(None, [raw, System.Int32(RATE)]))
        return np.frombuffer(data, "<i2").astype(float) / 32768

    return tighten


def engine(delta=None):
    tts = ptts.TTS(str(MODEL), device="cpu", quant="q8", lang="en", seed=0,
                   temperature=0.3, conditions={"duration_delta": delta} if delta else None)
    tts.add_voice("snow", str(SNOW))
    return tts


def wav(samples):
    data = io.BytesIO()
    with wave.open(data, "wb") as out:
        out.setparams((1, 2, RATE, 0, "NONE", ""))
        out.writeframes(np.rint(samples * 32768).astype("<i2").tobytes())
    return data.getvalue()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument("--voice", type=Path, help="Custom Phonon .safetensors file")
    source.add_argument("--blend", action="store_true", help="Mix Bryony and The Snow Queen locally")
    parser.add_argument("--shuffle", type=int, help="Reproduce a previous listening order")
    args = parser.parse_args()
    config = json.loads((MODEL / "config.json").read_text())["model_id"]
    if (config["sig"], config["epoch"]) != ("5f0a2aab", 200):
        raise SystemExit("Expected Phonon 31m 5f0a2aab@200")
    voice_path = local_blend() if args.blend else args.voice
    custom_name = "Bryony + Snow Queen" if args.blend else "Custom Vesper"
    digest = hashlib.sha256(voice_path.read_bytes()).hexdigest()
    if digest == hashlib.sha256(SNOW.read_bytes()).hexdigest():
        raise SystemExit("The fourth take needs a different voice from The Snow Queen.")

    tighten = game_trim()
    ptts.set_num_threads(6)
    normal, quicker = engine(), engine(DELTA)
    normal.add_voice("custom", str(voice_path.resolve()))
    meter = pyloudnorm.Meter(RATE)
    seed = args.shuffle if args.shuffle is not None else random.SystemRandom().getrandbits(32)
    rng = random.Random(seed)
    clips = {}
    trials = []
    for index, (key, title, original, rewrite) in enumerate(LINES, 1):
        variants = [
            (normal, "snow", original, "Snow Queen · original"),
            (normal, "snow", rewrite, "Snow Queen · rewrite"),
            (quicker, "snow", rewrite, f"Snow Queen · rewrite · pace {DELTA}"),
            (normal, "custom", rewrite, f"{custom_name} · rewrite"),
        ]
        rng.shuffle(variants)
        takes = []
        for number, (tts, voice, text, label) in enumerate(variants, 1):
            name = f"{index}-{number}"
            samples = tighten(tts.synth(text, voice=voice, seed=0))
            level = meter.integrated_loudness(samples)
            if not np.isfinite(level):
                raise ValueError(f"Silent audio for {name}")
            clips[name] = samples, level
            takes.append(dict(id=name, label=label, text=text))
        trials.append(dict(title=title, key=key, takes=takes))

    # One constant gain per clip. Lower the common target if any peak needs more headroom.
    target = min(-20, *(level + 20 * np.log10(0.95 / np.max(np.abs(x))) for x, level in clips.values()))
    OUTPUT.mkdir(parents=True, exist_ok=True)
    info = dict(shuffle=seed, voice_sha256=digest, duration_delta=DELTA, lufs=target, trials=trials)
    (OUTPUT / "key.json").write_text(json.dumps(info, indent=2) + "\n")
    audio = {}
    for name, (samples, level) in clips.items():
        data = wav(samples * 10 ** ((target - level) / 20))
        (OUTPUT / f"{name}.wav").write_bytes(data)
        audio[name] = base64.b64encode(data).decode("ascii")
    template = Path(__file__).with_name("vesper.html").read_text()
    payload = json.dumps(dict(trials=trials, audio=audio)).replace("<", r"\u003c")
    (OUTPUT / "index.html").write_text(template.replace("/*DATA*/", payload))
    print(f"{len(audio)} clips at {target:.1f} LUFS, shuffle {seed} · {OUTPUT / 'index.html'}")


if __name__ == "__main__":
    main()
