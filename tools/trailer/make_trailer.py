"""
Cuts the Worldsmith trailer from the in-engine film, the narration and the score.

    python make_trailer.py --film worldsmith-in-engine-1080p.mp4 --shots shots.txt \
        --voice voice-dir --voice-name af_heart --out out-dir [--score score.wav]

Each narration line is laid over the shot it talks about (shots.txt says where each shot starts in the
film). Titles are drawn with Pillow in the app's own type and colours, then composited with ffmpeg.
Writes trailer-16x9.mp4 (1920x1080) and trailer-9x16.mp4 (1080x1920), plus cues.json for score.py.
"""
import argparse
import json
import pathlib
import subprocess
import textwrap

from PIL import Image, ImageDraw, ImageFont

HERE = pathlib.Path(__file__).resolve().parent
FONTS = HERE.parent.parent / "unity" / "Assets" / "Worldsmith" / "Resources" / "Fonts"
SERIF = str(FONTS / "Fraunces.ttf")
SANS = str(FONTS / "HankenGrotesk.ttf")
PAPER = (242, 235, 221)
INK = (31, 27, 36)
ACCENT = (217, 69, 43)
FPS = 30

# Which shots each narration line plays over, in order. The first and last lines are title cards.
EDIT = [
    ("title-open", []),
    ("atlas", ["atlas"]),
    ("write", ["creation"]),
    ("unfold", ["creation"]),
    ("alive", ["living"]),
    ("gaze", ["gaze"]),
    ("whisper", ["whisper", "reply"]),
    ("rain", ["rain", "close"]),
    ("night", ["night"]),
    ("bridge", ["bridge", "outpost"]),
    ("chronicle", ["chronicle"]),
    ("title-end", []),
]
# Seconds into a shot to start from, where the opening frames are dull.
OFFSET = {"write": 0.0, "unfold": 1.6, "gaze": 2.0}
# Punch in on wide shots: zoom, and the centre of the crop as fractions of the frame. The capture's day 2
# and day 3 wides already push in on the diorama, so only a light punch is left to add.
ZOOM = {"bridge": (1.15, 0.52, 0.47)}
GAP = 0.45      # breath between lines
XFADE = 0.4     # crossfade between shots
LABEL = "In-engine footage. On the headset, the island sits on your real table."
TITLES = {"atlas": "An atlas on your table", "write": "Write one sentence", "unfold": "An island folds up",
          "alive": "The village comes alive", "gaze": "They notice you", "whisper": "Whisper an idea",
          "rain": "Bring the weather", "night": "Night falls", "bridge": "They build beyond the book",
          "chronicle": "Their own history"}
TAGLINE = "One sentence. A living world, on your table."
FLASH = "alive"             # the segment that opens on a white flash and gets an extra breath
CUES = {"alive": ("alive", 0.2), "rain": ("rain", 0.0), "night": ("night", 0.0), "day2": ("bridge", 0.0),
        "title": ("title-end", 0.3)}


def load_cut(path):
    """A cut file (JSON) swaps in another edit of the same film, such as a devlog:
    {"edit": [["title-open", []], ["d-atlas", ["atlas"]], ...], "offset": {...}, "zoom": {...},
     "titles": {...}, "tagline": "...", "flash": "d-alive", "cues": {"alive": ["d-alive", 0.2], ...},
     "prefix": "devlog-1", "label": "..."}"""
    global EDIT, OFFSET, ZOOM, TITLES, TAGLINE, FLASH, CUES, LABEL
    c = json.loads(pathlib.Path(path).read_text())
    EDIT = [(e[0], e[1]) for e in c["edit"]]
    OFFSET = c.get("offset", {})
    ZOOM = {k: tuple(v) for k, v in c.get("zoom", {}).items()}
    TITLES = c.get("titles", {})
    TAGLINE = c.get("tagline", TAGLINE)
    FLASH = c.get("flash")
    CUES = {k: tuple(v) for k, v in c.get("cues", {}).items()}
    LABEL = c.get("label", LABEL)
    return c.get("prefix", "trailer")


def run(cmd):
    subprocess.run(cmd, check=True)


