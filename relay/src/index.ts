// Worldsmith Relay: a tiny serverless backend (Cloudflare Workers compatible).
// It keeps API keys off the headset, validates every model response, and rate limits clients.
//
// Routes
//   POST /v1/world        { seed }                  -> { world, issues }
//   POST /v1/tick         TickRequest               -> { intents, chronicle?, issues }
//   POST /v1/asset        { prompt }                -> { taskId }
//   GET  /v1/asset/:id                              -> { status, progress, modelUrl? }
//   GET  /health                                    -> { ok: true }

import { DIRECTOR_SYSTEM, TICK_SYSTEM, TICK_TOOL, WORLD_TOOL, tickUserMessage } from "./prompts.ts";
import type { TickRequest } from "./schema.ts";
import { validateTick, validateWorldSpec } from "./validate.ts";

/** Same limits as the headset (SeedText in Worldsmith.Core.Flow). */
export const SEED_MIN = 8;
export const SEED_MAX = 140;

export interface Env {
  ANTHROPIC_API_KEY: string;
  TRIPO_API_KEY?: string;
  /** Shared secret baked into the client build; not a real security boundary, just abuse friction. */
  CLIENT_KEY: string;
  DIRECTOR_MODEL?: string;
  TICK_MODEL?: string;
}

type Fetch = typeof fetch;

const JSON_HEADERS = { "content-type": "application/json; charset=utf-8" };

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: JSON_HEADERS });
}

/** Fixed-window limiter per client key + IP. In-memory per isolate, which is enough for a demo. */
export class RateLimiter {
  private hits = new Map<string, { window: number; count: number }>();
  private limit: number;
  private windowMs: number;
  private now: () => number;
  constructor(limit: number, windowMs: number, now: () => number = Date.now) {
    this.limit = limit; this.windowMs = windowMs; this.now = now;
  }
  allow(key: string): boolean {
    const w = Math.floor(this.now() / this.windowMs);
    const cur = this.hits.get(key);
    if (!cur || cur.window !== w) { this.hits.set(key, { window: w, count: 1 }); return true; }
    cur.count += 1;
    return cur.count <= this.limit;
  }
}

async function callClaude(
  env: Env, f: Fetch, model: string, system: string, tool: { name: string }, user: string, maxTokens: number,
): Promise<unknown> {
  const res = await f("https://api.anthropic.com/v1/messages", {
    method: "POST",
    headers: {
      "x-api-key": env.ANTHROPIC_API_KEY,
      "anthropic-version": "2023-06-01",
      "content-type": "application/json",
    },
    body: JSON.stringify({
      model,
      max_tokens: maxTokens,
      system,
      tools: [tool],
      tool_choice: { type: "tool", name: tool.name },
      messages: [{ role: "user", content: user }],
    }),
  });
  if (!res.ok) throw new UpstreamError(`claude ${res.status}`, res.status);
  const data = (await res.json()) as { content?: Array<{ type: string; name?: string; input?: unknown }> };
  const block = data.content?.find((b) => b.type === "tool_use" && b.name === tool.name);
  if (!block) throw new UpstreamError("claude returned no tool call", 502);
  return block.input;
}

class UpstreamError extends Error {
  status: number;
  constructor(message: string, status: number) { super(message); this.status = status; }
}

