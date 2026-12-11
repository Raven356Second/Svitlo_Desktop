namespace Svitlo_Desktop.Exceptions
{
    /// <summary>
    /// The API answered with an error other than 503, or with a response the app cannot read. The message is the API's
    /// problem title when there is one, so it can be shown to the user (FR-17: "Error: …").
    /// </summary>
    public sealed class ApiRequestException : Exception
    {
        public ApiRequestException(int statusCode, string message)
            : base(message)
        {
            StatusCode = statusCode;
        }

        /// <summary>How the message starts when the API gave no problem title.</summary>
        public const string NoTitlePrefix = "The server answered HTTP ";

        public int StatusCode { get; }
    }
}