def probe(path):
    out = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", str(path)],
                         check=True, capture_output=True, text=True).stdout
    return float(out.strip())


def font(path, size, weight=400):
    """Variable fonts: Fraunces axes are (optical size, weight, softness, wonk); Hanken Grotesk has weight only."""
    f = ImageFont.truetype(path, size)
    if "Fraunces" in path:
        f.set_variation_by_axes([max(9, min(144, size * 0.75)), weight, 30, 0])
    else:
        f.set_variation_by_axes([weight])
    return f


def paper(w, h):
    """Warm paper with a faint grain and a soft vignette, so title cards feel like the atlas's pages."""
    import random
    img = Image.new("RGB", (w, h), PAPER)
    px = img.load()
    rnd = random.Random(3)
    for _ in range(w * h // 18):
        x, y = rnd.randrange(w), rnd.randrange(h)
        d = rnd.randint(-9, 5)
        r, g, b = px[x, y]
        px[x, y] = (r + d, g + d, b + d)
    vig = Image.radial_gradient("L").resize((w, h))
    dark = Image.new("RGB", (w, h), (214, 203, 184))
    return Image.composite(dark, img, vig.point(lambda v: int(v * 0.55)))


def centred(draw, text, fnt, cx, y, fill, spacing=10):
    box = draw.multiline_textbbox((0, 0), text, font=fnt, spacing=spacing, align="center")
    w = box[2] - box[0]
    draw.multiline_text((cx - w / 2 - box[0], y), text, font=fnt, fill=fill, spacing=spacing, align="center")
    return box[3] - box[1]


def typed_card(path, w, h, line, seconds, vertical):
    """The opening: the question types itself in ink on a blank page, with a blinking caret."""
    frames = int(seconds * FPS)
    big = font(SERIF, 112 if not vertical else 104, 500)
    text = "\n".join(textwrap.wrap(line, 24 if not vertical else 16))
    base = paper(w, h)
    tmp = path.with_suffix("")
    tmp.mkdir(exist_ok=True)
    per = (seconds - 1.0) / max(1, len(text))
    for i in range(frames):
        t = i / FPS
        n = min(len(text), int(t / per)) if t > 0.25 else 0
        img = base.copy()
        d = ImageDraw.Draw(img)
        full = d.multiline_textbbox((0, 0), text, font=big, spacing=18, align="center")
        y = h / 2 - (full[3] - full[1]) / 2
        shown = text[:n]
        # Lay out the full text invisibly, then draw only the typed part, so lines don't jump as they fill.
        lines_full = text.split("\n")
        lines_shown = shown.split("\n")
        yy = y
        for k, lf in enumerate(lines_full):
            lb = d.textbbox((0, 0), lf, font=big)
            x0 = w / 2 - (lb[2] - lb[0]) / 2 - lb[0]
            if k < len(lines_shown):
                d.text((x0, yy), lines_shown[k], font=big, fill=INK)
                if k == len(lines_shown) - 1 and (int(t * 2.2) % 2 == 0 or n < len(text)):
                    cb = d.textbbox((x0, yy), lines_shown[k], font=big)
                    cx = cb[2] + 8 if lines_shown[k] else x0
                    d.rectangle([cx, yy + 18, cx + 6, yy + (lb[3] - lb[1]) + 10], fill=ACCENT)
            yy += (lb[3] - lb[1]) + 30
        img.save(tmp / f"{i:04d}.png")
    run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-framerate", str(FPS), "-i", str(tmp / "%04d.png"),
         "-vf", "format=yuv420p", "-c:v", "libx264", "-preset", "slow", "-crf", "16", str(path)])


