# Deploying the Worldsmith Relay

The app works without the relay: the three Showcase worlds and the offline village brain are bundled in the APK.
The relay adds the live parts: a new world from any sentence you write, villagers that think with Claude, and
Tripo hero models. It keeps every API key off the headset.

## What you need

- A Cloudflare account (the free Workers plan is enough for a demo).
- An Anthropic API key. A Tripo API key is optional.
- Node 22.18 or newer.

## Deploy

```bash
cd relay
npm test                                   # 20 tests, no dependencies
npx wrangler login                         # opens Cloudflare in your browser
npx wrangler secret put ANTHROPIC_API_KEY
npx wrangler secret put CLIENT_KEY         # any long random string; the app sends it in x-worldsmith-key
npx wrangler secret put TRIPO_API_KEY      # optional
npx wrangler deploy
curl https://worldsmith-relay.<your-subdomain>.workers.dev/health   # {"ok":true}
```

## Point the app at it

In Unity: Assets > Create > Worldsmith > Relay Settings, save it as `Assets/Resources/RelaySettings.asset`, and set:

| Field | Value |
| --- | --- |
| Base Url | `https://worldsmith-relay.<your-subdomain>.workers.dev` |
| Client Key | the same `CLIENT_KEY` you set above |

With no Base Url the app stays in Showcase mode, which is what the judges' APK uses unless the relay is live.

## Costs and limits

- Each new world is one director call; a running village makes one short tick call about every 6 seconds (`tickIntervalSeconds` on WorldDirector).
- The relay rate limits each client key and IP, rejects seeds outside 8 to 140 characters, and repairs or rejects
  bad model output, so a broken answer never reaches the headset.
- The client key is not a real secret (it ships in the APK). It only adds friction against casual abuse. Rotate it
  with `wrangler secret put CLIENT_KEY` and a new build if it leaks.
