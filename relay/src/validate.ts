// Validation and repair of model output.
// Models occasionally return out-of-range cells, unknown enum values, duplicate ids or
// overlong text. Instead of failing the whole world, we repair what we can, drop what we
// can't, and report every change in `issues` so it shows up in logs and tests.

import {
  ACTIONS, BIOMES, EVENT_KINDS, GRID, MAX_STRUCTURES, MAX_VILLAGERS, MOODS, STRUCTURE_KINDS,
  type Action, type Biome, type Cell, type EventKind, type Mood, type StructureKind, type StructurePlan,
  type TickRequest, type TickResponse, type TickVillager, type VillagerIntent, type VillagerPlan,
  type WorldEvent, type WorldSpec,
} from "./schema.ts";

export interface Validated<T> { value: T; issues: string[] }

const MAX_EVENTS = 6;
const HEX = /^#[0-9a-fA-F]{6}$/;
const DEFAULT_PALETTE = ["#2B2D42", "#8D99AE", "#EDF2F4", "#EF233C", "#F4A261"];

// C0 and C1 control characters, DEL, zero-width and bidi overrides, and the angle brackets that
// open rich text tags on the client (Unity TextMeshPro) and the data tags in our prompts.
const UNSAFE = /[\u0000-\u001f\u007f-\u009f\u200b-\u200f\u202a-\u202e\u2066-\u2069<>]/g;

/** Collapse whitespace and remove control characters and angle brackets. */
export function cleanText(s: string): string {
  return s.replace(/\s+/g, " ").replace(UNSAFE, "").trim();
}

function str(v: unknown, max: number, fallback = ""): string {
  if (typeof v !== "string") return fallback;
  const s = cleanText(v);
  if (!s) return fallback;
  return s.length > max ? s.slice(0, max - 1).trimEnd() + "…" : s;
}

function oneOf<T extends string>(v: unknown, allowed: readonly T[], fallback: T): T {
  if (typeof v === "string") {
    const lower = v.toLowerCase().trim() as T;
    if (allowed.includes(lower)) return lower;
  }
  return fallback;
}

function clampCell(v: unknown): { x: number; y: number } {
  const o = (v ?? {}) as Record<string, unknown>;
  const n = (k: string) => {
    const raw = Number(o[k]);
    return Number.isFinite(raw) ? Math.min(GRID - 1, Math.max(0, Math.round(raw))) : Math.floor(GRID / 2);
  };
  return { x: n("x"), y: n("y") };
}

function slug(s: string): string {
  return s.toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "").slice(0, 32) || "item";
}

export function validateWorldSpec(raw: unknown, seed: string): Validated<WorldSpec> {
  const issues: string[] = [];
  const o = (raw && typeof raw === "object" ? raw : {}) as Record<string, unknown>;

  const biome = oneOf<Biome>(o.biome, BIOMES, "meadow");
  if (biome !== o.biome) issues.push(`biome "${String(o.biome)}" replaced with "${biome}"`);

  let palette = Array.isArray(o.palette) ? o.palette.filter((c): c is string => typeof c === "string" && HEX.test(c)) : [];
  if (palette.length < 4) {
    issues.push("palette invalid, default used");
    palette = DEFAULT_PALETTE;
  }
  palette = palette.slice(0, 6);

  // Structures: unique ids, unique cells, known kinds.
  const usedIds = new Set<string>();
  const usedCells = new Set<string>();
  const structures: StructurePlan[] = [];
  for (const s of Array.isArray(o.structures) ? o.structures : []) {
    if (structures.length >= MAX_STRUCTURES) { issues.push("extra structures dropped"); break; }
    const so = (s ?? {}) as Record<string, unknown>;
    const name = str(so.name, 40);
    if (!name) { issues.push("structure without name dropped"); continue; }
    let id = slug(str(so.id, 32) || name);
    while (usedIds.has(id)) id = `${id}-2`;
    const cell = clampCell(so.cell);
    const key = `${cell.x},${cell.y}`;
    if (usedCells.has(key)) { issues.push(`structure "${name}" overlapped another and was dropped`); continue; }
    usedIds.add(id); usedCells.add(key);
    const kind = oneOf<StructureKind>(so.kind, STRUCTURE_KINDS, "house");
    const heroPrompt = str(so.heroPrompt, 160) || undefined;
    structures.push({ id, kind, name, cell, ...(heroPrompt ? { heroPrompt } : {}) });
  }
  if (structures.length === 0) {
    issues.push("no valid structures, added a hearth");
    structures.push({ id: "hearth", kind: "well", name: "The Hearth", cell: { x: 8, y: 8 } });
    usedIds.add("hearth");
  }

  const structureIds = structures.map((s) => s.id);
  const villagers: VillagerPlan[] = [];
  const villagerIds = new Set<string>();
  for (const v of Array.isArray(o.villagers) ? o.villagers : []) {
    if (villagers.length >= MAX_VILLAGERS) { issues.push("extra villagers dropped"); break; }
    const vo = (v ?? {}) as Record<string, unknown>;
    const name = str(vo.name, 24);
    if (!name) { issues.push("villager without name dropped"); continue; }
    let id = slug(str(vo.id, 24) || name);
    while (villagerIds.has(id) || usedIds.has(id)) id = `${id}-2`;
    villagerIds.add(id);
    let home = str(vo.home, 32);
    if (!structureIds.includes(home)) {
      home = structureIds[villagers.length % structureIds.length];
      issues.push(`villager "${name}" given home "${home}"`);
    }
    villagers.push({
      id, name, home,
      role: str(vo.role, 32, "villager"),
      personality: str(vo.personality, 120, "quiet and kind"),
      goal: str(vo.goal, 120, "keep the village thriving"),
    });
  }

  const events: WorldEvent[] = [];
  for (const e of Array.isArray(o.events) ? o.events : []) {
    if (events.length >= MAX_EVENTS) break;
    const eo = (e ?? {}) as Record<string, unknown>;
    const day = Math.max(1, Math.min(30, Math.round(Number(eo.day) || 1)));
    const kind = oneOf<EventKind>(eo.kind, EVENT_KINDS, "visitor");
    const description = str(eo.description, 160);
    if (description) events.push(eo.silent === true ? { day, kind, description, silent: true } : { day, kind, description });
  }
  events.sort((a, b) => a.day - b.day);

  const value: WorldSpec = {
    title: str(o.title, 48, "Untitled Isle"),
    seed: str(seed, 200),
    biome, palette, structures, villagers, events,
    openingLine: str(o.openingLine, 200, "A new world stirs in your hands."),
  };
  if (o.nocturnal === true) value.nocturnal = true;
  return { value, issues };
}