def end_card(path, w, h, seconds, vertical):
    img = paper(w, h)
    d = ImageDraw.Draw(img)
    cx = w / 2
    y = h * (0.30 if not vertical else 0.33)
    y += centred(d, "Worldsmith", font(SERIF, 190 if not vertical else 150, 600), cx, y, INK) + 50
    y += centred(d, TAGLINE, font(SERIF, 54 if not vertical else 44, 400), cx, y, INK) + 70
    d.line([cx - 60, y, cx + 60, y], fill=ACCENT, width=4)
    y += 50
    small = font(SANS, 34 if not vertical else 30, 500)
    lines = ["Mixed reality for PICO  ·  Built in Unity  ·  Open source",
             "github.com/shubhamjh15/worldsmith-pico",
             "#PICOSpaceProgram"]
    if vertical:
        lines = ["Mixed reality for PICO", "Built in Unity  ·  Open source", "github.com/shubhamjh15/worldsmith-pico", "#PICOSpaceProgram"]
    for k, line in enumerate(lines):
        y += centred(d, line, small, cx, y, ACCENT if line.startswith("#") else INK) + 22
    still = path.with_suffix(".png")
    img.save(still)
    run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-loop", "1", "-framerate", str(FPS), "-t", f"{seconds:.3f}",
         "-i", str(still), "-vf", f"fade=t=in:st=0:d=0.5,format=yuv420p", "-c:v", "libx264", "-preset", "slow",
         "-crf", "16", str(path)])


def subtitle_png(path, w, h, text, vertical):
    """The spoken line, set on a soft dark band so it reads on any frame, muted or not."""
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    fnt = font(SANS, 46 if not vertical else 50, 600)
    wrapped = "\n".join(textwrap.wrap(text, 56 if not vertical else 30))
    box = d.multiline_textbbox((0, 0), wrapped, font=fnt, spacing=12, align="center")
    tw, th = box[2] - box[0], box[3] - box[1]
    y = h - th - 96 if not vertical else 1470
    pad_x, pad_y = 36, 22
    band = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    bd = ImageDraw.Draw(band)
    bd.rounded_rectangle([w / 2 - tw / 2 - pad_x, y - pad_y, w / 2 + tw / 2 + pad_x, y + th + pad_y + 10],
                         radius=18, fill=(20, 17, 24, 175 if not vertical else 0))
    img = Image.alpha_composite(img, band)
    d = ImageDraw.Draw(img)
    centred(d, wrapped, fnt, w / 2, y - box[1], (PAPER + (255,)) if not vertical else (INK + (255,)), spacing=12)
    # The honest label, small, top left (top, under the title, when vertical).
    lab = font(SANS, 24 if not vertical else 26, 500)
    if vertical:
        centred(d, "\n".join(textwrap.wrap(LABEL, 44)), lab, w / 2, 1800, (31, 27, 36, 150), spacing=6)
    else:
        d.text((42, 36), LABEL, font=lab, fill=(0, 0, 0, 120))
        d.text((40, 34), LABEL, font=lab, fill=(242, 235, 221, 200))
    img.save(path)


