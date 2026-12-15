"""Reads narration.txt (or the script named as the fourth argument) aloud with Kokoro-82M (Apache-2.0), one WAV per line, for each voice given."""
import sys, json, pathlib
import numpy as np, soundfile as sf
from kokoro import KPipeline

here = pathlib.Path(__file__).parent
script = pathlib.Path(sys.argv[4]) if len(sys.argv) > 4 else here / "narration.txt"
lines = [l.strip() for l in script.read_text().splitlines() if l.strip()]
out = pathlib.Path(sys.argv[1]); out.mkdir(parents=True, exist_ok=True)
voices = sys.argv[2].split(",")
speed = float(sys.argv[3]) if len(sys.argv) > 3 else 0.92
pipes = {}
report = {}
for voice in voices:
    lang = voice[0]  # a = American, b = British
    pipe = pipes.setdefault(lang, KPipeline(lang_code=lang))
    report[voice] = []
    for i, text in enumerate(lines, 1):
        parts = [audio.numpy() if hasattr(audio, "numpy") else np.asarray(audio) for _, _, audio in pipe(text, voice=voice, speed=speed)]
        audio = np.concatenate(parts)
        path = out / f"{voice}-{i:02d}.wav"
        sf.write(path, audio, 24000)
        report[voice].append({"line": i, "text": text, "seconds": round(len(audio) / 24000, 3)})
        print(voice, i, round(len(audio) / 24000, 2), text)
(out / "lines.json").write_text(json.dumps(report, indent=1))
