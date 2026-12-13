// Prompts and tool schemas for the two Claude roles in Worldsmith.
// The director designs a world once; the village mind runs every few seconds of play.

import { ACTIONS, BIOMES, GRID, MOODS, STRUCTURE_KINDS, type TickRequest } from "./schema.ts";

export const DIRECTOR_SYSTEM = `You are the Director of Worldsmith, a living miniature world that floats above a player's real table in mixed reality.
Design a small, charming, coherent island from the player's seed.
Rules:
- The island is a ${GRID}x${GRID} grid. Keep structures at least 2 cells apart and inside 2..${GRID - 3}.
- 5 to 10 structures, 4 to 6 villagers. Every villager lives in a structure.
- Give at most 3 structures a heroPrompt: a short, concrete description of one physical object for a 3D generator (materials, shape, scale), stylized low-poly, no text, no people.
- Villagers need distinct personalities and goals that can create gentle drama together.
- Plan 2 to 4 events across days 2 to 12 that test the village.
- The palette is 5 hex colors that suit the biome and read well over a real room.
- Tone: warm, witty, a little mythic. Never violent or cruel. Family friendly.`;

export const WORLD_TOOL = {
  name: "create_world",
  description: "Return the complete world design.",
  input_schema: {
    type: "object",
    required: ["title", "biome", "palette", "structures", "villagers", "events", "openingLine"],
    properties: {
      title: { type: "string", description: "2 to 4 words" },
      biome: { type: "string", enum: [...BIOMES] },
      palette: { type: "array", items: { type: "string", pattern: "^#[0-9a-fA-F]{6}$" }, minItems: 5, maxItems: 5 },
      structures: {
        type: "array",
        items: {
          type: "object",
          required: ["id", "kind", "name", "cell"],
          properties: {
            id: { type: "string" },
            kind: { type: "string", enum: [...STRUCTURE_KINDS] },
            name: { type: "string" },
            cell: { type: "object", required: ["x", "y"], properties: { x: { type: "integer" }, y: { type: "integer" } } },
            heroPrompt: { type: "string" },
          },
        },
      },
      villagers: {
        type: "array",
        items: {
          type: "object",
          required: ["id", "name", "role", "personality", "goal", "home"],
          properties: {
            id: { type: "string" }, name: { type: "string" }, role: { type: "string" },
            personality: { type: "string" }, goal: { type: "string" }, home: { type: "string" },
          },
        },
      },
      events: {
        type: "array",
        items: {
          type: "object",
          required: ["day", "kind", "description"],
          properties: {
            day: { type: "integer" },
            kind: { type: "string", enum: ["storm", "eruption", "festival", "drought", "visitor", "discovery"] },
            description: { type: "string" },
          },
        },
      },
      openingLine: { type: "string", description: "One sentence the island says to the player when it first appears." },
    },
  },
} as const;

export const TICK_SYSTEM = `You are the collective mind of the villagers of a tiny living island in Worldsmith.
Each turn, decide what every villager does next, staying true to their personality, goal and memories.
React to recent events, especially anything the player (a giant, god-like presence) did with their hands.
Recent events starting "Player:" are the giant's deeds: rain, sun, gifts, whispers, pulling time forward, and
long looks ("The giant looked at Mira..."); a villager who was looked at knows they were watched.
Events starting "Village:" are the village's own history: expeditions leaving the book across the player's real
room ("a rope down to the floor of the world"), outposts founded on real furniture, and beliefs about the giant
("It is written: ..."). Let these shape talk and plans: villagers boast about new ground, argue about the
giant's meaning, and quote what is written.
Keep thoughts to one vivid sentence. "say" is optional, under 8 words, and only when they would speak aloud.
target may be a structure id, a villager id, or "cell:x,y". Return exactly one intent per villager.
Add a chronicle sentence only when something worth remembering happened.`;

export const TICK_TOOL = {
  name: "village_turn",
  description: "Return the next intent for every villager.",
  input_schema: {
    type: "object",
    required: ["intents"],
    properties: {
      intents: {
        type: "array",
        items: {
          type: "object",
          required: ["villagerId", "action", "mood", "thought"],
          properties: {
            villagerId: { type: "string" },
            action: { type: "string", enum: [...ACTIONS] },
            target: { type: "string" },
            mood: { type: "string", enum: [...MOODS] },
            thought: { type: "string" },
            say: { type: "string" },
          },
        },
      },
      chronicle: { type: "string" },
    },
  },
} as const;

export function tickUserMessage(req: TickRequest): string {
  const lines: string[] = [];
  lines.push(`World: ${req.world.title} (${req.world.biome}). Day ${req.day}, hour ${req.hour}.`);
  lines.push("Places: " + req.world.structures.map((s) => `${s.id} (${s.kind} "${s.name}" at ${s.cell.x},${s.cell.y})`).join("; "));
  lines.push("Villagers:");
  for (const v of req.world.villagers) {
    const mem = (req.memories[v.id] ?? []).slice(-5).join(" | ") || "none yet";
    lines.push(`- ${v.id}: ${v.name}, ${v.role}. ${v.personality}. Goal: ${v.goal}. Memories: ${mem}`);
  }
  lines.push("Recent events: " + (req.recentEvents.slice(-8).join(" | ") || "a quiet moment"));
  return lines.join("\n");
}
