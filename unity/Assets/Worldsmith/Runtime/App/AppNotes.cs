namespace Worldsmith.App
{
    /// <summary>What the book says, in its own voice, when a gesture needs a word of explanation.</summary>
    public static class AppNotes
    {
        public const string NewPage = "Swipe again, or pinch the ribbon again, to start a new page.";
        public const string NewPageControllers = "Press B or Y again, or pull the trigger on the ribbon again, to start a new page.";
        public const string NoKeyboard = "The quill can't write on this headset yet. Pinch a card.";
        public const string OfflineQuill = "Offline: the quill opens a ready world. Pick a card to choose which.";
        public const string CreationStuck = "This world wouldn't open. Pick a card to grow one that's ready.";
        public const string TimeForward = "Time only runs forward. Pull your hands apart.";
        public const string ComfortOn = "Comfort on: worlds open with a short fade, and villagers move gently.";
        public const string ComfortOff = "Comfort off: worlds rise in full.";
        /// <summary>The first page waited with no hands, no controllers and nothing picked, and opened a world itself.</summary>
        public static string NoInputOpened(string title) =>
            $"No hands or controllers found, so {(string.IsNullOrWhiteSpace(title) ? "a ready world" : title.Trim())} opened by itself.";
    }
}
