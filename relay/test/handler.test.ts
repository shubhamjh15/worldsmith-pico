import { test } from "node:test";
import assert from "node:assert/strict";
import { createHandler, RateLimiter, type Env } from "../src/index.ts";

const env: Env = { ANTHROPIC_API_KEY: "sk-test", CLIENT_KEY: "client", TRIPO_API_KEY: "tripo" };

function fakeClaude(input: unknown, calls: Array<{ url: string; body: any }> = []) {
  return (async (url: string | URL | Request, init?: RequestInit) => {
    calls.push({ url: String(url), body: init?.body ? JSON.parse(String(init.body)) : null });
    return new Response(JSON.stringify({ content: [{ type: "tool_use", name: (calls.at(-1)!.body.tool_choice?.name), input }] }), { status: 200 });
  }) as typeof fetch;
}

const req = (path: string, body?: unknown, key = "client") =>
  new Request(`https://relay.test${path}`, {
    method: body === undefined ? "GET" : "POST",
    headers: { "x-worldsmith-key": key, "content-type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });

test("health needs no key", async () => {
  const res = await createHandler()(new Request("https://relay.test/health"), env);
  assert.equal(res.status, 200);
});

test("wrong client key is rejected", async () => {
  const res = await createHandler({ fetch: fakeClaude({}) })(req("/v1/world", { seed: "x" }, "nope"), env);
  assert.equal(res.status, 401);
});

test("world route calls the director with a forced tool and validates", async () => {
  const calls: Array<{ url: string; body: any }> = [];
  const h = createHandler({ fetch: fakeClaude({ title: "Isle", biome: "jungle", structures: [], villagers: [] }, calls) });
  const res = await h(req("/v1/world", { seed: "a jungle temple of frogs" }), env);
  assert.equal(res.status, 200);
  const data = await res.json() as any;
  assert.equal(data.world.biome, "jungle");
  assert.equal(data.world.structures.length, 1, "validator adds a hearth");
  assert.equal(calls[0].url, "https://api.anthropic.com/v1/messages");
  assert.equal(calls[0].body.tool_choice.name, "create_world");
  assert.match(calls[0].body.messages[0].content, /frogs/);
});

test("world route requires a seed", async () => {
  const res = await createHandler({ fetch: fakeClaude({}) })(req("/v1/world", {}), env);
  assert.equal(res.status, 400);
});

test("world route rejects seeds outside the headset's limits", async () => {
  const calls: Array<{ url: string; body: any }> = [];
  const h = createHandler({ fetch: fakeClaude({}, calls) });
  assert.equal((await h(req("/v1/world", { seed: "tiny" }), env)).status, 400);
  assert.equal((await h(req("/v1/world", { seed: "a".repeat(141) }), env)).status, 400);
  assert.equal(calls.length, 0, "no model call for a bad seed");
});

test("world route collapses whitespace in the seed", async () => {
  const calls: Array<{ url: string; body: any }> = [];
  const h = createHandler({ fetch: fakeClaude({ title: "Isle", biome: "meadow", structures: [], villagers: [] }, calls) });
  await h(req("/v1/world", { seed: "  a   windmill\n on a  hill  " }), env);
  assert.match(calls[0].body.messages[0].content, /"a windmill on a hill"/);
});

test("tick route fills missing intents", async () => {
  const h = createHandler({ fetch: fakeClaude({ intents: [] }) });
  const world = { title: "Isle", biome: "meadow", structures: [{ id: "well", kind: "well", name: "Well", cell: { x: 1, y: 1 } }],
    villagers: [{ id: "ana", name: "Ana", role: "r", personality: "p", goal: "g", home: "well" }] };
  const res = await h(req("/v1/tick", { world, day: 1, hour: 8, recentEvents: [], memories: {} }), env);
  const data = await res.json() as any;
  assert.equal(data.intents.length, 1);
  assert.equal(data.intents[0].villagerId, "ana");
});

test("upstream failure becomes 502, not a crash", async () => {
  const h = createHandler({ fetch: (async () => new Response("boom", { status: 500 })) as typeof fetch });
  const res = await h(req("/v1/world", { seed: "a quiet fishing village" }), env);
  assert.equal(res.status, 502);
});

test("rate limiter blocks after the limit within a window", () => {
  let t = 0;
  const rl = new RateLimiter(2, 1000, () => t);
  assert.ok(rl.allow("k")); assert.ok(rl.allow("k")); assert.ok(!rl.allow("k"));
  t = 1000;
  assert.ok(rl.allow("k"));
});

test("asset route is off without a Tripo key", async () => {
  const res = await createHandler({ fetch: fakeClaude({}) })(req("/v1/asset", { prompt: "a bell" }), { ...env, TRIPO_API_KEY: undefined });
  assert.equal(res.status, 503);
});
