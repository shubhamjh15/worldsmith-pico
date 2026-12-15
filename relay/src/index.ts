// Worldsmith Relay: a tiny serverless backend (Cloudflare Workers compatible).
// It keeps API keys off the headset, validates every model response, and rate limits clients.
//
// Routes
//   POST /v1/world        { seed }                  -> { world, issues }
//   POST /v1/tick         TickRequest               -> { intents, chronicle?, issues }
// Errors are { error } with a short message: 400 bad input, 401 bad key, 413 body over 32 KB,
// 429 rate limited, 502 upstream failed, 504 upstream timed out. Internal details are only logged.
//   POST /v1/asset        { prompt }                -> { taskId }
//   GET  /v1/asset/:id                              -> { status, progress, modelUrl? }
//   GET  /health                                    -> { ok: true }

import { DIRECTOR_SYSTEM, TICK_SYSTEM, TICK_TOOL, WORLD_TOOL, delimit, tickUserMessage } from "./prompts.ts";
import { cleanText, validateTick, validateTickRequest, validateWorldSpec } from "./validate.ts";

/** Same limits as the headset (SeedText in Worldsmith.Core.Flow). */
export const SEED_MIN = 8;
export const SEED_MAX = 140;

/** Largest request body accepted, in bytes. A full tick is a few KB. */
export const MAX_BODY_BYTES = 32 * 1024;

/** How long an upstream call (Anthropic or Tripo) may take before the client gets a 504. */
export const UPSTREAM_TIMEOUT_MS = 40_000;

/** A village tick is short, and the app stops waiting after 6 seconds, so the relay stops there too. */
export const TICK_TIMEOUT_MS = 6_000;

/** Cloudflare Workers Rate Limiting binding. Typed loosely so the relay runs without it. */
export interface RateLimitBinding {
  limit(options: { key: string }): Promise<{ success: boolean }>;
}

export interface Env {
  ANTHROPIC_API_KEY: string;
  TRIPO_API_KEY?: string;
  /** Shared secret baked into the client build; not a real security boundary, just abuse friction. */
  CLIENT_KEY: string;
  DIRECTOR_MODEL?: string;
  TICK_MODEL?: string;
  /** Optional [[unsafe.bindings]] ratelimit binding; the in-memory limiter is the fallback. */
  RATE_LIMITER?: RateLimitBinding;
}

type Fetch = typeof fetch;

const JSON_HEADERS = { "content-type": "application/json; charset=utf-8" };

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: JSON_HEADERS });
}

/**
 * Fixed-window limiter per key. In-memory per isolate, so it is only a fallback for the Workers
 * Rate Limiting binding. Old windows are swept once per window, and the map never holds more than
 * maxKeys entries, so a flood of distinct IPs cannot grow it without bound.
 */
export class RateLimiter {
  private hits = new Map<string, { window: number; count: number }>();
  private limit: number;
  private windowMs: number;
  private now: () => number;
  private maxKeys: number;
  private sweptWindow = -1;
  constructor(limit: number, windowMs: number, now: () => number = Date.now, maxKeys = 10_000) {
    this.limit = limit; this.windowMs = windowMs; this.now = now; this.maxKeys = maxKeys;
  }
  get size(): number { return this.hits.size; }
  allow(key: string): boolean {
    const w = Math.floor(this.now() / this.windowMs);
    if (w !== this.sweptWindow) {
      for (const [k, v] of this.hits) if (v.window !== w) this.hits.delete(k);
      this.sweptWindow = w;
    }
    const cur = this.hits.get(key);
    if (cur) { cur.count += 1; return cur.count <= this.limit; }
    // Map keeps insertion order, so the first entries are the oldest keys of this window.
    while (this.hits.size >= this.maxKeys) this.hits.delete(this.hits.keys().next().value!);
    this.hits.set(key, { window: w, count: 1 });
    return true;
  }
}

/** Compare two strings in time that depends only on their lengths, not on where they differ. */
export function safeEqual(a: string, b: string): boolean {
  const enc = new TextEncoder();
  const x = enc.encode(a);
  const y = enc.encode(b);
  let diff = x.length ^ y.length;
  for (let i = 0; i < Math.max(x.length, y.length); i++) diff |= (x[i] ?? 0) ^ (y[i] ?? 0);
  return diff === 0;
}