export function validateTick(raw: unknown, knownVillagers: string[]): Validated<TickResponse> {
  const issues: string[] = [];
  const o = (raw && typeof raw === "object" ? raw : {}) as Record<string, unknown>;
  const seen = new Set<string>();
  const intents: VillagerIntent[] = [];
  for (const i of Array.isArray(o.intents) ? o.intents : []) {
    const io = (i ?? {}) as Record<string, unknown>;
    const villagerId = str(io.villagerId, 32);
    if (!knownVillagers.includes(villagerId)) { issues.push(`intent for unknown villager "${villagerId}" dropped`); continue; }
    if (seen.has(villagerId)) { issues.push(`duplicate intent for "${villagerId}" dropped`); continue; }
    seen.add(villagerId);
    const action = oneOf<Action>(io.action, ACTIONS, "rest");
    const mood = oneOf<Mood>(io.mood, MOODS, "calm");
    const target = str(io.target, 40) || undefined;
    const say = str(io.say, 60) || undefined;
    intents.push({
      villagerId, action, mood,
      thought: str(io.thought, 160, "…"),
      ...(target ? { target } : {}),
      ...(say ? { say } : {}),
    });
  }
  // Every villager always gets an intent so the simulation never stalls.
  for (const id of knownVillagers) {
    if (!seen.has(id)) {
      intents.push({ villagerId: id, action: "rest", mood: "calm", thought: "Taking a quiet moment." });
      issues.push(`villager "${id}" had no intent, resting`);
    }
  }
  const chronicle = str(o.chronicle, 200) || undefined;
  return { value: { intents, ...(chronicle ? { chronicle } : {}) }, issues };
}

// Validation of client requests.
// Unlike model output, a bad request is rejected outright (400) rather than repaired: the client
// is ours, so anything malformed or oversized is a bug or abuse, and the model never sees it.

/**
 * A villager on a tick with the live story state the offline brain keeps: what the giant asked them to do this
 * turn (agenda, plain text) and how far along their goal they are (progress, 0..1). Both are optional, and
 * kept here rather than in schema.ts so older clients that never send them stay valid.
 */
export interface TickVillagerLive extends TickVillager {
  agenda?: string;
  progress?: number;
}

export const TICK_LIMITS = {
  villagers: MAX_VILLAGERS,
  structures: MAX_STRUCTURES,
  memoriesPerVillager: 12,
  recentEvents: 16,
  recentChronicle: 8,
  text: 200,
  maxDay: 100_000,
} as const;

const ID = /^[A-Za-z0-9_-]{1,64}$/;

export type Checked<T> = { ok: true; value: T } | { ok: false; error: string };

class RequestError extends Error {}

function fail(message: string): never { throw new RequestError(message); }

function isObject(v: unknown): v is Record<string, unknown> {
  return typeof v === "object" && v !== null && !Array.isArray(v);
}

function text(v: unknown, path: string, optional = false): string {
  if (v === undefined && optional) return "";
  if (typeof v !== "string") fail(`${path} must be a string`);
  if (v.length > TICK_LIMITS.text) fail(`${path} is longer than ${TICK_LIMITS.text} characters`);
  return v;
}

function id(v: unknown, path: string): string {
  if (typeof v !== "string" || !ID.test(v)) fail(`${path} must be a short id (letters, digits, - or _)`);
  return v;
}

