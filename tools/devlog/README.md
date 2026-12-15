# Devlogs

Two narrated devlogs cut from the same in-engine film as the trailer.

- `devlog-1.txt`, `devlog-2.txt`: the narration, one take per line. `all.txt` is both, for one voice run.
- `devlog-1.json`, `devlog-2.json`: which shots each line plays over, for `tools/trailer/make_trailer.py --cut`.

```bash
# Voice: Actions > "Record the trailer narration" with script=tools/devlog/all.txt, release=review-devlog-voice
python tools/trailer/make_trailer.py --film film.mp4 --shots shots.txt --voice voice-1 --cut tools/devlog/devlog-1.json --out out1
```
