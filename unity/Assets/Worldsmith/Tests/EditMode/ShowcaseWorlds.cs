// Loads the bundled Showcase worlds (Assets/StreamingAssets/Showcase/*.json) for tests, without UnityEngine:
// a tiny JSON reader is enough for these files, so the same tests run in Unity and under plain .NET.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using Worldsmith.Core;

namespace Worldsmith.Tests
{
    public static class ShowcaseWorlds
    {
        /// <summary>The Showcase folder, or null when the tests run somewhere it cannot be found.</summary>
        public static string Folder => FindUp(Path.Combine("Assets", "StreamingAssets", "Showcase"))
                                       ?? FindUp(Path.Combine("unity", "Assets", "StreamingAssets", "Showcase"));

        /// <summary>A file or folder found by walking up from the test and working directories, or null.</summary>
        public static string FindUp(string relative)
        {
            var starts = new List<string> { Directory.GetCurrentDirectory() };
            try { starts.Add(TestContext.CurrentContext.TestDirectory); } catch (Exception) { /* no context */ }
            foreach (var start in starts)
            {
                var dir = string.IsNullOrEmpty(start) ? null : new DirectoryInfo(start);
                for (var depth = 0; dir != null && depth < 10; depth++, dir = dir.Parent)
                {
                    var candidate = Path.Combine(dir.FullName, relative);
                    if (Directory.Exists(candidate) || File.Exists(candidate)) return candidate;
                }
            }
            return null;
        }

        /// <summary>Every Showcase world, keyed by file name; empty when the folder cannot be found.</summary>
        public static Dictionary<string, WorldSpec> Load()
        {
            var worlds = new Dictionary<string, WorldSpec>();
            var folder = Folder;
            if (folder == null) return worlds;
            var files = Directory.GetFiles(folder, "*.json");
            Array.Sort(files, StringComparer.Ordinal);
            foreach (var file in files) worlds[Path.GetFileName(file)] = ToWorld(Json.Parse(File.ReadAllText(file)));
            return worlds;
        }

        private static WorldSpec ToWorld(object raw)
        {
            var o = (Dictionary<string, object>)raw;
            var w = new WorldSpec
            {
                title = Str(o, "title"),
                seed = Str(o, "seed"),
                biome = Str(o, "biome"),
                openingLine = Str(o, "openingLine"),
                nocturnal = Bool(o, "nocturnal"),
            };
            foreach (var p in List(o, "palette")) w.palette.Add((string)p);
            foreach (Dictionary<string, object> s in List(o, "structures"))
            {
                var cell = (Dictionary<string, object>)s["cell"];
                w.structures.Add(new StructurePlan
                {
                    id = Str(s, "id"), kind = Str(s, "kind"), name = Str(s, "name"), heroPrompt = Str(s, "heroPrompt"),
                    cell = new Cell(Convert.ToInt32(cell["x"], CultureInfo.InvariantCulture), Convert.ToInt32(cell["y"], CultureInfo.InvariantCulture)),
                });
            }
            foreach (Dictionary<string, object> v in List(o, "villagers"))
                w.villagers.Add(new VillagerPlan
                {
                    id = Str(v, "id"), name = Str(v, "name"), role = Str(v, "role"),
                    personality = Str(v, "personality"), goal = Str(v, "goal"), home = Str(v, "home"),
                });
            foreach (Dictionary<string, object> e in List(o, "events"))
                w.events.Add(new WorldEvent
                {
                    day = Convert.ToInt32(e["day"], CultureInfo.InvariantCulture), kind = Str(e, "kind"),
                    description = Str(e, "description"), silent = Bool(e, "silent"),
                });
            return w;
        }

        private static string Str(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? v as string : null;
        private static bool Bool(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) && v is bool b && b;
        private static List<object> List(Dictionary<string, object> o, string key) =>
            o.TryGetValue(key, out var v) && v is List<object> l ? l : new List<object>();

        /// <summary>Minimal JSON reader: objects, arrays, strings, numbers, true, false, null.</summary>
        private sealed class Json
        {
            private readonly string _s;
            private int _i;

            private Json(string s) { _s = s; }

            public static object Parse(string s)
            {
                var j = new Json(s);
                var v = j.Value();
                j.Space();
                if (j._i != s.Length) throw new FormatException("Trailing text in JSON.");
                return v;
            }

            private void Space() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }

            private object Value()
            {
                Space();
                var c = _s[_i];
                if (c == '{') return Obj();
                if (c == '[') return Arr();
                if (c == '"') return Text();
                if (_s.Substring(_i).StartsWith("true", StringComparison.Ordinal)) { _i += 4; return true; }
                if (_s.Substring(_i).StartsWith("false", StringComparison.Ordinal)) { _i += 5; return false; }
                if (_s.Substring(_i).StartsWith("null", StringComparison.Ordinal)) { _i += 4; return null; }
                var start = _i;
                while (_i < _s.Length && "+-.eE0123456789".IndexOf(_s[_i]) >= 0) _i++;
                return double.Parse(_s.Substring(start, _i - start), CultureInfo.InvariantCulture);
            }

            private Dictionary<string, object> Obj()
            {
                var d = new Dictionary<string, object>();
                _i++;
                Space();
                if (_s[_i] == '}') { _i++; return d; }
                while (true)
                {
                    Space();
                    var key = Text();
                    Space();
                    Expect(':');
                    d[key] = Value();
                    Space();
                    if (_s[_i] == ',') { _i++; continue; }
                    Expect('}');
                    return d;
                }
            }

            private List<object> Arr()
            {
                var l = new List<object>();
                _i++;
                Space();
                if (_s[_i] == ']') { _i++; return l; }
                while (true)
                {
                    l.Add(Value());
                    Space();
                    if (_s[_i] == ',') { _i++; continue; }
                    Expect(']');
                    return l;
                }
            }

            private string Text()
            {
                Expect('"');
                var sb = new StringBuilder();
                while (_s[_i] != '"')
                {
                    var c = _s[_i++];
                    if (c != '\\') { sb.Append(c); continue; }
                    var e = _s[_i++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u': sb.Append((char)int.Parse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); _i += 4; break;
                        default: sb.Append(e); break;
                    }
                }
                _i++;
                return sb.ToString();
            }

            private void Expect(char c)
            {
                if (_s[_i] != c) throw new FormatException($"Expected '{c}' at {_i}.");
                _i++;
            }
        }
    }
}
