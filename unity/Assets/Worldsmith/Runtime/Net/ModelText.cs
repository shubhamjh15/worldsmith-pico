namespace Worldsmith.Net
{
    /// <summary>
    /// Kept for views that still import Worldsmith.Net: the rules live in Core
    /// (<see cref="Worldsmith.Core.Text.ModelText"/>), where they are unit-tested. New code should use that.
    /// </summary>
    public static class ModelText
    {
        /// <inheritdoc cref="Worldsmith.Core.Text.ModelText.Safe"/>
        public static string Safe(string text) => Worldsmith.Core.Text.ModelText.Safe(text);

        /// <inheritdoc cref="Worldsmith.Core.Text.ModelText.Plain"/>
        public static string Plain(string text) => Worldsmith.Core.Text.ModelText.Plain(text);
    }
}
