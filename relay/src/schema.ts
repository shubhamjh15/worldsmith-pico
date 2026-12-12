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

/** Island grid is GRID x GRID cells; positions are integer cell coordinates. */
export const GRID = 16;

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
  kind: "storm" | "eruption" | "festival" | "drought" | "visitor" | "discovery";
  description: string;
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
}

export interface VillagerIntent {
  villagerId: string;
  action: Action;
  target?: string; // structure id, villager id or "cell:x,y"
  mood: Mood;
  thought: string; // shown when the player pinches the villager
  say?: string; // speech bubble, short
}

export interface TickRequest {
  world: Pick<WorldSpec, "title" | "biome" | "structures" | "villagers">;
  day: number;
  hour: number;
  /** Things that happened since the last tick, newest last. Includes player god-actions. */
  recentEvents: string[];
  /** Short per-villager memory summaries kept by the client. */
  memories: Record<string, string[]>;
}

export interface TickResponse {
  intents: VillagerIntent[];
  chronicle?: string; // one sentence for the world's history book
}
