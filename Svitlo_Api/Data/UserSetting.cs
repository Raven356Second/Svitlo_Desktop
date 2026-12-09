namespace Svitlo_Api.Data
{
    /// <summary>One per-account setting (FR-10), unique per account and key.</summary>
    public class UserSetting
    {
        /// <summary>The key of the selected queue.</summary>
        public const string SelectedQueueKey = "SelectedQueue";

        public long Id { get; set; }

        public Guid UserId { get; set; }

        public string Key { get; set; } = string.Empty;

        public string Value { get; set; } = string.Empty;
    }
}
