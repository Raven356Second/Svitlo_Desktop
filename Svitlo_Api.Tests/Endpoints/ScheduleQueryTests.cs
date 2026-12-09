using System.Net;
using System.Net.Http.Json;
using Svitlo_Api.Tests.TestInfrastructure;
using Svitlo_Contracts.Schedules;

namespace Svitlo_Api.Tests.Endpoints
{
    public class ScheduleQueryTests
    {
        [Fact(DisplayName = "Lists the dates of a queue that have versions, newest first")]
        public async Task Dates_ReturnsNewestFirst()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                await client.SubmitAsync(FixtureJson.Load());
                await client.SubmitAsync(FixtureJson.Load().Replace(FixtureJson.DayKey, "1796335200", StringComparison.Ordinal));

                DateOnly[]? dates = await client.GetFromJsonAsync<DateOnly[]>("/api/v1/queues/1.1/dates");

                Assert.Equal(new[] { new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 3) }, dates);
            }
        }

        [Fact(DisplayName = "Lists every version of a queue and date in version order, with UTC times")]
        public async Task Versions_ReturnsInVersionOrder()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                await client.SubmitAsync(FixtureJson.Load());
                await client.SubmitAsync(FixtureJson.WithSlot(FixtureJson.Load(), "GPV1.1", 1, "no"));

                VersionSummaryDto[]? versions = await client.GetFromJsonAsync<VersionSummaryDto[]>("/api/v1/queues/1.1/dates/2026-12-03/versions");

                Assert.NotNull(versions);
                Assert.Equal(new[] { 1, 2 }, versions.Select(version => version.Version));
                Assert.Equal(TimeSpan.Zero, versions[0].RecordedAtUtc.Offset);
            }
        }

        [Fact(DisplayName = "Returns one version with its intervals in cells, in start order")]
        public async Task Version_ReturnsIntervals()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                await client.SubmitAsync(FixtureJson.Load());

                VersionDto? version = await client.GetFromJsonAsync<VersionDto>("/api/v1/queues/1.1/dates/2026-12-03/versions/1");

                Assert.Equal(
                    new[]
                    {
                        new IntervalDto(2, 9, IntervalKind.Definite),
                        new IntervalDto(22, 35, IntervalKind.Definite),
                        new IntervalDto(43, 48, IntervalKind.Definite),
                    },
                    version!.Intervals);
                Assert.Equal(new DateTime(2026, 12, 3, 11, 5, 0), version.SiteUpdatedAt);
            }
        }

        [Fact(DisplayName = "Answers 404 for a version that does not exist and 400 for an unknown queue")]
        public async Task Version_MissingOrUnknownQueue_ReturnsErrors()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();

                HttpResponseMessage missing = await client.GetAsync("/api/v1/queues/1.1/dates/2026-12-03/versions/1");
                HttpResponseMessage unknownQueue = await client.GetAsync("/api/v1/queues/7.1/dates");

                Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, unknownQueue.StatusCode);
            }
        }
    }
}
