# Deploying the Worldsmith Relay

The app works without the relay: the three Showcase worlds and the offline village brain are bundled in the APK.
The relay adds the live parts: a new world from any sentence you write, and villagers that think with Claude. It
keeps every API key off the headset. The relay is ready to deploy but not deployed for the v0.1.0 judges' build. It
also has a route for optional Tripo hero models (`/v1/asset`), which the app doesn't call yet.

## What you need

- A Cloudflare account (the free Workers plan is enough for a demo).
- An Anthropic API key. A Tripo API key is optional.
- Node 22.18 or newer.

## Deploy

```bash
cd relay
npm ci && npm run typecheck && npm test   # 40 tests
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

## Costs and limits

- Each new world is one director call; a running village makes one short tick call about every 6 seconds (`tickIntervalSeconds` on WorldDirector).
- The relay rate limits each IP (or uses a Workers `RATE_LIMITER` binding if you add one), rejects seeds outside 8 to
  140 characters, and repairs or rejects bad model output, so a broken answer never reaches the headset.
- Requests over 32 KB get a 413, malformed tick requests a 400, and an upstream call that takes over 40 seconds a 504.
  Error details are logged, never returned.
- Model text has `<`, `>` and control characters stripped before it reaches the headset, and the seed and villager
  text are wrapped in tags that the prompts mark as data, never instructions.
- Every route except `/health` returns 401 when `CLIENT_KEY` is unset or the request's key is empty or wrong.
- The client key is not a real secret (it ships in the APK). It only adds friction against casual abuse. Rotate it
  with `wrangler secret put CLIENT_KEY` and a new build if it leaks.
