// Shared data contracts between the Unity client and the relay.
// The Unity side mirrors these in unity/Assets/Worldsmith/Core/WorldSpec.cs.
// Every AI response is validated against these shapes before it reaches a headset.

export const BIOMES = ["meadow", "volcanic", "tundra", "desert", "jungle", "archipelago", "crystal"] as const;
export type Biome = (typeof BIOMES)[number];

export const STRUCTURE_KINDS = [
  "house", "workshop", "farm", "well", "tower", "temple", "market", "dock", "bridge", "monument",
] as const;
export type StructureKind = (typeof STRUCTURE_KINDS)[number];

export const ACTIONS = ["walk", "build", "gather", "talk", "rest", "celebrate", "flee", "pray", "trade"] as const;
export type Action = (typeof ACTIONS)[number];

export const MOODS = ["joyful", "calm", "curious", "worried", "afraid", "angry", "proud"] as const;
export type Mood = (typeof MOODS)[number];

export const EVENT_KINDS = ["storm", "eruption", "festival", "drought", "visitor", "discovery"] as const;
export type EventKind = (typeof EVENT_KINDS)[number];

/** Island grid is GRID x GRID cells; positions are integer cell coordinates. */
export const GRID = 16;

/** Size limits shared by the world validator and the tick request check. */
export const MAX_STRUCTURES = 14;
export const MAX_VILLAGERS = 8;

export interface Cell { x: number; y: number }

export interface StructurePlan {
  id: string;
  kind: StructureKind;
  name: string;
  cell: Cell;
  /** Optional text prompt for a generated hero model (Tripo). Absent = use the hand-made kit. */
  heroPrompt?: string;
}

export interface VillagerPlan {
  id: string;
  name: string;
  role: string;
  personality: string;
  goal: string;
  home: string; // structure id
}

export interface WorldEvent {
  /** Simulation day on which the event starts. */
  day: number;
  kind: EventKind;
  description: string;
  /** The village keeps this event without talking about it ("a vigil kept in silence"). */
  silent?: boolean;
}

export interface WorldSpec {
  title: string;
  seed: string;
  biome: Biome;
  palette: string[]; // 4-6 hex colors, used to restyle generated models
  structures: StructurePlan[];
  villagers: VillagerPlan[];
  events: WorldEvent[];
  openingLine: string;
  /** A night town: the village wakes at dusk and sleeps by day. */
  nocturnal?: boolean;
}

export interface VillagerIntent {
  villagerId: string;
  action: Action;
  target?: string; // structure id, villager id or "cell:x,y"
  mood: Mood;
  thought: string; // shown when the player pinches the villager
  say?: string; // speech bubble, short
}

/** A villager as the client sends it on a tick: the plan plus optional live state. */
export interface TickVillager extends VillagerPlan {
  /** Where the villager stands now. Clients may send it as "cell" or "position". */
  cell?: Cell;
  /** The thought from the villager's previous intent. */
  thought?: string;
}

export interface TickRequest {
  world: Pick<WorldSpec, "title" | "biome" | "structures"> & { villagers: TickVillager[] };
  day: number;
  hour: number;
  /** Things that happened since the last tick, newest last. Includes player god-actions. */
  recentEvents: string[];
  /** Short per-villager memory summaries kept by the client. */
  memories: Record<string, string[]>;
  /** Optional one-line summary of what the village believes about the giant. */
  faith?: string;
  /** Optional recent lines from the world's chronicle, newest last. */
  recent?: string[];
}

export interface TickResponse {
  intents: VillagerIntent[];
  chronicle?: string; // one sentence for the world's history book
}
