using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Svitlo_Api.Data;
using Svitlo_Api.Tests.TestInfrastructure;
using Svitlo_Contracts.Auth;
using Svitlo_Contracts.Schedules;

namespace Svitlo_Api.Tests.Endpoints
{
    public class ScheduleSubmissionTests
    {
        private static DaySubmissionResult ResultFor(SubmitScheduleResponse response, string queue)
        {
            return response.Results.Single(result => result.Queue == queue && result.ScheduleDate == FixtureJson.Date);
        }

        [Fact(DisplayName = "Saves version 1 of every queue on first submission, with the account from the token and the server's time")]
        public async Task Submit_FirstTime_SavesVersionOneForAllQueues()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                TokenResponse tokens = await factory.CreateClient().RegisterAsync(ApiTestClient.NewLogin());
                DateTime before = DateTime.UtcNow.AddMinutes(-1);

                SubmitScheduleResponse response = await factory.CreateClientWithToken(tokens.AccessToken).SubmitAsync(FixtureJson.Load());

                Assert.Equal(12, response.Results.Count);
                Assert.All(response.Results, result => Assert.Equal(DaySubmissionStatus.Saved, result.Status));
                Assert.All(response.Results, result => Assert.Equal(1, result.Version));
                ScheduleSnapshot snapshot = await factory.QueryDatabaseAsync(
                    db => db.ScheduleSnapshots.Include(candidate => candidate.Intervals).SingleAsync(candidate => candidate.Queue == "1.1"));
                Assert.Equal(Guid.Parse(new JsonWebToken(tokens.AccessToken).Subject), snapshot.CreatedByUserId);
                Assert.True(snapshot.RecordedAtUtc > before);
                Assert.Equal(new DateTime(2026, 12, 3, 11, 5, 0), snapshot.SiteUpdatedAt);
                Assert.Equal(3, snapshot.Intervals.Count);
            }
        }

        [Fact(DisplayName = "Saves nothing when the same content is submitted again, even by another account")]
        public async Task Submit_SameContentByAnotherAccount_IsUnchanged()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                await (await factory.CreateSignedInClientAsync()).SubmitAsync(FixtureJson.Load());

                SubmitScheduleResponse second = await (await factory.CreateSignedInClientAsync()).SubmitAsync(FixtureJson.Load());

                Assert.All(second.Results, result => Assert.Equal(DaySubmissionStatus.Unchanged, result.Status));
                Assert.Equal(12, await factory.QueryDatabaseAsync(db => db.ScheduleSnapshots.CountAsync()));
            }
        }

        [Fact(DisplayName = "Saves version 2 only for the queue whose intervals changed")]
        public async Task Submit_OneQueueChanged_SavesOnlyThatQueue()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                await client.SubmitAsync(FixtureJson.Load());

                SubmitScheduleResponse response = await client.SubmitAsync(FixtureJson.WithSlot(FixtureJson.Load(), "GPV1.1", 1, "no"));

                Assert.Equal(DaySubmissionStatus.Saved, ResultFor(response, "1.1").Status);
                Assert.Equal(2, ResultFor(response, "1.1").Version);
                Assert.Equal(11, response.Results.Count(result => result.Status == DaySubmissionStatus.Unchanged));
            }
        }

        [Fact(DisplayName = "Saves a new version when only the outage kind changed from Definite to Possible")]
        public async Task Submit_KindOnlyChanged_SavesNewVersion()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                await client.SubmitAsync(FixtureJson.Load());
                string possible = FixtureJson.Load();
                for (int hour = 2; hour <= 4; hour++)
                {
                    possible = FixtureJson.WithSlot(possible, "GPV1.1", hour, "maybe");
                }

                SubmitScheduleResponse response = await client.SubmitAsync(possible);

                Assert.Equal(DaySubmissionStatus.Saved, ResultFor(response, "1.1").Status);
            }
        }

        [Fact(DisplayName = "Saves a day without outages as a version with zero intervals")]
        public async Task Submit_OutagesRemoved_SavesEmptyVersion()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                await client.SubmitAsync(FixtureJson.Load());

                SubmitScheduleResponse response = await client.SubmitAsync(FixtureJson.WithAllHours(FixtureJson.Load(), "GPV1.1", "yes"));

                Assert.Equal(DaySubmissionStatus.Saved, ResultFor(response, "1.1").Status);
                int intervals = await factory.QueryDatabaseAsync(db => db.ScheduleSnapshots
                    .Where(snapshot => snapshot.Queue == "1.1" && snapshot.Version == 2)
                    .SelectMany(snapshot => snapshot.Intervals)
                    .CountAsync());
                Assert.Equal(0, intervals);
            }
        }

        [Fact(DisplayName = "Skips changed content as stale when the site's update time is older, but saves it when equal")]
        public async Task Submit_OlderUpdateTime_IsStale()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                await client.SubmitAsync(FixtureJson.Load());
                string changed = FixtureJson.WithSlot(FixtureJson.Load(), "GPV1.1", 1, "no");

                SubmitScheduleResponse older = await client.SubmitAsync(FixtureJson.WithUpdate(changed, "03.12.2026 10:00"));
                SubmitScheduleResponse equal = await client.SubmitAsync(FixtureJson.WithUpdate(changed, "03.12.2026 11:05"));

                Assert.Equal(DaySubmissionStatus.Stale, ResultFor(older, "1.1").Status);
                Assert.Equal(1, ResultFor(older, "1.1").Version);
                Assert.Equal(DaySubmissionStatus.Saved, ResultFor(equal, "1.1").Status);
            }
        }

        [Fact(DisplayName = "Ignores a site update time in the future, so it cannot make later real submissions stale")]
        public async Task Submit_FutureUpdateTime_IsIgnored()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                string forged = FixtureJson.WithUpdate(FixtureJson.WithAllHours(FixtureJson.Load(), "GPV1.1", "no"), "31.12.2099 00:00");

                SubmitScheduleResponse forgedResult = await client.SubmitAsync(forged);
                SubmitScheduleResponse realResult = await client.SubmitAsync(FixtureJson.Load());

                Assert.Equal(DaySubmissionStatus.Saved, ResultFor(forgedResult, "1.1").Status);
                Assert.Equal(DaySubmissionStatus.Saved, ResultFor(realResult, "1.1").Status);
                DateTime? storedUpdate = await factory.QueryDatabaseAsync(db => db.ScheduleSnapshots
                    .Where(snapshot => snapshot.Queue == "1.1" && snapshot.Version == 1)
                    .Select(snapshot => snapshot.SiteUpdatedAt)
                    .SingleAsync());
                Assert.Null(storedUpdate);
            }
        }

        [Fact(DisplayName = "Saves changed content without a stale check when the site's update time is missing")]
        public async Task Submit_NoUpdateTime_SkipsStaleCheck()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                await client.SubmitAsync(FixtureJson.Load());
                string changed = FixtureJson.WithSlot(FixtureJson.Load(), "GPV1.1", 1, "no");

                SubmitScheduleResponse response = await client.SubmitAsync(FixtureJson.WithUpdate(changed, null));

                Assert.Equal(DaySubmissionStatus.Saved, ResultFor(response, "1.1").Status);
            }
        }

        [Fact(DisplayName = "Reports a day that fails to parse and still saves the other queues")]
        public async Task Submit_OneQueueUnparsable_OthersSaved()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();

                SubmitScheduleResponse response = await client.SubmitAsync(FixtureJson.WithSlot(FixtureJson.Load(), "GPV1.2", 3, "partial"));

                DaySubmissionResult failed = ResultFor(response, "1.2");
                Assert.Equal(DaySubmissionStatus.ParseError, failed.Status);
                Assert.Contains("partial", failed.Message);
                Assert.Equal(11, response.Results.Count(result => result.Status == DaySubmissionStatus.Saved));
            }
        }

        [Fact(DisplayName = "Rejects a submission that is not schedule JSON with 400 and saves nothing")]
        public async Task Submit_NotJson_Returns400()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();

                HttpResponseMessage response = await client.PostScheduleAsync("<html>Request unsuccessful</html>");

                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                Assert.Equal(0, await factory.QueryDatabaseAsync(db => db.ScheduleSnapshots.CountAsync()));
            }
        }

        [Fact(DisplayName = "Rejects a schedule larger than 1 MB with 413")]
        public async Task Submit_TooLarge_Returns413()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();

                HttpResponseMessage response = await client.PostScheduleAsync(new string(' ', (1024 * 1024) + 1));

                Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
            }
        }

        [Fact(DisplayName = "Rejects a submission without an access token with 401 and saves nothing")]
        public async Task Submit_NoToken_Returns401()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpResponseMessage response = await factory.CreateClient().PostScheduleAsync(FixtureJson.Load());

                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                Assert.Equal(0, await factory.QueryDatabaseAsync(db => db.ScheduleSnapshots.CountAsync()));
            }
        }
    }
}
