// Builds the JSON body for POST /v1/tick (relay/src/schema.ts TickRequest).
// Unity's JsonUtility cannot write dictionaries, and memories are keyed by villager id,
// so this writes the JSON by hand. Pure C#, unit tested.
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Worldsmith.Core.Net
{
    public static class TickRequestJson
    {
        public static string Build(VillageSimulation sim, IList<string> recentEvents)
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
                if (i > 0) sb.Append(',');
                sb.Append("{\"id\":").Append(Quote(v.id))
                  .Append(",\"name\":").Append(Quote(v.name))
                  .Append(",\"role\":").Append(Quote(v.role))
                  .Append(",\"personality\":").Append(Quote(v.personality))
                  .Append(",\"goal\":").Append(Quote(v.goal))
                  .Append(",\"home\":").Append(Quote(v.home)).Append('}');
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
            sb.Append("}}");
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
