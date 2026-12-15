"""
Lays the 12 narration lines end to end with the pauses the script wants, and writes the music cues.

    python assemble_voice.py voice-dir voice-name out.wav cues.json
"""
import json
import pathlib
import sys

import numpy as np
import soundfile as sf

# Pause after each line, in seconds. Lines 3 and 4 are one sentence; the long pauses
# sit before "Then it comes alive" and before the title.
PAUSE = [1.0, 0.7, 0.2, 1.3, 0.8, 0.7, 0.9, 0.9, 0.9, 0.8, 1.4, 0.0]
LEAD = 1.2
TAIL = 3.8


def trim(x, thr=0.006, pad=0.06, sr=24000):
    idx = np.where(np.abs(x) > thr)[0]
    if not len(idx):
        return x
    a = max(0, idx[0] - int(pad * sr))
    b = min(len(x), idx[-1] + int(pad * 2 * sr))
    return x[a:b]


def main(vdir, voice, out, cues_path):
    vdir = pathlib.Path(vdir)
    sr = 24000
    parts, starts = [np.zeros(int(LEAD * sr))], []
    t = LEAD
    for i in range(12):
        x, sr = sf.read(vdir / f"{voice}-{i + 1:02d}.wav")
        x = trim(x, sr=sr)
        starts.append(t)
        parts.append(x)
        t += len(x) / sr
        parts.append(np.zeros(int(PAUSE[i] * sr)))
        t += PAUSE[i]
    parts.append(np.zeros(int(TAIL * sr)))
    y = np.concatenate(parts)
    sf.write(out, y, sr, subtype="PCM_24")
    total = len(y) / sr
    cues = {"alive": starts[4] - 0.15, "rain": starts[7], "night": starts[8], "day2": starts[9],
            "title": starts[11] - 0.2, "total": round(total, 2), "lines": [round(s, 2) for s in starts]}
    pathlib.Path(cues_path).write_text(json.dumps(cues, indent=1))
    print(voice, round(total, 2), "s", cues)


if __name__ == "__main__":
    main(*sys.argv[1:5])
