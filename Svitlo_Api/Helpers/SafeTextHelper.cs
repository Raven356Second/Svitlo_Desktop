namespace Svitlo_Api.Helpers
{
    /// <summary>Limits text that came from a client before it is returned in a response (FR-7).</summary>
    public static class SafeTextHelper
    {
        public const int MaxMessageLength = 200;

        /// <summary>Cuts the text to <see cref="MaxMessageLength"/> characters and replaces control characters with spaces.</summary>
        public static string Limit(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            string shortened = text.Length > MaxMessageLength ? text.Substring(0, MaxMessageLength) + "…" : text;
            char[] characters = shortened.ToCharArray();
            for (int index = 0; index < characters.Length; index++)
            {
                if (char.IsControl(characters[index]))
                {
                    characters[index] = ' ';
                }
            }

            return new string(characters);
        }
    }
}
