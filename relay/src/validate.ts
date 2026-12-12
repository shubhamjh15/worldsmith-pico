// Validation and repair of model output.
// Models occasionally return out-of-range cells, unknown enum values, duplicate ids or
// overlong text. Instead of failing the whole world, we repair what we can, drop what we
// can't, and report every change in `issues` so it shows up in logs and tests.

import {
  ACTIONS, BIOMES, GRID, MOODS, STRUCTURE_KINDS,
  type Action, type Biome, type Mood, type StructureKind, type StructurePlan,
  type TickResponse, type VillagerIntent, type VillagerPlan, type WorldEvent, type WorldSpec,
} from "./schema.ts";

export interface Validated<T> { value: T; issues: string[] }

const MAX_STRUCTURES = 14;
const MAX_VILLAGERS = 8;
const MAX_EVENTS = 6;
const HEX = /^#[0-9a-fA-F]{6}$/;
const DEFAULT_PALETTE = ["#2B2D42", "#8D99AE", "#EDF2F4", "#EF233C", "#F4A261"];

function str(v: unknown, max: number, fallback = ""): string {
  if (typeof v !== "string") return fallback;
  const s = v.replace(/\s+/g, " ").trim();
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

  const KINDS: WorldEvent["kind"][] = ["storm", "eruption", "festival", "drought", "visitor", "discovery"];
  const events: WorldEvent[] = [];
  for (const e of Array.isArray(o.events) ? o.events : []) {
    if (events.length >= MAX_EVENTS) break;
    const eo = (e ?? {}) as Record<string, unknown>;
    const day = Math.max(1, Math.min(30, Math.round(Number(eo.day) || 1)));
    const kind = oneOf(eo.kind, KINDS, "visitor");
    const description = str(eo.description, 160);
    if (description) events.push({ day, kind, description });
  }
  events.sort((a, b) => a.day - b.day);

  const value: WorldSpec = {
    title: str(o.title, 48, "Untitled Isle"),
    seed: str(seed, 200),
    biome, palette, structures, villagers, events,
    openingLine: str(o.openingLine, 200, "A new world stirs in your hands."),
  };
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
