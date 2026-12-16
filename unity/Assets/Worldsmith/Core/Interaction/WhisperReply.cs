// What a villager says back, out loud, the moment the giant's whisper lands: an answer to the words they heard, in
// their own voice, not a stock "I heard you" and not a parrot of the card. The reply takes hold of what the whisper is
// about (a neighbour it names, a place on the island, a thing it asks of them: rest, dig, look up, hide something)
// and answers that in the villager's temper: "Ilsa? What does Ilsa say about me? Typical Ilsa.", "The Ash Terraces
// remember me? Nobody else does.", "Rest first? Best order I've had all day." Island places are recognised by their
// whole name or by a word of it the whisper uses ("the ash" is the Ash Terraces). Every answer is a real reply to that
// whisper, never filler that could follow anything. Short enough for a speech slip (OfflineVillageBrain.MaxSay), and
// deterministic for the same words, villager and pick, so the demo says the same thing every take. Engine-free and tested.
using System;
using System.Collections.Generic;
using System.Text;

namespace Worldsmith.Core.Interaction
{
    public static class WhisperReply
    {
        /// <summary>Longest reply, the same as the offline village's spoken lines.</summary>
        public const int MaxLength = 60;
        /// <summary>A whisper's opening words are echoed whole up to this length; longer, they are cut to a few words.</summary>
        private const int EchoWhole = 40;
        private const int EchoWords = 5;

        /// <summary>
        /// The spoken reply of <paramref name="self"/> to the whispered <paramref name="words"/>. <paramref name="everyone"/>
        /// (the world's villagers) and <paramref name="world"/> let it find a neighbour or a place the words name; either
        /// may be null. <paramref name="pick"/> chooses between the temper's two ways of answering. Never null or empty.
        /// </summary>
        public static string For(string words, VillagerPlan self, IReadOnlyList<VillagerPlan> everyone, WorldSpec world, int pick)
        {
            var temper = VillageText.TemperOf(self?.personality);
            var w = (words ?? "").Trim().Trim('"').Trim();
            if (w.Length == 0) return Unheard(temper);
            var second = (pick & 1) == 1;

            var place = PlaceIn(world, w);
            var heard = new Heard
            {
                Words = w,
                Lower = w.ToLowerInvariant(),
                Name = NamedNeighbour(w, self, everyone),
                Place = place != null ? VillageText.Place(place, null) : null,
                Plural = IsPlural(place),
            };

            foreach (var theme in Themes)
            {
                if (theme.NeedsName && heard.Name == null) continue;
                if (theme.NeedsPlace && heard.Place == null) continue;
                if (!theme.Matches(heard.Lower)) continue;
                var hook = theme.Hook(heard);
                if (string.IsNullOrEmpty(hook)) continue;
                return Fit(hook, Closer(theme.Closers, temper, second, heard), Closer(theme.Closers, temper, !second, heard));
            }

            var echo = Echo(w);
            if (echo.Length == 0) return Unheard(temper);
            return Fit(echo + "?", Closer(Plain, temper, second, heard), Closer(Plain, temper, !second, heard));
        }

        /// <summary>
        /// The island structure the words name: by its whole name ("the Ember Watch"), or by a word of its name that the
        /// whisper puts after "the" ("the ash" for the Ash Terraces, "the chimes" for the Temple of Chimes), or by its
        /// kind ("the well"). Houses are only found by their whole name. Null when the words name no place.
        /// </summary>
        public static StructurePlan PlaceIn(WorldSpec world, string words)
        {
            if (world?.structures == null || string.IsNullOrWhiteSpace(words)) return null;
            var whole = VillagePlaces.Named(world, words);
            if (whole != null) return whole;
            var tokens = Tokens(words.ToLowerInvariant());
            for (var i = 1; i < tokens.Count; i++)
            {
                if (tokens[i - 1] != "the") continue;
                var noun = tokens[i];
                if (noun.Length < 3 || Array.IndexOf(NotPlaces, noun) >= 0) continue;
                var one = Singular(noun);
                foreach (var s in world.structures)
                {
                    if (s == null || s.kind == "house") continue;
                    if (s.kind == noun || s.kind == one) return s;
                    foreach (var part in Tokens((s.name ?? "").ToLowerInvariant()))
                        if (part == noun || Singular(part) == one) return s;
                }
            }
            return null;
        }

