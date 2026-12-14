// Text written by the AI (villager speech, thoughts, titles, chronicle lines, names) is shown in
// TextMeshPro, which reads <tags>. Nothing the model writes may restyle the book, so model text is
// made inert before it reaches a view. Plain C#: tested outside Unity.
using System;
using System.Text;

namespace Worldsmith.Core.Text
{
    public static class ModelText
    {
        private const string Open = "<noparse>";
        private const string Close = "</noparse>";

        /// <summary>
        /// For a text a view shows whole, in one TextMeshPro: wraps it in &lt;noparse&gt; so any tags in it
        /// show as written. Every closing &lt;/noparse&gt; inside the text (any casing, including ones that only
        /// form once another is removed) is removed first, so it cannot break out. Null, empty and
        /// whitespace come back unchanged, so views can still skip them.
        /// </summary>
        public static string Safe(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return text;
            return Open + RemoveIgnoringCase(text, Close) + Close;
        }

        /// <summary>
        /// For text a view will wrap, split across lines or pages, or decorate with its own tags (the
        /// chronicle, cards): a &lt;noparse&gt; pair could end up split, so angle brackets become the look-alike
        /// single guillemets instead. The words stay the same; no tag can form.
        /// </summary>
        public static string Plain(string text)
        {
            if (string.IsNullOrEmpty(text) || (text.IndexOf('<') < 0 && text.IndexOf('>') < 0)) return text;
            return text.Replace('<', '‹').Replace('>', '›');
        }

        private static string RemoveIgnoringCase(string text, string token)
        {
            // Removing one can join the halves of another ("</no</noparse>parse>"), so go until none is left.
            // Each pass removes at least one token, so this ends.
            while (true)
            {
                var at = text.IndexOf(token, StringComparison.OrdinalIgnoreCase);
                if (at < 0) return text;
                var sb = new StringBuilder(text.Length);
                var from = 0;
                while (at >= 0)
                {
                    sb.Append(text, from, at - from);
                    from = at + token.Length;
                    at = text.IndexOf(token, from, StringComparison.OrdinalIgnoreCase);
                }
                sb.Append(text, from, text.Length - from);
                text = sb.ToString();
            }
        }
    }
}