class UpstreamError extends Error {
  status: number;
  constructor(message: string, status: number) { super(message); this.status = status; }
}

class BodyTooLarge extends Error {}

/** AbortSignal.timeout rejects with a DOMException named TimeoutError. */
function isTimeout(e: unknown): boolean {
  return typeof e === "object" && e !== null && (e as { name?: unknown }).name === "TimeoutError";
}

/** Read the body as text, refusing anything over MAX_BODY_BYTES without buffering all of it. */
async function readBody(req: Request): Promise<string> {
  const declared = Number(req.headers.get("content-length") ?? "0");
  if (declared > MAX_BODY_BYTES) throw new BodyTooLarge();
  if (!req.body) return "";
  const reader = req.body.getReader();
  const chunks: Uint8Array[] = [];
  let size = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    size += value.byteLength;
    if (size > MAX_BODY_BYTES) { await reader.cancel().catch(() => {}); throw new BodyTooLarge(); }
    chunks.push(value);
  }
  const all = new Uint8Array(size);
  let at = 0;
  for (const c of chunks) { all.set(c, at); at += c.byteLength; }
  return new TextDecoder().decode(all);
}

/** Parse a JSON body; anything that is not valid JSON becomes undefined. */
async function readJson(req: Request): Promise<unknown> {
  const text = await readBody(req);
  try { return JSON.parse(text); } catch { return undefined; }
}

function field(body: unknown, key: string): unknown {
  return body && typeof body === "object" && !Array.isArray(body) ? (body as Record<string, unknown>)[key] : undefined;
}

async function upstreamJson<T>(res: Response, who: string): Promise<T> {
  try { return (await res.json()) as T; } catch (e) {
    if (isTimeout(e)) throw e;
    throw new UpstreamError(`${who} returned invalid json`, 502);
  }
}

async function callClaude(
  env: Env, f: Fetch, timeoutMs: number, model: string, system: string, tool: { name: string }, user: string, maxTokens: number,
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
    signal: AbortSignal.timeout(timeoutMs),
  });
  if (!res.ok) throw new UpstreamError(`claude ${res.status}`, res.status);
  const data = await upstreamJson<{ content?: Array<{ type: string; name?: string; input?: unknown }> }>(res, "claude");
  const block = data.content?.find((b) => b.type === "tool_use" && b.name === tool.name);
  if (!block) throw new UpstreamError("claude returned no tool call", 502);
  return block.input;
}

export interface HandlerOptions {
  fetch?: Fetch;
  limiter?: RateLimiter;
  /** Upstream timeout; tests shorten it. */
  timeoutMs?: number;
  /** Upstream timeout for village ticks; defaults to the shorter of TICK_TIMEOUT_MS and timeoutMs. */
  tickTimeoutMs?: number;
  /** Where internal error details go. They are never sent to clients. */
  log?: (message: string) => void;
}

