using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Svitlo_Desktop.Services;

namespace Svitlo_Desktop.Tests.Services
{
    public class SettingsTests
    {
        private static IConfiguration Configuration(params (string Key, string? Value)[] values)
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)))
                .Build();
        }

        [Theory(DisplayName = "Treats a missing, empty, relative or plain-http API address as not configured")]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("api.example.local")]
        [InlineData("http://api.example.local/")]
        [InlineData("ftp://api.example.local/")]
        public void ParseBaseUrl_InvalidValues_ReturnsNull(string? value)
        {
            Assert.Null(ApiSettings.ParseBaseUrl(value));
        }

        [Fact(DisplayName = "Accepts an absolute https API address and adds the trailing slash that relative paths need")]
        public void ParseBaseUrl_HttpsWithoutSlash_AddsSlash()
        {
            Uri? uri = ApiSettings.ParseBaseUrl("https://svitlo.example.local:7113");

            Assert.Equal("https://svitlo.example.local:7113/", uri?.AbsoluteUri);
        }

        [Fact(DisplayName = "Uses the configured page-load timeout when it is a positive number of seconds")]
        public void FetchSettings_ValidValue_IsUsed()
        {
            FetchSettings settings = FetchSettings.FromConfiguration(
                Configuration(("Fetch:PageLoadTimeoutSeconds", "45")), NullLogger.Instance);

            Assert.Equal(TimeSpan.FromSeconds(45), settings.PageLoadTimeout);
            Assert.Equal(TimeSpan.FromSeconds(FetchSettings.DefaultChallengeSeconds), settings.ChallengeTimeout);
        }

        [Theory(DisplayName = "Falls back to the default timeouts when a value is non-numeric, zero or negative")]
        [InlineData("abc")]
        [InlineData("0")]
        [InlineData("-5")]
        public void FetchSettings_InvalidValue_UsesDefault(string value)
        {
            FetchSettings settings = FetchSettings.FromConfiguration(
                Configuration(("Fetch:PageLoadTimeoutSeconds", value), ("Fetch:ChallengeTimeoutSeconds", value)), NullLogger.Instance);

            Assert.Equal(TimeSpan.FromSeconds(FetchSettings.DefaultPageLoadSeconds), settings.PageLoadTimeout);
            Assert.Equal(TimeSpan.FromSeconds(FetchSettings.DefaultChallengeSeconds), settings.ChallengeTimeout);
        }

        [Fact(DisplayName = "Reports the API as not configured, with the default request timeout, when the address is missing")]
        public void ApiSettings_MissingAddress_IsNotConfigured()
        {
            ApiSettings settings = ApiSettings.FromConfiguration(Configuration(), NullLogger.Instance);

            Assert.False(settings.IsConfigured);
            Assert.Equal(TimeSpan.FromSeconds(ApiSettings.DefaultRequestTimeoutSeconds), settings.RequestTimeout);
        }
    }
}