        // Words after "the" in a whisper that are never a place on the island.
        private static readonly string[] NotPlaces =
        {
            "giant", "sky", "village", "island", "world", "answer", "oldest", "first", "best", "careful", "whole",
            "night", "shadow", "way", "one", "thing", "question", "part", "house", "door", "doors", "air", "day",
            "new", "old", "same", "last", "end", "top", "edge",
        };

        private static List<string> Tokens(string text)
        {
            var list = new List<string>();
            var sb = new StringBuilder();
            foreach (var c in text + " ")
            {
                if (char.IsLetter(c) || c == '\'' || c == '’') { sb.Append(c); continue; }
                if (sb.Length > 0)
                {
                    var t = sb.ToString().Replace('’', '\'');
                    if (t.EndsWith("'s", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 2);
                    t = t.Trim('\'');
                    if (t.Length > 0) list.Add(t);
                    sb.Clear();
                }
            }
            return list;
        }

        private static string Singular(string word) =>
            word.Length > 3 && word.EndsWith("s", StringComparison.Ordinal) && !word.EndsWith("ss", StringComparison.Ordinal)
                ? word.Substring(0, word.Length - 1) : word;

        /// <summary>True for a place named as many things ("the Ash Terraces"), which takes "remember", not "remembers".</summary>
        private static bool IsPlural(StructurePlan place)
        {
            var name = (place?.name ?? "").Trim();
            if (name.Length == 0) return false;
            var of = name.IndexOf(" of ", StringComparison.OrdinalIgnoreCase);
            var head = of > 0 ? name.Substring(0, of) : name;
            var parts = Tokens(head.ToLowerInvariant());
            if (parts.Count == 0) return false;
            var last = parts[parts.Count - 1];
            return last.Length > 3 && last.EndsWith("s", StringComparison.Ordinal) && !last.EndsWith("ss", StringComparison.Ordinal);
        }

        /// <summary>
        /// The whisper as the villager would repeat it: its first sentence, "you" and "your" turned to "I", "me" and
        /// "my", cut to a few words when it runs long, with no closing stop ("Rest first", "The giant chose me").
        /// </summary>
        public static string Echo(string words)
        {
            var w = (words ?? "").Trim().Trim('"').Trim();
            var end = w.IndexOfAny(new[] { '.', '!', '?', ';', '…' });
            var clause = (end >= 0 ? w.Substring(0, end) : w).Trim().TrimEnd(',', ':', ' ');
            clause = Flip(clause);
            if (clause.Length > EchoWhole)
            {
                var parts = clause.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var n = Math.Min(EchoWords, parts.Length);
                while (n > 1 && Array.IndexOf(Trailing, parts[n - 1].ToLowerInvariant().TrimEnd(',')) >= 0) n--;
                clause = string.Join(" ", parts, 0, n).TrimEnd(',');
            }
            return VillageText.Capital(clause);
        }

        // Words a cut echo should not end on ("I will forge a" reads broken; "I will forge" doesn't).
        private static readonly string[] Trailing =
        {
            "a", "an", "the", "to", "of", "for", "in", "on", "at", "by", "with", "and", "or", "but", "my", "your", "their",
            "is", "are", "was", "be", "that", "which", "so", "not", "it", "its", "into", "from", "loud", "enough",
        };

        // After these, "you" is the one acted on ("chose you", "about you"): it becomes "me", not "I".
        private static readonly string[] Takers =
        {
            "about", "to", "for", "with", "at", "behind", "beside", "chose", "prefers", "tell", "tells", "ask", "asks",
            "beat", "give", "gives", "show", "shows", "see", "sees", "hear", "hears", "watch", "watches", "waiting",
            "remembers", "knows", "help", "helps", "love", "loves", "like", "likes", "need", "needs", "from", "than",
        };

        /// <summary>Turns the giant's "you" round to the villager's own "I", "me" and "my".</summary>
        public static string Flip(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            var parts = text.Split(' ');
            var sb = new StringBuilder(text.Length + 8);
            var previous = "";
            string previousSwap = null;
            for (var i = 0; i < parts.Length; i++)
            {
                var token = parts[i];
                var start = 0;
                while (start < token.Length && !char.IsLetter(token[start])) start++;
                var stop = token.Length;
                while (stop > start && !char.IsLetter(token[stop - 1]) && token[stop - 1] != '\'') stop--;
                var core = token.Substring(start, stop - start);
                var lower = core.ToLowerInvariant().Replace('’', '\'');
                string swap = null;
                switch (lower)
                {
                    case "you": swap = Array.IndexOf(Takers, previous) >= 0 ? "me" : "I"; break;
                    case "your": swap = "my"; break;
                    case "yours": swap = "mine"; break;
                    case "yourself": swap = "myself"; break;
                    case "you're": swap = "I'm"; break;
                    case "you'll": swap = "I'll"; break;
                    case "you've": swap = "I've"; break;
                    case "you'd": swap = "I'd"; break;
                    case "are": if (previousSwap == "I") swap = "am"; break;
                }
                if (swap != null)
                {
                    if (core.Length > 0 && char.IsUpper(core[0])) swap = VillageText.Capital(swap);
                    token = token.Substring(0, start) + swap + token.Substring(stop);
                }
                if (i > 0) sb.Append(' ');
                sb.Append(token);
                previous = lower;
                previousSwap = swap;
            }
            return sb.ToString();
        }

        // ---------- What the reply takes hold of ----------

        /// <summary>Another villager named in the words (a whole name, "Ilsa" or "Ilsa's"), or null.</summary>
        private static string NamedNeighbour(string words, VillagerPlan self, IReadOnlyList<VillagerPlan> everyone)
        {
            if (everyone == null) return null;
            foreach (var o in everyone)
            {
                if (o == null || string.IsNullOrWhiteSpace(o.name)) continue;
                if (self != null && o.id == self.id) continue;
                var name = o.name.Trim();
                var at = words.IndexOf(name, StringComparison.Ordinal);
                while (at >= 0)
                {
                    var end = at + name.Length;
                    var before = at == 0 || !char.IsLetter(words[at - 1]);
                    var after = end >= words.Length || !char.IsLetter(words[end]);
                    if (before && after) return name;
                    at = words.IndexOf(name, end, StringComparison.Ordinal);
                }
            }
            return null;
        }

        private static bool Has(string lower, params string[] any)
        {
            foreach (var a in any) if (lower.Contains(a)) return true;
            return false;
        }

        /// <summary>What was heard: the words, and the neighbour and the place they name (either may be null).</summary>
        private sealed class Heard
        {
            public string Words, Lower, Name, Place;
            public bool Plural;
            public string PlaceCap => VillageText.Capital(Place);
            /// <summary>"remembers" or "remember", to agree with the place.</summary>
            public string Verb(string singular) => Plural ? singular.Substring(0, singular.Length - 1) : singular;
        }

        /// <summary>
        /// One kind of whisper and how the village answers it: the words that mark it, the question it puts in the
        /// villager's head, and two answers per temper (Steady, Bold, Gentle, Wry, Dreamy, two each), where {n} is the
        /// neighbour and {p} the place.
        /// </summary>
        private sealed class Theme
        {
            public string[] Keys;
            public bool NeedsName, NeedsPlace;
            public Func<Heard, string> Hook;
            public string[] Closers;
            public bool Matches(string lower) => Keys == null || Has(lower, Keys);
        }

        private static Theme T(string[] keys, Func<Heard, string> hook, params string[] closers) =>
            new Theme { Keys = keys, Hook = hook, Closers = closers };

        private static Theme Person(string[] keys, Func<Heard, string> hook, params string[] closers) =>
            new Theme { Keys = keys, Hook = hook, Closers = closers, NeedsName = true };

        private static Theme AtPlace(string[] keys, Func<Heard, string> hook, params string[] closers) =>
            new Theme { Keys = keys, Hook = hook, Closers = closers, NeedsPlace = true };

        private static string[] K(params string[] keys) => keys;

        /// <summary>The whisper's words after <paramref name="marker"/> up to the end of its sentence, turned to the villager's side.</summary>
        private static string After(Heard h, string marker)
        {
            var at = h.Lower.IndexOf(marker, StringComparison.Ordinal);
            if (at < 0) return null;
            var rest = h.Words.Substring(at + marker.Length);
            var end = rest.IndexOfAny(new[] { '.', '!', '?', ';', ',', '…' });
            rest = (end >= 0 ? rest.Substring(0, end) : rest).Trim();
            return rest.Length == 0 ? null : Flip(rest);
        }

        /// <summary>The whisper's words before <paramref name="marker"/>, turned to the villager's side.</summary>
        private static string Before(Heard h, string marker)
        {
            var at = h.Lower.IndexOf(marker, StringComparison.Ordinal);
            if (at <= 0) return null;
            var start = h.Words.LastIndexOfAny(new[] { '.', '!', '?', ';' }, at - 1) + 1;
            var before = h.Words.Substring(start, at - start).Trim();
            return before.Length == 0 ? null : VillageText.Capital(Flip(before));
        }

        private static readonly Theme[] Themes =
        {
            // ----- about a neighbour -----
            Person(K("question"), h => $"The question I never ask {h.Name}?",
                "Today, then. I'll ask.", "I've waited long enough.",
                "Ha! I'll ask it loud!", "Right now, then!",
                "My heart's pounding.", "Maybe... today.",
                "Fine. But you owe me.", "Bold of you, sky.",
                "I'll ask it under the stars.", "What if they say yes?"),
            Person(K("hiding", "secret"), h => $"{h.Name}? What is {h.Name} hiding?",
                "I'll ask {n}.", "I'll find out.",
                "I'll find out right now!", "Nobody hides from me!",
                "I'll ask {n}, gently.", "Maybe {n} is just shy.",
                "Probably my ladder.", "Typical {n}.",
                "A secret! I love secrets!", "I dreamed {n} had one!"),
            Person(K("talks about", "behind", "laugh"), h => $"{h.Name}? What does {h.Name} say about me?",
                "I'll ask {n} myself.", "We'll see about that.",
                "I'll go and ask!", "Here I come, {n}!",
                "Nothing bad, I hope.", "I hope it's kind.",
                "Typical {n}.", "Only the good bits, surely.",
                "Good things, I hope!", "Do they dream of me too?"),
            Person(K("tools"), h => $"Move {h.Name}'s tools?",
                "Only a little.", "Just one. Fine.",
                "Ha! All of them!", "Right under their nose!",
                "Just a little...", "{n} will be so confused.",
                "One inch a day.", "{n} will blame the wind.",
                "Somewhere they'll love!", "As if they moved alone!"),
            Person(K("beat ", "challenge"), h => $"Beat {h.Name}?",
                "At something fair.", "We'll see.",
                "Easy! Watch me!", "Here I come, {n}!",
                "Only if {n} doesn't mind.", "Something small, maybe.",
                "I already do. Quietly.", "Shouldn't be hard.",
                "At counting stars!", "I dreamed I won!"),
            Person(K("prefers", "chose"), h => $"Me, over {h.Name}?",
                "I'll tell {n} kindly.", "Well. I'll tell {n}.",
                "I'll tell everyone!", "Ha! Of course!",
                "I couldn't say that.", "Poor {n}.",
                "Obviously.", "Taste. Finally.",
                "I knew it!", "The giant has good eyes."),
            Person(K("mistakes"), h => $"Count {h.Name}'s mistakes?",
                "Out loud? Hm.", "I'll keep it short.",
                "Starting now! One!", "I'll need more fingers!",
                "That would be unkind.", "Only the small ones.",
                "Have you got all day?", "I'll need a bigger slate.",
                "Even the pretty ones?", "Some mistakes are lovely."),
            Person(K("supper"), h => $"Supper with {h.Name}?",
                "I'll bring the bread.", "A good idea.",
                "I'll cook for everyone!", "I'll bring the big pot!",
                "I'd like that.", "If {n} wants to.",
                "If {n} brings pudding.", "Fine. {n} cooks.",
                "Under the stars!", "We'll talk all night!"),
            Person(K("can help"), h => $"{h.Name} can help me?",
                "Then I'll ask.", "Two hands are better.",
                "Here I come, {n}!", "Ha! Together, then!",
                "If {n} has time.", "I'll ask nicely.",
                "If {n} is awake.", "Fine. But I lead.",
                "Together it is easy!", "{n} and me!"),
            Person(K("help", "ask", "together"), h => $"Ask {h.Name}?",
                "I'll ask {n} now.", "Two hands are better.",
                "Here I come, {n}!", "Ha! Together, then!",
                "I'll ask {n}, gently.", "If {n} has time.",
                "If {n} is awake.", "Fine. Together.",
                "Together it is easy!", "{n} and me!"),

            // ----- wonder -----
            T(K("remembers"), h => h.Place != null ? $"{h.PlaceCap} {h.Verb("remembers")} me?" : $"{Before(h, " remembers") ?? "It"} remembers me?",
                "Then I'll tread with care.", "I've walked it long enough.",
                "Good! I walk like I mean it!", "Then I'll stamp harder!",
                "Then I'll walk softer.", "I hope I was kind there.",
                "Nobody else does.", "Good thing I wipe my feet.",
                "Every step? I knew it!", "I'll leave it a nice one."),
            T(K("listen to"), h => After(h, "listen to ") is string sound ? $"My name is in {sound}?" : null,
                "Then I'll listen properly.", "I'll sit and listen.",
                "I'll shout mine back!", "It had better say it right!",
                "I'll listen very quietly.", "I never thought to listen.",
                "Hope it's saying nice things.", "Explains a lot.",
                "I always heard it!", "I'll listen till it does."),
            T(K("look up", "one star", "new star", "a star"), h => Has(h.Lower, "star ", "star.", "stars") ? "A new star?" : "Something new up there?",
                "I'll count them again.", "I'll keep watch for it.",
                "I'll find it first!", "I'll name it after me!",
                "I'll look, if you say so.", "I hope it's a kind one.",
                "Someone's been counting.", "Add it to the list.",
                "I knew one was missing!", "I'll wish on it first."),
            T(K("nobody has ever seen", "never seen"), h => "Something nobody's ever seen?",
                "Then I'd best start.", "I'll sketch it tonight.",
                "Ha! Watch me!", "Give me one afternoon!",
                "I'll try something small.", "Where would I even start?",
                "Easy. Nobody looks.", "A tidy house, then.",
                "I've dreamed it already!", "It's already in my head!"),
            AtPlace(K("sleeps under", "under "), h => $"Something under {h.Place}?",
                "I'll take a lamp and look.", "I'll dig carefully.",
                "I'll wake it up!", "Then I'm going down there!",
                "Let it sleep... for now.", "I'll tiptoe, then.",
                "That explains the snoring.", "Not my problem till it wakes.",
                "I knew it was breathing!", "I'll ask what it dreams."),
            AtPlace(K("dig"), h => $"Dig by {h.Place}?",
                "I'll fetch a spade.", "At sundown, then.",
                "Spade's in my hand!", "Race you to it!",
                "Only a little hole.", "I'll put the soil back.",
                "More digging. Lovely.", "If it's treasure, it's mine.",
                "Treasure! I knew it!", "Something's waiting there."),
            AtPlace(K("knows your name"), h => $"{h.PlaceCap} {h.Verb("knows")} my name?",
                "Then I'll go and ask.", "I'll go at once.",
                "I'm already going!", "Ha! Of course it does!",
                "I'll go quietly.", "How does it know?",
                "Everyone does, eventually.", "Fame at last.",
                "I always felt it!", "I dreamed it called me!"),
            AtPlace(K("waiting"), h => $"{h.PlaceCap} {(h.Plural ? "are" : "is")} waiting for me?",
                "I'll go at once.", "Then I'll get to work.",
                "I'm on my way!", "Ha! Not for long!",
                "I'll go now. Thank you.", "I won't keep it waiting.",
                "It always is.", "Patient thing, isn't it.",
                "I can feel it calling!", "I knew it missed me!"),
            AtPlace(K("climb", "touch", "sit alone", "lean over", "stand on", "go alone to"), h => Visit(h),
                "I'll go when it's time.", "I know the way.",
                "Race you there!", "I'm already going!",
                "I'll go quietly.", "Alone? All right.",
                "In these shoes?", "Fine. For the view.",
                "What will I see there?", "I dreamed of that!"),

            // ----- help -----
            T(K("rest first", "rest "), h => "Rest first?",
                "A short one, then.", "Then back to work.",
                "Fine. Five minutes!", "Then twice as hard!",
                "Thank you. I am tired.", "Just for a little while.",
                "Best order I've had all day.", "You don't have to ask twice.",
                "My hands will dream it.", "And let my hands find it."),
            T(K("start before"), h => After(h, "before ") is string when ? $"Before {when}?" : "Start early?",
                "Then I'll be up early.", "I'll lay out the tools.",
                "I'll start before that!", "Even earlier!",
                "I'll be ready in time.", "If I start now, I can.",
                "There goes my sleep.", "Glad someone's sure.",
                "In the dark? Lovely.", "I'll dream it done first."),
            T(K("oldest thing"), h => "The oldest thing I own?",
                "I know just the one.", "I'll look in the old chest.",
                "I'll turn the house over!", "I know exactly what!",
                "Grandmother's box... maybe.", "I'll look very carefully.",
                "That would be me.", "My boots, then.",
                "It's been waiting all along!", "I knew it was magic!"),
            T(K("not your doubts"), h => After(h, "use ") is string tool ? $"Use {tool}?" : "Not my doubts?",
                "That I know how to do.", "Then I'll get started.",
                "Doubts? What doubts?", "Ha! Hand it here!",
                "I'll try to stop doubting.", "My doubts feel quieter.",
                "My doubts are better company.", "Fewer doubts. Noted.",
                "It does feel lucky today.", "Then it's decided."),
            T(K("slow down", "slowly"), h => Echo(h.Words) + "?",
                "Slow and steady. Fine.", "I can do slow.",
                "Slow? Fine. A bit.", "Slow is hard. I'll try!",
                "Slowly. Yes.", "Thank you. I will.",
                "Slower than this?", "I'm basically a snail.",
                "Like the stars move.", "The best part... yes."),
            T(K("ask out loud"), h => "Ask out loud?",
                "Then I'll ask.", "Fine. I need help.",
                "I can do loud!", "Everyone, listen!",
                "I'll try... out loud.", "Someone will hear? All right.",
                "Out loud. How brave of me.", "And who's listening?",
                "Like a wish, out loud!", "Then someone will hear."),
            T(K("stop joking"), h => "Stop joking?",
                "All right. I'll finish it.", "Fair. Back to it.",
                "Fine! Done by supper!", "No jokes. Just work!",
                "Sorry. I'll finish it.", "You're right. I will.",
                "That's half my day gone.", "Fine. No jokes. Mostly.",
                "Serious work. Yes.", "Finish it... yes."),
            T(K("stop wondering", "first piece"), h => "Start with the first piece?",
                "The first piece. Right.", "Sensible.",
                "First piece, done already!", "Ha! Easy!",
                "One piece at a time.", "Just the first. I can.",
                "Good. I was wondering.", "Groundbreaking.",
                "But wondering is the fun bit!", "All right... the first piece."),
            T(K("trust your hands", "careful part"), h => "Trust my hands?",
                "They've not failed me yet.", "Skip the careful part? Hm.",
                "Always do!", "Ha! Gladly!",
                "I'll try to.", "They do know more than me.",
                "They're the clever ones.", "My hands thank you.",
                "My hands know things!", "They've waited for this."),
            T(K("first step"), h => $"The first step, {(h.Lower.Contains("tonight") ? "tonight" : h.Lower.Contains("today") ? "today" : "now")}?",
                "Then I'll begin.", "One step. I can do that.",
                "Starting now!", "Ha! I knew it!",
                "You really think so?", "Then I'll start. Gently.",
                "About time someone said so.", "Glad someone's sure.",
                "It's really happening!", "I dreamed it'd be today!"),
            T(K("begin now", "you will "), h => Echo(h.Words) + "?",
                "Then I'll begin.", "Begin now. Yes.",
                "Starting now!", "Ha! I knew it!",
                "You really think so?", "Then I'll start. Gently.",
                "About time someone noticed.", "Glad someone's sure.",
                "It's really going to happen!", "I dreamed it'd be today!"),

            // ----- mischief -----
            T(K("swap two doors", "swap"), h => "Swap the doors?",
                "Not a word. Promise.", "Quietly, then.",
                "Ha! Tonight!", "Best idea all year!",
                "Won't they be cross?", "Just... two doors?",
                "Already picked which two.", "Say nothing? My speciality.",
                "They'll wake up somewhere new!", "Like a dream that moved!"),
            T(K("chose you"), h => "The giant chose me?",
                "Well. I'll tell them.", "I'll tell them. Calmly.",
                "EVERYONE! The giant chose me!", "I'll tell the whole island!",
                "I couldn't say that...", "Can I tell just one person?",
                "Obviously. Look at me.", "I knew it. Taste.",
                "I always felt it!", "Me? Really me?"),
            T(K("hide one thing", "hide "), h => "Hide what everyone needs?",
                "Just for a while, then.", "I know just the thing.",
                "Ha! They'll never find it!", "The big spoon!",
                "Only for a little while.", "And give it back after?",
                "The salt. Obviously.", "They'll blame the giant.",
                "Like a treasure hunt!", "I'll hide it in a dream."),
            T(K("surprising"), h => "Something surprising?",
                "I'll think of something.", "At supper, then.",
                "Ha! Just you wait!", "I'll stand on the table!",
                "I'll try. Something small.", "What if they stare?",
                "Surprising is my trade.", "I'll tell the truth.",
                "I'll tell them my dream!", "Something with stars in it!"),

            // ----- a neighbour or a place, and nothing else that marks the whisper -----
            Person(null, h => $"{h.Name}?",
                "I'll ask {n} myself.", "We'll see.",
                "Here I come, {n}!", "Leave it to me.",
                "I'll ask {n}, gently.", "If {n} doesn't mind.",
                "Typical {n}.", "Of course it's {n}.",
                "The sky knows {n} too?", "I'll ask {n} tonight."),
            AtPlace(null, h => $"{h.PlaceCap}?",
                "Then I'll go.", "I'll go at once.",
                "I'm already going!", "Race you there!",
                "I'll go quietly.", "If you think so.",
                "In these shoes?", "Fine. For you, sky.",
                "I dreamed of that.", "I knew it!"),
        };

        /// <summary>How the whisper sends them to a place: "Climb the Ember Watch?", "Alone, in the Temple of Chimes?".</summary>
        private static string Visit(Heard h)
        {
            var l = h.Lower;
            if (l.Contains("climb")) return $"Climb {h.Place}?";
            if (l.Contains("touch")) return $"Touch {h.Place}?";
            if (l.Contains("sit alone")) return $"Alone, in {h.Place}?";
            if (l.Contains("lean over")) return $"Lean over {h.Place}?";
            if (l.Contains("stand on")) return $"Stand on {h.Place}?";
            return $"Alone, to {h.Place}?";
        }

        // Words the village answers with when it can't tell what a whisper is about: still an answer to being told
        // something, never a line that could follow anything at all.
        private static readonly string[] Plain =
        {
            "Then I will.", "Very well, giant.",
            "Right away!", "Ha! Watch me.",
            "I'll try. I will.", "If you think so.",
            "Who told you that?", "If you say so, sky.",
            "I knew it.", "I dreamed you'd say that.",
        };

        /// <summary>The temper's first or second answer, with the neighbour and the place filled in.</summary>
        private static string Closer(string[] closers, Temper t, bool second, Heard h)
        {
            var i = (int)t * 2 + (second ? 1 : 0);
            var line = closers != null && i < closers.Length ? closers[i] : Plain[Math.Min(Plain.Length - 1, i)];
            return line.Replace("{n}", h.Name ?? "them").Replace("{p}", h.Place ?? "there");
        }

        /// <summary>When there are no words to answer (a whisper too faint to quote).</summary>
        private static string Unheard(Temper t)
        {
            switch (t)
            {
                case Temper.Bold: return "Say it again, giant! Louder!";
                case Temper.Gentle: return "Was that... for me?";
                case Temper.Wry: return "Speak up, sky. I'm busy.";
                case Temper.Dreamy: return "The sky spoke to me!";
                default: return "I heard you, giant.";
            }
        }

        /// <summary>
        /// The hook and a closer, the first that fits <see cref="MaxLength"/>: the chosen closer, the other one, or the
        /// hook alone (cut if it must be).
        /// </summary>
        private static string Fit(string hook, string closer, string other)
        {
            var a = hook + " " + closer;
            if (a.Length <= MaxLength) return a;
            var b = hook + " " + other;
            if (b.Length <= MaxLength) return b;
            return hook.Length <= MaxLength ? hook : VillageText.Clip(hook, MaxLength);
        }
    }
}