export function createHandler(opts: HandlerOptions = {}) {
  const f = opts.fetch ?? fetch;
  const limiter = opts.limiter ?? new RateLimiter(60, 60_000);
  const timeoutMs = opts.timeoutMs ?? UPSTREAM_TIMEOUT_MS;
  const tickTimeoutMs = opts.tickTimeoutMs ?? Math.min(timeoutMs, TICK_TIMEOUT_MS);
  const log = opts.log ?? ((m: string) => console.error(m));

  async function allowed(env: Env, key: string): Promise<boolean> {
    if (env.RATE_LIMITER) {
      try { return (await env.RATE_LIMITER.limit({ key })).success; } catch (e) {
        log(`rate limiter binding failed, using in-memory: ${e instanceof Error ? e.message : String(e)}`);
      }
    }
    return limiter.allow(key);
  }

  return async function handle(req: Request, env: Env): Promise<Response> {
    const url = new URL(req.url);
    if (url.pathname === "/health") return json({ ok: true });

    // Fail closed: with no CLIENT_KEY configured, nothing but /health is served.
    const key = req.headers.get("x-worldsmith-key") ?? "";
    if (!env.CLIENT_KEY || !key || !safeEqual(key, env.CLIENT_KEY)) return json({ error: "unauthorized" }, 401);
    if (!(await allowed(env, `ip:${req.headers.get("cf-connecting-ip") ?? "local"}`))) return json({ error: "slow down" }, 429);

    try {
      if (req.method === "POST" && url.pathname === "/v1/world") {
        const raw = field(await readJson(req), "seed");
        const seed = typeof raw === "string" ? raw.replace(/\s+/g, " ").trim() : "";
        if (!seed) return json({ error: "seed required" }, 400);
        if (seed.length < SEED_MIN || seed.length > SEED_MAX) {
          return json({ error: `seed must be ${SEED_MIN} to ${SEED_MAX} characters` }, 400);
        }
        const out = await callClaude(env, f, timeoutMs, env.DIRECTOR_MODEL ?? "claude-sonnet-5-5", DIRECTOR_SYSTEM, WORLD_TOOL,
          `Seed from the player: ${delimit("seed", seed, SEED_MAX)}`, 4000);
        const { value, issues } = validateWorldSpec(out, seed);
        return json({ world: value, issues });
      }

      if (req.method === "POST" && url.pathname === "/v1/tick") {
        const checked = validateTickRequest(await readJson(req));
        if (!checked.ok) return json({ error: checked.error }, 400);
        const body = checked.value;
        const ids = body.world.villagers.map((v) => v.id);
        const out = await callClaude(env, f, tickTimeoutMs, env.TICK_MODEL ?? "claude-haiku-5-5", TICK_SYSTEM, TICK_TOOL,
          tickUserMessage(body), 1500);
        const { value, issues } = validateTick(out, ids);
        return json({ ...value, issues });
      }

      if (url.pathname.startsWith("/v1/asset")) {
        if (!env.TRIPO_API_KEY) return json({ error: "asset generation not configured" }, 503);
        return await handleAsset(req, url, env, f, timeoutMs);
      }

      return json({ error: "not found" }, 404);
    } catch (e) {
      if (e instanceof BodyTooLarge) return json({ error: "request too large" }, 413);
      const detail = e instanceof Error ? `${e.name}: ${e.message}` : String(e);
      log(`${req.method} ${url.pathname} failed: ${detail}`);
      if (isTimeout(e)) return json({ error: "upstream timed out" }, 504);
      if (e instanceof UpstreamError) return json({ error: "upstream failed" }, e.status === 429 ? 429 : 502);
      return json({ error: "internal error" }, 500);
    }
  };
}

// Tripo text-to-3D. Endpoint shapes follow Tripo's public v2 OpenAPI; re-check them against
// the current docs when the hackathon credits arrive.
async function handleAsset(req: Request, url: URL, env: Env, f: Fetch, timeoutMs: number): Promise<Response> {
  const base = "https://api.tripo3d.ai/v2/openapi/task";
  const auth = { authorization: `Bearer ${env.TRIPO_API_KEY}`, "content-type": "application/json" };
  if (req.method === "POST" && url.pathname === "/v1/asset") {
    const raw = field(await readJson(req), "prompt");
    const prompt = typeof raw === "string" ? cleanText(raw).slice(0, 300) : "";
    if (!prompt) return json({ error: "prompt required" }, 400);
    const res = await f(base, {
      method: "POST", headers: auth,
      body: JSON.stringify({ type: "text_to_model", prompt: `${prompt}, stylized low poly game asset, clean silhouette` }),
      signal: AbortSignal.timeout(timeoutMs),
    });
    if (!res.ok) throw new UpstreamError(`tripo ${res.status}`, res.status);
    const data = await upstreamJson<{ data?: { task_id?: string } }>(res, "tripo");
    if (!data.data?.task_id) throw new UpstreamError("tripo returned no task", 502);
    return json({ taskId: data.data.task_id });
  }
  const m = url.pathname.match(/^\/v1\/asset\/([A-Za-z0-9_-]{1,80})$/);
  if (req.method === "GET" && m) {
    const res = await f(`${base}/${m[1]}`, { headers: auth, signal: AbortSignal.timeout(timeoutMs) });
    if (!res.ok) throw new UpstreamError(`tripo ${res.status}`, res.status);
    const data = await upstreamJson<{
      data?: { status?: string; progress?: number; output?: { pbr_model?: string; model?: string } };
    }>(res, "tripo");
    const d = data.data ?? {};
    return json({ status: d.status ?? "unknown", progress: d.progress ?? 0, modelUrl: d.output?.pbr_model ?? d.output?.model });
  }
  return json({ error: "not found" }, 404);
}

const handler = createHandler();
export default { fetch: (req: Request, env: Env) => handler(req, env) };
