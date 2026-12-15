import { test } from "node:test";
import assert from "node:assert/strict";
import { validateTick, validateTickRequest, validateWorldSpec } from "../src/validate.ts";
import { EVENT_KINDS } from "../src/schema.ts";
import { WORLD_TOOL } from "../src/prompts.ts";

const good = {
  title: "Emberhook Bay",
  biome: "volcanic",
  palette: ["#1D1A2F", "#F25F5C", "#FFE066", "#247BA0", "#70C1B3"],
  structures: [
    { id: "forge", kind: "workshop", name: "Old Forge", cell: { x: 4, y: 5 }, heroPrompt: "an iron anvil shaped like a sleeping dragon" },
    { id: "dock", kind: "dock", name: "Ash Pier", cell: { x: 12, y: 3 } },
  ],
  villagers: [
    { id: "mira", name: "Mira", role: "smith", personality: "stubborn and warm", goal: "forge a bell", home: "forge" },
    { id: "tobi", name: "Tobi", role: "fisher", personality: "anxious joker", goal: "catch the glowing eel", home: "dock" },
  ],
  events: [{ day: 5, kind: "eruption", description: "The mountain coughs ash." }, { day: 2, kind: "festival", description: "Lantern night." }],
  openingLine: "Hello, giant.",
};

test("a valid world passes without issues and events are sorted", () => {
  const { value, issues } = validateWorldSpec(good, "volcano fishing village");
  assert.deepEqual(issues, []);
  assert.equal(value.structures.length, 2);
  assert.deepEqual(value.events.map((e) => e.day), [2, 5]);
  assert.equal(value.seed, "volcano fishing village");
});

test("night towns and silent events survive validation; anything but true is dropped", () => {
  const night = validateWorldSpec({ ...good, nocturnal: true,
    events: [{ day: 3, kind: "festival", description: "A vigil kept in silence.", silent: true },
      { day: 4, kind: "festival", description: "Songs at the pier.", silent: "yes" }] }, "a town that wakes at night");
  assert.equal(night.value.nocturnal, true);
  assert.equal(night.value.events[0].silent, true);
  assert.equal("silent" in night.value.events[1], false);
  const day = validateWorldSpec({ ...good, nocturnal: "true" }, "volcano fishing village");
  assert.equal("nocturnal" in day.value, false);
});

test("bad values are repaired, not fatal", () => {
  const { value, issues } = validateWorldSpec({
    ...good,
    biome: "Lava World",
    palette: ["red"],
    structures: [
      { id: "a", kind: "castle", name: "Keep", cell: { x: 99, y: -4 } },
      { id: "a", kind: "house", name: "Hut", cell: { x: 3, y: 3 } },
      { id: "c", kind: "house", name: "Clash", cell: { x: 3, y: 3 } },
      { kind: "house", cell: { x: 1, y: 1 } },
    ],
    villagers: [{ id: "x", name: "Ana", home: "nowhere" }],
  }, "s");
  assert.equal(value.biome, "meadow");
  assert.equal(value.palette.length, 5);
  assert.deepEqual(value.structures[0].cell, { x: 15, y: 0 });
  assert.equal(value.structures[0].kind, "house");
  assert.equal(value.structures[1].id, "a-2");
  assert.equal(value.structures.length, 2, "overlap and nameless are dropped");
  assert.equal(value.villagers[0].home, "a");
  assert.equal(value.villagers[0].role, "villager");
  assert.ok(issues.length >= 5);
});

test("garbage input still yields a playable world", () => {
  const { value } = validateWorldSpec("not json at all", "seed");
  assert.equal(value.structures.length, 1);
  assert.equal(value.title, "Untitled Isle");
});

test("long text is trimmed", () => {
  const { value } = validateWorldSpec({ ...good, title: "x".repeat(500) }, "s");
  assert.ok(value.title.length <= 48);
});

test("tick: every villager gets exactly one intent", () => {
  const { value, issues } = validateTick({
    intents: [
      { villagerId: "mira", action: "BUILD", target: "forge", mood: "proud", thought: "The bell will sing." },
      { villagerId: "mira", action: "rest", mood: "calm", thought: "dup" },
      { villagerId: "ghost", action: "walk", mood: "calm", thought: "boo" },
    ],
    chronicle: "Mira began the bell.",
  }, ["mira", "tobi"]);
  assert.equal(value.intents.length, 2);
  assert.equal(value.intents[0].action, "build");
  assert.equal(value.intents[1].villagerId, "tobi");
  assert.equal(value.intents[1].action, "rest");
  assert.equal(value.chronicle, "Mira began the bell.");
  assert.equal(issues.length, 3);
});

