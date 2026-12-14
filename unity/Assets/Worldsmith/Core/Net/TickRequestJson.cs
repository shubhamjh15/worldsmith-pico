// Builds the JSON body for POST /v1/tick (relay/src/schema.ts TickRequest).
// Unity's JsonUtility cannot write dictionaries, and memories are keyed by villager id,
// so this writes the JSON by hand. Pure C#, unit tested.
// Two optional fields ride along when there is something to say: "faith" (Faith.Summary(): the village's
// stance toward the giant and its tenets) and "recent" (up to six recent chronicle lines, oldest first).
// Each villager also carries their live state: "cell", "thought", "progress" (0..1 toward their current goal,
// which is sent as "goal") and, when a whisper has set them a task, "agenda" (VillageSimulation.AgendaText).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Worldsmith.Core.Net
{
    public static class TickRequestJson
    {
        /// <summary>Most chronicle lines sent as "recent".</summary>
        public const int MaxRecent = 6;
        /// <summary>The relay rejects any single text over this many characters, so optional texts are clipped to it.</summary>
        public const int MaxText = 200;

        /// <summary>Request body; "faith" comes from sim.Faith when one is attached.</summary>
        public static string Build(VillageSimulation sim, IList<string> recentEvents) =>
            Build(sim, recentEvents, sim?.Faith?.Summary());

        /// <summary>Request body with an explicit faith summary (null or blank leaves the field out).</summary>
        public static string Build(VillageSimulation sim, IList<string> recentEvents, string faith)
        {
            var w = sim.World;
            var sb = new StringBuilder(1024);
            sb.Append("{\"world\":{");
            sb.Append("\"title\":").Append(Quote(w.title)).Append(',');
            sb.Append("\"biome\":").Append(Quote(w.biome)).Append(',');
            sb.Append("\"structures\":[");
            for (int i = 0; i < w.structures.Count; i++)
            {
                var s = w.structures[i];
                if (i > 0) sb.Append(',');
                sb.Append("{\"id\":").Append(Quote(s.id))
                  .Append(",\"kind\":").Append(Quote(s.kind))
                  .Append(",\"name\":").Append(Quote(s.name))
                  .Append(",\"cell\":{\"x\":").Append(s.cell.x.ToString(CultureInfo.InvariantCulture))
                  .Append(",\"y\":").Append(s.cell.y.ToString(CultureInfo.InvariantCulture)).Append("}}");
            }
            sb.Append("],\"villagers\":[");
            for (int i = 0; i < w.villagers.Count; i++)
            {
                var v = w.villagers[i];
                var state = sim.Find(v.id);
                if (i > 0) sb.Append(',');
                sb.Append("{\"id\":").Append(Quote(v.id))
                  .Append(",\"name\":").Append(Quote(v.name))
                  .Append(",\"role\":").Append(Quote(v.role))
                  .Append(",\"personality\":").Append(Quote(v.personality))
                  .Append(",\"goal\":").Append(Quote(VillageText.Clip(state?.Goal ?? v.goal, MaxText)))
                  .Append(",\"home\":").Append(Quote(v.home));
                if (state != null)
                {
                    // Live state, all optional on the relay: where they stand, their last thought, how far along
                    // their goal is (0..1) and what a whisper has set them to do this turn.
                    if (state.Cell.InBounds)
                        sb.Append(",\"cell\":{\"x\":").Append(state.Cell.x.ToString(CultureInfo.InvariantCulture))
                          .Append(",\"y\":").Append(state.Cell.y.ToString(CultureInfo.InvariantCulture)).Append('}');
                    if (!string.IsNullOrWhiteSpace(state.Thought))
                        sb.Append(",\"thought\":").Append(Quote(VillageText.Clip(state.Thought.Trim(), MaxText)));
                    sb.Append(",\"progress\":").Append(Math.Max(0f, Math.Min(1f, state.Progress)).ToString("0.##", CultureInfo.InvariantCulture));
                    var agenda = sim.AgendaText(state);
                    if (!string.IsNullOrWhiteSpace(agenda)) sb.Append(",\"agenda\":").Append(Quote(VillageText.Clip(agenda, MaxText)));
                }
                sb.Append('}');
            }
            sb.Append("]},");
            sb.Append("\"day\":").Append(sim.Day.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"hour\":").Append(sim.Hour.ToString("0.##", CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"recentEvents\":");
            AppendArray(sb, recentEvents);
            sb.Append(",\"memories\":{");
            bool first = true;
            foreach (var pair in sim.Memories())
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append(Quote(pair.Key)).Append(':');
                AppendArray(sb, pair.Value);
            }
            sb.Append('}');
            if (!string.IsNullOrWhiteSpace(faith))
                sb.Append(",\"faith\":").Append(Quote(VillageText.Clip(faith.Trim(), MaxText)));
            var history = sim.RecentHistory(MaxRecent);
            for (var i = 0; i < history.Count; i++) history[i] = VillageText.Clip(history[i], MaxText);
            if (history.Count > 0)
            {
                sb.Append(",\"recent\":");
                AppendArray(sb, history);
            }
            sb.Append('}');
            return sb.ToString();
        }

        private static void AppendArray(StringBuilder sb, IList<string> items)
        {
            sb.Append('[');
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(Quote(items[i]));
                }
            }
            sb.Append(']');
        }

        /// <summary>JSON string literal; null becomes an empty string so the relay never sees null.</summary>
        public static string Quote(string s)
        {
            if (s == null) return "\"\"";
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (var c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}
