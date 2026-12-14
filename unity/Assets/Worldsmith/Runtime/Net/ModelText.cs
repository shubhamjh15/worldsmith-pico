using System;
using System.Text;

namespace Worldsmith.Net
{
    /// <summary>
    /// Text written by the AI (villager speech, thoughts, titles, chronicle lines, names) is shown in
    /// TextMeshPro, which reads &lt;tags&gt;. Nothing the model writes may restyle the book, so model
    /// text is made inert before it reaches a view.
    /// </summary>
    public static class ModelText
    {
        private const string Open = "<noparse>";
        private const string Close = "</noparse>";

        /// <summary>
        /// For a text a view shows whole, in one TextMeshPro: wraps it in &lt;noparse&gt; so any tags in it
        /// show as written. A closing &lt;/noparse&gt; inside the text is removed first, so it cannot break out.
        /// </summary>
        public static string Safe(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return text; // nothing to show stays nothing, so views can still skip it
            var inner = RemoveIgnoringCase(text, Close);
            return Open + inner + Close;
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
            // Removing one can join the halves of another ("</no</noparse>parse>"), so go again until none is left.
            return RemoveIgnoringCase(sb.ToString(), token);
        }
    }
}