test("tick: unknown enums fall back safely", () => {
  const { value } = validateTick({ intents: [{ villagerId: "tobi", action: "explode", mood: "hangry", thought: 4 }] }, ["tobi"]);
  assert.deepEqual(value.intents[0], { villagerId: "tobi", action: "rest", mood: "calm", thought: "…" });
});

test("model text cannot inject rich text tags or control characters", () => {
  const { value } = validateWorldSpec({
    ...good,
    title: "<color=red>Doom</color> Isle",
    openingLine: "Hi\u0000 <b>giant</b>\u0007‮!",
    villagers: [{ ...good.villagers[0], name: "<sprite=0>Mira", personality: "warm\u0085 <size=200>LOUD" }, good.villagers[1]],
  }, "seed <i>x</i>");
  assert.equal(value.title, "color=redDoom/color Isle");
  assert.equal(value.openingLine, "Hi bgiant/b!");
  assert.equal(value.villagers[0].name, "sprite=0Mira");
  assert.equal(value.villagers[0].personality, "warm size=200LOUD");
  assert.equal(value.seed, "seed ix/i");
  const tick = validateTick({ intents: [{ villagerId: "mira", action: "talk", mood: "calm", thought: "<link=x>hi</link>", say: "<<>>" }],
    chronicle: "<u>Day</u>\u001b[31m" }, ["mira"]);
  assert.equal(tick.value.intents[0].thought, "link=xhi/link");
  assert.equal(tick.value.intents[0].say, undefined, "a say that is only brackets is dropped");
  assert.equal(tick.value.chronicle, "uDay/u[31m");
  for (const s of [value.title, value.openingLine, tick.value.intents[0].thought]) assert.doesNotMatch(s, /[<>\u0000-\u001f]/);
});

test("event kinds have one source of truth", () => {
  assert.deepEqual(WORLD_TOOL.input_schema.properties.events.items.properties.kind.enum, [...EVENT_KINDS]);
  const { value } = validateWorldSpec({ ...good, events: EVENT_KINDS.map((kind, i) => ({ day: i + 1, kind, description: "d" })) }, "s");
  assert.deepEqual(value.events.map((e) => e.kind), [...EVENT_KINDS]);
});

test("tick request: a valid body is normalised with defaults", () => {
  const r = validateTickRequest({
    world: { title: "Isle", biome: "MEADOW", structures: [{ id: "well", kind: "castle", name: "Well", cell: { x: 1, y: 2 } }],
      villagers: [{ id: "ana", name: "Ana" }] },
    day: 3, hour: 8.5,
  });
  assert.ok(r.ok);
  assert.equal(r.value.world.biome, "meadow");
  assert.equal(r.value.world.structures[0].kind, "house");
  assert.deepEqual(r.value.world.villagers[0], { id: "ana", name: "Ana", role: "", personality: "", goal: "", home: "" });
  assert.deepEqual(r.value.recentEvents, []);
  assert.deepEqual(r.value.memories, {});
  assert.equal("faith" in r.value, false);
});

test("tick request: errors are short and never echo client text", () => {
  const r = validateTickRequest({
    world: { title: "t", biome: "meadow", structures: [], villagers: [{ id: "ana", name: "Ana" }] },
    day: 1, hour: 1, memories: { "<script>": ["x".repeat(201)] },
  });
  assert.ok(!r.ok);
  assert.doesNotMatch(r.error, /script/);
  assert.ok(r.error.length < 120);
  const dup = validateTickRequest({ world: { structures: [], villagers: [{ id: "a", name: "A" }, { id: "a", name: "B" }] }, day: 1, hour: 1 });
  assert.ok(!dup.ok);
  const cell = validateTickRequest({ world: { structures: [], villagers: [{ id: "a", name: "A", cell: { x: 16, y: 0 } }] }, day: 1, hour: 1 });
  assert.ok(!cell.ok);
});

test("tick request: memories for unknown villagers are dropped", () => {
  const r = validateTickRequest({ world: { structures: [], villagers: [{ id: "a", name: "A" }] }, day: 1, hour: 1,
    memories: { a: ["one"], ghost: ["two"] } });
  assert.ok(r.ok);
  assert.deepEqual(r.value.memories, { a: ["one"] });
});
