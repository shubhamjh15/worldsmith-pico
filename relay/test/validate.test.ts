import { test } from "node:test";
import assert from "node:assert/strict";
import { validateTick, validateWorldSpec } from "../src/validate.ts";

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