export function createHandler(opts: { fetch?: Fetch; limiter?: RateLimiter } = {}) {
  const f = opts.fetch ?? fetch;
  const limiter = opts.limiter ?? new RateLimiter(60, 60_000);

  return async function handle(req: Request, env: Env): Promise<Response> {
    const url = new URL(req.url);
    if (url.pathname === "/health") return json({ ok: true });

    if (req.headers.get("x-worldsmith-key") !== env.CLIENT_KEY) return json({ error: "unauthorized" }, 401);
    const who = `${env.CLIENT_KEY}:${req.headers.get("cf-connecting-ip") ?? "local"}`;
    if (!limiter.allow(who)) return json({ error: "slow down" }, 429);

    try {
      if (req.method === "POST" && url.pathname === "/v1/world") {
        const body = (await req.json().catch(() => ({}))) as { seed?: unknown };
        const seed = typeof body.seed === "string" ? body.seed.replace(/\s+/g, " ").trim() : "";
        if (!seed) return json({ error: "seed required" }, 400);
        if (seed.length < SEED_MIN || seed.length > SEED_MAX) {
          return json({ error: `seed must be ${SEED_MIN} to ${SEED_MAX} characters` }, 400);
        }
        const raw = await callClaude(env, f, env.DIRECTOR_MODEL ?? "claude-sonnet-5-5", DIRECTOR_SYSTEM, WORLD_TOOL,
          `Seed from the player: "${seed}"`, 4000);
        const { value, issues } = validateWorldSpec(raw, seed);
        return json({ world: value, issues });
      }

      if (req.method === "POST" && url.pathname === "/v1/tick") {
        const body = (await req.json().catch(() => null)) as TickRequest | null;
        if (!body?.world?.villagers?.length) return json({ error: "world with villagers required" }, 400);
        const ids = body.world.villagers.map((v) => v.id);
        const raw = await callClaude(env, f, env.TICK_MODEL ?? "claude-haiku-5-5", TICK_SYSTEM, TICK_TOOL,
          tickUserMessage({ ...body, memories: body.memories ?? {}, recentEvents: body.recentEvents ?? [] }), 1500);
        const { value, issues } = validateTick(raw, ids);
        return json({ ...value, issues });
      }

      if (url.pathname.startsWith("/v1/asset")) {
        if (!env.TRIPO_API_KEY) return json({ error: "asset generation not configured" }, 503);
        return await handleAsset(req, url, env, f);
      }

      return json({ error: "not found" }, 404);
    } catch (e) {
      const status = e instanceof UpstreamError ? (e.status === 429 ? 429 : 502) : 500;
      return json({ error: "upstream failed", detail: e instanceof Error ? e.message : String(e) }, status);
    }
  };
}

// Tripo text-to-3D. Endpoint shapes follow Tripo's public v2 OpenAPI; re-check them against
// the current docs when the hackathon credits arrive.
async function handleAsset(req: Request, url: URL, env: Env, f: Fetch): Promise<Response> {
  const base = "https://api.tripo3d.ai/v2/openapi/task";
  const auth = { authorization: `Bearer ${env.TRIPO_API_KEY}`, "content-type": "application/json" };
  if (req.method === "POST" && url.pathname === "/v1/asset") {
    const body = (await req.json().catch(() => ({}))) as { prompt?: unknown };
    const prompt = typeof body.prompt === "string" ? body.prompt.trim().slice(0, 300) : "";
    if (!prompt) return json({ error: "prompt required" }, 400);
    const res = await f(base, {
      method: "POST", headers: auth,
      body: JSON.stringify({ type: "text_to_model", prompt: `${prompt}, stylized low poly game asset, clean silhouette` }),
    });
    if (!res.ok) throw new UpstreamError(`tripo ${res.status}`, res.status);
    const data = (await res.json()) as { data?: { task_id?: string } };
    if (!data.data?.task_id) throw new UpstreamError("tripo returned no task", 502);
    return json({ taskId: data.data.task_id });
  }
  const m = url.pathname.match(/^\/v1\/asset\/([A-Za-z0-9_-]{1,80})$/);
  if (req.method === "GET" && m) {
    const res = await f(`${base}/${m[1]}`, { headers: auth });
    if (!res.ok) throw new UpstreamError(`tripo ${res.status}`, res.status);
    const data = (await res.json()) as {
      data?: { status?: string; progress?: number; output?: { pbr_model?: string; model?: string } };
    };
    const d = data.data ?? {};
    return json({ status: d.status ?? "unknown", progress: d.progress ?? 0, modelUrl: d.output?.pbr_model ?? d.output?.model });
  }
  return json({ error: "not found" }, 404);
}

const handler = createHandler();
export default { fetch: (req: Request, env: Env) => handler(req, env) };