function list(v: unknown, path: string, max: number): unknown[] {
  if (v === undefined) return [];
  if (!Array.isArray(v)) fail(`${path} must be an array`);
  if (v.length > max) fail(`${path} has more than ${max} entries`);
  return v;
}

function texts(v: unknown, path: string, max: number): string[] {
  return list(v, path, max).map((t, i) => text(t, `${path}[${i}]`));
}

function cell(v: unknown, path: string): Cell {
  if (!isObject(v)) fail(`${path} must be an object`);
  const n = (k: "x" | "y") => {
    const c = v[k];
    if (typeof c !== "number" || !Number.isInteger(c) || c < 0 || c >= GRID) fail(`${path}.${k} must be 0 to ${GRID - 1}`);
    return c;
  };
  return { x: n("x"), y: n("y") };
}

/** Check a /v1/tick body. Returns a normalised copy with defaults filled in, or a short error. */
export function validateTickRequest(raw: unknown): Checked<TickRequest> {
  try {
    if (!isObject(raw)) fail("body must be a JSON object");
    const w = raw.world;
    if (!isObject(w)) fail("world must be an object");

    if (!Array.isArray(w.structures)) fail("world.structures must be an array");
    if (!Array.isArray(w.villagers)) fail("world.villagers must be an array");
    if (w.villagers.length === 0) fail("world.villagers must not be empty");

    const structures: StructurePlan[] = list(w.structures, "world.structures", MAX_STRUCTURES).map((s, i) => {
      const p = `world.structures[${i}]`;
      if (!isObject(s)) fail(`${p} must be an object`);
      return {
        id: id(s.id, `${p}.id`),
        kind: oneOf<StructureKind>(text(s.kind, `${p}.kind`), STRUCTURE_KINDS, "house"),
        name: text(s.name, `${p}.name`),
        cell: cell(s.cell, `${p}.cell`),
      };
    });

    const ids = new Set<string>();
    const villagers: TickVillagerLive[] = list(w.villagers, "world.villagers", MAX_VILLAGERS).map((v, i) => {
      const p = `world.villagers[${i}]`;
      if (!isObject(v)) fail(`${p} must be an object`);
      const vid = id(v.id, `${p}.id`);
      if (ids.has(vid)) fail(`${p}.id is a duplicate`);
      ids.add(vid);
      const home = text(v.home, `${p}.home`, true);
      if (home) id(home, `${p}.home`);
      const at = v.cell ?? v.position;
      const thought = text(v.thought, `${p}.thought`, true);
      const agenda = text(v.agenda, `${p}.agenda`, true);
      const progress = v.progress;
      if (progress !== undefined && (typeof progress !== "number" || !Number.isFinite(progress) || progress < 0 || progress > 1)) {
        fail(`${p}.progress must be a number from 0 to 1`);
      }
      return {
        id: vid,
        name: text(v.name, `${p}.name`),
        role: text(v.role, `${p}.role`, true),
        personality: text(v.personality, `${p}.personality`, true),
        goal: text(v.goal, `${p}.goal`, true),
        home,
        ...(at !== undefined && at !== null ? { cell: cell(at, `${p}.${v.cell != null ? "cell" : "position"}`) } : {}),
        ...(thought ? { thought } : {}),
        ...(agenda ? { agenda } : {}),
        ...(typeof progress === "number" ? { progress } : {}),
      };
    });

    const day = raw.day;
    if (typeof day !== "number" || !Number.isFinite(day) || day < 0 || day > TICK_LIMITS.maxDay) {
      fail(`day must be a number from 0 to ${TICK_LIMITS.maxDay}`);
    }
    const hour = raw.hour;
    if (typeof hour !== "number" || !Number.isFinite(hour) || hour < 0 || hour > 24) fail("hour must be a number from 0 to 24");

    const memories: Record<string, string[]> = {};
    if (raw.memories !== undefined) {
      if (!isObject(raw.memories)) fail("memories must be an object");
      const keys = Object.keys(raw.memories);
      if (keys.length > MAX_VILLAGERS) fail(`memories has more than ${MAX_VILLAGERS} villagers`);
      for (const k of keys) {
        const lines = texts(raw.memories[k], "memories[villager]", TICK_LIMITS.memoriesPerVillager);
        if (ids.has(k)) memories[k] = lines;
      }
    }

    const faith = text(raw.faith, "faith", true);
    const recent = texts(raw.recent, "recent", TICK_LIMITS.recentChronicle);
    const value: TickRequest = {
      world: {
        title: text(w.title, "world.title", true),
        biome: oneOf<Biome>(text(w.biome, "world.biome", true), BIOMES, "meadow"),
        structures,
        villagers,
      },
      day, hour, memories,
      recentEvents: texts(raw.recentEvents, "recentEvents", TICK_LIMITS.recentEvents),
      ...(faith ? { faith } : {}),
      ...(recent.length ? { recent } : {}),
    };
    return { ok: true, value };
  } catch (e) {
    if (e instanceof RequestError) return { ok: false, error: e.message };
    throw e;
  }
}
