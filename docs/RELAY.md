# Deploying the Worldsmith Relay

The app works without the relay: the three Showcase worlds and the offline village brain are bundled in the APK.
The relay adds the live parts: a new world from any sentence you write, and villagers that think with Claude. It
keeps every API key off the headset. The relay is ready to deploy but not deployed for the v0.2.0 judges' build. It
also has a route for optional Tripo hero models (`/v1/asset`), which the app doesn't call yet.

## What you need

- A Cloudflare account (the free Workers plan is enough for a demo).
- An Anthropic API key. A Tripo API key is optional.
- Node 22.18 or newer.

## Deploy

```bash
cd relay
npm ci && npm run typecheck && npm test   # 47 tests
npx wrangler login                         # opens Cloudflare in your browser
npx wrangler secret put ANTHROPIC_API_KEY
npx wrangler secret put CLIENT_KEY         # any long random string; the app sends it in x-worldsmith-key
npx wrangler secret put TRIPO_API_KEY      # optional, only for the unused /v1/asset route
npx wrangler deploy
curl https://worldsmith-relay.<your-subdomain>.workers.dev/health   # {"ok":true}
```

## Point the app at it

In Unity: Assets > Create > Worldsmith > Relay Settings, save it as `Assets/Resources/RelaySettings.asset`, and set:

| Field | Value |
| --- | --- |
| Base Url | `https://worldsmith-relay.<your-subdomain>.workers.dev` |
| Client Key | the same `CLIENT_KEY` you set above |

With no Base Url the app stays in Showcase mode, which is what the judges' APK uses. A sentence typed with the quill
then opens one of the Showcase worlds.

## What the headset sends on a tick

Each villager in a `/v1/tick` request carries its plan (id, name, role, personality, goal, home), where it stands
and its current thought. Two optional fields carry the live story the offline brain keeps, so Claude continues it
instead of starting over:

| Field | Type | Meaning |
| --- | --- | --- |
| `agenda` | string, up to 200 characters | What the giant whispered to this villager and they set out to do. The prompt asks the village mind to act on it this turn, wrapped in an `<agenda>` tag marked as data |
| `progress` | number from 0 to 1 | How far along their goal they are. Near 1 they work to finish it |

Older clients that send neither stay valid. When a villager has no `agenda`, the relay uses their newest whisper
memory from today or yesterday instead.

## Costs and limits

- Each new world is one director call; a running village makes one short tick call about every 6 seconds (`tickIntervalSeconds` on WorldDirector).
- The relay rate limits each IP (or uses a Workers `RATE_LIMITER` binding if you add one), rejects seeds outside 8 to
  140 characters, and repairs or rejects bad model output, so a broken answer never reaches the headset.
- Requests over 32 KB get a 413, malformed requests a 400, more than 60 requests a minute from one client a 429, a
  failed upstream call a 502, and a 504 when Claude takes over 40 seconds for a world or over 6 seconds for a village
  tick (the app stops waiting at 6). Error details are logged, never returned.
- A tick request is capped at 8 villagers, 14 structures, 12 memories per villager, 16 recent events, 8 recent
  chronicle lines and 200 characters per text field; anything over is rejected, not trimmed.
- On the headset, the relay client has its own timeouts and a circuit breaker: after repeated failures it stops
  calling for a while and the offline brain carries on.
- Model text has `<`, `>` and control characters stripped before it reaches the headset, and the seed and villager
  text are wrapped in tags that the prompts mark as data, never instructions.
- Every route except `/health` returns 401 when `CLIENT_KEY` is unset or the request's key is empty or wrong.
- The client key is not a real secret (it ships in the APK). It only adds friction against casual abuse. Rotate it
  with `wrangler secret put CLIENT_KEY` and a new build if it leaks.