def vertical_frame_png(path, title):
    """Vertical layout: paper top and bottom, the film in a square window in the middle, a title above it."""
    w, h = 1080, 1920
    img = paper(w, h).convert("RGBA")
    d = ImageDraw.Draw(img)
    centred(d, "Worldsmith", font(SERIF, 96, 600), w / 2, 150, INK)
    centred(d, title, font(SANS, 34, 500), w / 2, 290, ACCENT)
    # Punch the window the film shows through.
    win = Image.new("L", (w, h), 255)
    ImageDraw.Draw(win).rounded_rectangle([40, 420, 1040, 1420], radius=28, fill=0)
    img.putalpha(win)
    img.save(path)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--film", required=True)
    ap.add_argument("--shots", required=True)
    ap.add_argument("--voice", required=True, help="Directory with <voice>-NN.wav and lines.json")
    ap.add_argument("--voice-name", default="af_heart")
    ap.add_argument("--score")
    ap.add_argument("--out", required=True)
    ap.add_argument("--cut", help="JSON cut file for another edit of the film (see load_cut)")
    a = ap.parse_args()
    prefix = load_cut(a.cut) if a.cut else "trailer"

    out = pathlib.Path(a.out)
    out.mkdir(parents=True, exist_ok=True)
    work = out / "work"
    work.mkdir(exist_ok=True)

    shots = {}
    for line in pathlib.Path(a.shots).read_text().split("\n"):
        if line.strip():
            name, frame = line.split()
            shots[name] = int(frame) / FPS
    order = sorted(shots, key=shots.get)
    film_len = probe(a.film)
    shot_end = {n: (shots[order[i + 1]] if i + 1 < len(order) else film_len) for i, n in enumerate(order)}

    meta = json.loads((pathlib.Path(a.voice) / "lines.json").read_text())[a.voice_name]
    assert len(meta) == len(EDIT), f"{len(meta)} narration lines for {len(EDIT)} edit entries"

    # Timeline: each line starts after the last one and a breath; a segment lasts its line plus the breath.
    starts, lengths = [], []
    t = 0.0
    for k, m in enumerate(meta):
        lead = 0.5 if k == 0 else 0.0
        seg = lead + m["seconds"] + GAP + (0.6 if k == 0 else 0) + (2.6 if k == len(meta) - 1 else 0)
        if EDIT[k][0] == FLASH:
            seg += 0.6  # let "it comes alive" breathe
        starts.append(t + lead + (XFADE if k else 0))
        lengths.append(seg)
        t += seg
    total = sum(lengths) - XFADE * (len(lengths) - 1)

    for vertical in (False, True):
        tag = "9x16" if vertical else "16x9"
        w, h = (1080, 1920) if vertical else (1920, 1080)
        parts = []
        for k, ((name, sources), m) in enumerate(zip(EDIT, meta)):
            seg = lengths[k] + (XFADE if 0 < k < len(EDIT) - 1 else 0)
            part = work / f"{tag}-{k:02d}.mp4"
            if name == "title-open":
                typed_card(part, w, h, m["text"], seg, vertical)
            elif name == "title-end":
                end_card(part, w, h, seg, vertical)
            else:
                # Footage: the listed shots back to back, from an offset, trimmed to the segment.
                pieces = []
                need = seg
                for s in sources:
                    s0 = shots[s] + OFFSET.get(name, 0.0)
                    take = min(need, shot_end[s] - s0)
                    if take > 0.2:
                        pieces.append((s0, take))
                        need -= take
                    if need <= 0.05:
                        break
                if need > 0.05:  # not enough footage: slow the last piece a little
                    s0, take = pieces[-1]
                    pieces[-1] = (s0, take, (take + need) / take)
                sub = work / f"{tag}-{k:02d}-sub.png"
                subtitle_png(sub, w, h, m["text"], vertical)
                inputs, chains = [], []
                for p_i, p in enumerate(pieces):
                    s0, take = p[0], p[1]
                    slow = p[2] if len(p) > 2 else 1.0
                    inputs += ["-ss", f"{s0:.3f}", "-t", f"{take:.3f}", "-i", a.film]
                    z, zx, zy = ZOOM.get(name, (1.0, 0.5, 0.5))
                    pre = ""
                    if z > 1.0:
                        pre = (f"crop=iw/{z}:ih/{z}:max(0\\,min(iw-iw/{z}\\,iw*{zx}-iw/{z}/2)):"
                               f"max(0\\,min(ih-ih/{z}\\,ih*{zy}-ih/{z}/2)),")
                    if vertical:
                        geo = pre + "scale=-2:1000:flags=lanczos,crop=1000:1000"
                    else:
                        geo = pre + "scale=1920:1080:flags=lanczos"
                    chains.append(f"[{p_i}:v]{geo},setpts={slow:.4f}*(PTS-STARTPTS),fps={FPS},setsar=1[p{p_i}]")
                cat = "".join(f"[p{i}]" for i in range(len(pieces)))
                fc = ";".join(chains) + f";{cat}concat=n={len(pieces)}:v=1:a=0[f]"
                sub_i = len(pieces)
                inputs += ["-loop", "1", "-i", str(sub)]
                if vertical:
                    frame_png = work / f"{tag}-{k:02d}-frame.png"
                    vertical_frame_png(frame_png, TITLES.get(name, ""))
                    inputs += ["-loop", "1", "-i", str(frame_png)]
                    fc += (f";color=c=0x{''.join(f'{c:02x}' for c in PAPER)}:s=1080x1920:r={FPS}[bg]"
                           f";[bg][f]overlay=40:420:shortest=1[a]"
                           f";[a][{sub_i + 1}:v]overlay=0:0:shortest=1[b]"
                           f";[b][{sub_i}:v]overlay=0:0:shortest=1,trim=duration={seg:.3f},format=yuv420p[v]")
                else:
                    fc += f";[f][{sub_i}:v]overlay=0:0:shortest=1,trim=duration={seg:.3f},format=yuv420p[v]"
                run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", *inputs, "-filter_complex", fc, "-map", "[v]",
                     "-r", str(FPS), "-c:v", "libx264", "-preset", "slow", "-crf", "16", str(part)])
            parts.append((part, seg))

        # Join with crossfades (a white flash into "it comes alive").
        inputs = []
        for p, _ in parts:
            inputs += ["-i", str(p)]
        fc, prev, acc = [], "0:v", parts[0][1]
        for i in range(1, len(parts)):
            kind = "fadewhite" if EDIT[i][0] == FLASH else ("fade" if i < len(parts) - 1 else "fadeblack")
            off = acc - XFADE
            fc.append(f"[{prev}][{i}:v]xfade=transition={kind}:duration={XFADE}:offset={off:.3f}[x{i}]")
            prev = f"x{i}"
            acc = off + parts[i][1]
        silent = work / f"{tag}-picture.mp4"
        run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", *inputs, "-filter_complex", ";".join(fc),
             "-map", f"[{prev}]", "-c:v", "libx264", "-preset", "slow", "-crf", "16", "-pix_fmt", "yuv420p", str(silent)])
        picture_len = probe(silent)

        # Narration: each line placed at its start.
        vin, vf = [], []
        seg_starts = []
        acc = 0.0
        for k, (_, seg) in enumerate(parts):
            seg_starts.append(acc)
            acc += seg - XFADE
        for k, m in enumerate(meta):
            wav = pathlib.Path(a.voice) / f"{a.voice_name}-{k + 1:02d}.wav"
            vin += ["-i", str(wav)]
            delay = int((seg_starts[k] + (0.6 if k == 0 else 0.15 + (XFADE if k else 0))) * 1000)
            vf.append(f"[{k}:a]aresample=48000,adelay={delay}|{delay},apad[l{k}]")
        mixv = "".join(f"[l{k}]" for k in range(len(meta)))
        voice_track = out / "narration.wav"
        run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", *vin, "-filter_complex",
             ";".join(vf) + f";{mixv}amix=inputs={len(meta)}:normalize=0,atrim=duration={picture_len:.3f},"
             f"highpass=f=70,acompressor=threshold=-20dB:ratio=2.5:attack=10:release=180,"
             f"aecho=0.8:0.5:38:0.07,loudnorm=I=-16:TP=-1.5:LRA=9[v]",
             "-map", "[v]", "-ac", "2", "-ar", "48000", str(voice_track)])

        names = [e[0] for e in EDIT]
        cues = {k: seg_starts[names.index(n)] + d for k, (n, d) in CUES.items()}
        cues["total"] = picture_len
        (out / "cues.json").write_text(json.dumps(cues, indent=1))

        final = out / f"{prefix}-{tag}.mp4"
        if a.score:
            run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-i", str(silent), "-i", str(voice_track), "-i", a.score,
                 "-filter_complex",
                 "[2:a]volume=0.55[m];[m][1:a]sidechaincompress=threshold=0.03:ratio=6:attack=40:release=500[md];"
                 "[md][1:a]amix=inputs=2:normalize=0,alimiter=limit=0.89,loudnorm=I=-14:TP=-1:LRA=11[a]",
                 "-map", "0:v", "-map", "[a]", "-c:v", "copy", "-c:a", "aac", "-b:a", "256k", "-shortest",
                 "-movflags", "+faststart", str(final)])
        else:
            run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-i", str(silent), "-i", str(voice_track),
                 "-map", "0:v", "-map", "1:a", "-c:v", "copy", "-c:a", "aac", "-b:a", "256k", "-shortest",
                 "-movflags", "+faststart", str(final)])
        print("wrote", final, round(probe(final), 2), "s")


if __name__ == "__main__":
    main()
