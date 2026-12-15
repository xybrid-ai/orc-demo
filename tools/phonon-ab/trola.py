# /// script
# requires-python = ">=3.11,<3.14"
# dependencies = ["pythonnet==3.2.1", "pyloudnorm==0.1.1", "numpy"]
# ///
"""Blind comparisons through the Editor's Phonon provider and the staged zzz bridge."""
import argparse
from pathlib import Path

import numpy as np
import pythonnet

from listening import RATE, package

ROOT = Path(__file__).resolve().parents[2]
BUNDLE = ROOT / "Assets/StreamingAssets/PhononZzz/model.gguf"
PLUGIN = ROOT / "Assets/XybridAvatarDemo/Plugins/macos-arm64/liborc_phonon_zzz.dylib"
CAP_MS = 220

# Complete turns, including the question Trola asks after his reply.
LINES = [
    ("passing.pack/plain", "Suspicion · Travelling light",
     "Travelling light. Less to steal, less to hide. And what's north that's worth my trouble?",
     "Travelling light, are you? Less to steal, less to hide. So what's up north that's worth my trouble?",
     "Travelling light, eh? Less to steal, less to hide. So what's up north that's worth my trouble?"),
    ("shelter.alone/shadow", "Amusement · A sensible shadow",
     "Hah. Sensible shadow. Nothing's free in this camp. What do you do for your bed?",
     "That's a sensible shadow you've got there. Nothing's free in this camp, so what'll you do for your bed?",
     "Hah, sensible shadow. Well, nothing's free in this camp, so what'll you do for your bed?"),
    ("challenge/coin", "Irritation · A bribe",
     "You don't buy past a night watch. Put it away. Your business at this hour?",
     "Put that away, you can't buy your way past me. What brings you here at this hour?",
     "Oi, put that away. You can't buy your way past me. Now, what brings you here at this hour?"),
    ("passing.straight/plain/Passed", "Reluctant admission · The north gate",
     "Follow the watchman through. Stay on the path until you're out the north gate.",
     "All right, go on through. Follow the watchman and keep to the path till you're out the north gate.",
     "Hmph, all right then. Follow the watchman and keep to the path till you're out the north gate."),
    ("lines.expelled", "Anger · A threat to the camp",
     "Threaten my camp? You're done here!",
     "You come to my gate and threaten my camp? You're done here!",
     "Oh, you think you can threaten my camp, do you? You're done here!"),
]


def shorter_pauses(samples):
    # The zzz bridge has no pace parameter. Remove only the middle of quiet
    # intervals, using the game's 10 ms RMS threshold and 8 ms join ramps.
    win = RATE // 100
    blocks = samples[:len(samples) // win * win].reshape(-1, win)
    rms = np.sqrt(np.mean(blocks**2, axis=1))
    quiet = rms <= max(8 / 32768, rms.max() * 10**(-50 / 20))
    edges = np.flatnonzero(np.diff(np.r_[False, quiet, False]))
    half = CAP_MS * RATE // 2000
    ramp = np.linspace(0, 1, RATE * 8 // 1000, endpoint=False)
    out = samples.copy()
    for a, b in reversed(edges.reshape(-1, 2)):
        if a == 0 or b == len(blocks) or (b - a) * win <= 2 * half:
            continue
        left, right = a * win + half, b * win - half
        out[left-len(ramp):left] *= ramp[::-1]
        out[right:right+len(ramp)] *= ramp
        out = np.concatenate([out[:left], out[right:]])
    if len(out) == len(samples):
        raise ValueError("No long pause in rewrite, fourth take would be identical")
    return out


def render():
    pythonnet.load("coreclr")
    import clr  # noqa: F401  registers .NET imports
    import System
    from System.Reflection import Assembly
    from System.Runtime.InteropServices import NativeLibrary, DllImportResolver
    from System.Threading import CancellationToken

    dll = Assembly.LoadFrom(str(ROOT / "Library/ScriptAssemblies/Assembly-CSharp.dll"))
    library = NativeLibrary.Load(str(PLUGIN))
    resolver = DllImportResolver(lambda name, *_: library if name == "orc_phonon_zzz" else System.IntPtr.Zero)
    NativeLibrary.SetDllImportResolver(dll, resolver)
    factory = dll.GetType("PhononNativeSpeechProvider", True).GetConstructors()[0]
    engine = System.Enum.Parse(dll.GetType("PhononEngine", True), "Zzz")
    trim = dll.GetType("GatekeeperSpeechTrim", True).GetMethod("Tighten")
    provider = factory.Invoke([str(BUNDLE), "trola_clone", System.UInt32(6), engine])

    def speak(text):
        audio = provider.Synthesize(text, CancellationToken(False), None)
        if str(audio.completion) != "Completed" or audio.sampleRate != RATE or audio.channels != 1:
            raise ValueError(f"Unexpected Phonon output ({audio.completion}) for {text}")
        data = bytes(trim.Invoke(None, [audio.pcm, System.Int32(RATE)]))
        return np.frombuffer(data, "<i2").astype(float) / 32768

    scenes = []
    try:
        for key, title, original, rewrite, interjection in LINES:
            print(title)
            plain = speak(rewrite)
            scenes.append((key, title, [
                (speak(original), original, "Original"),
                (plain, rewrite, "Conversational"),
                (speak(interjection), interjection, "With interjections"),
                (shorter_pauses(plain), rewrite, "Conversational · shorter pauses"),
            ]))
    finally:
        provider.Dispose()
    return scenes


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--shuffle", type=int, help="Reproduce a previous listening order")
    args = parser.parse_args()
    package(ROOT / ".context/trola", "Trola", "Which take sounds most like Trola on night watch?",
            render(), args.shuffle, pause_cap_ms=CAP_MS)
