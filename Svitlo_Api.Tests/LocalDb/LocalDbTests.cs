using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Svitlo_Api.Data;
using Svitlo_Api.Tests.TestInfrastructure;
using Svitlo_Contracts.Auth;
using Svitlo_Contracts.Schedules;

namespace Svitlo_Api.Tests.LocalDb
{
    /// <summary>
    /// Tests on a real SQL Server (LocalDB): the migrations and the FR-20 concurrency guarantees. Exclude them where LocalDB
    /// is not installed with <c>--filter "Category!=LocalDb"</c>.
    /// </summary>
    [Trait("Category", "LocalDb")]
    public class LocalDbTests
    {
        private static IEnumerable<DaySubmissionResult> ResultsFor(IEnumerable<SubmitScheduleResponse> responses, string queue)
        {
            return responses.SelectMany(response => response.Results).Where(result => result.Queue == queue);
        }

        [Fact(DisplayName = "Reports healthy on a database created by the project's migrations")]
        public async Task Health_MigratedDatabase_Returns200()
        {
            using (SvitloApiFactory factory = SvitloApiFactory.ForLocalDb())
            {
                HttpResponseMessage response = await factory.CreateClient().GetAsync("/health");

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }

        [Fact(DisplayName = "Checks at most five of twenty parallel wrong passwords, then refuses the correct one because the account is locked")]
        public async Task SignIn_ParallelWrongPasswords_ChecksAtMostFiveAndLocks()
        {
            using (SvitloApiFactory factory = SvitloApiFactory.ForLocalDb())
            {
                CountingPasswordHasher hasher = new CountingPasswordHasher();
                using (WebApplicationFactory<Program> counted = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IPasswordHasher<Account>>();
                    services.AddSingleton<IPasswordHasher<Account>>(hasher);
                })))
                {
                    HttpClient client = counted.CreateClient();
                    string login = ApiTestClient.NewLogin();
                    await client.RegisterAsync(login);
                    Guid accountId = await factory.QueryDatabaseAsync(db => db.Accounts.Where(account => account.Login == login).Select(account => account.Id).SingleAsync());
                    SignInRequest wrong = new SignInRequest(login, "wrong password!");

                    await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => client.PostAsJsonAsync("/api/v1/auth/sign-in", wrong)));
                    HttpResponseMessage correct = await client.PostAsJsonAsync("/api/v1/auth/sign-in", new SignInRequest(login, ApiTestClient.Password));

                    DateTime? lockedUntil = await factory.QueryDatabaseAsync(db => db.Accounts.Where(account => account.Id == accountId).Select(account => account.LockedUntilUtc).SingleAsync());
                    Assert.Equal(Svitlo_Api.Services.AccountService.MaxFailedSignIns, hasher.ChecksFor(accountId));
                    Assert.Equal(HttpStatusCode.Unauthorized, correct.StatusCode);
                    Assert.NotNull(lockedUntil);
                    Assert.True(lockedUntil > DateTime.UtcNow);
                }
            }
        }

        [Fact(DisplayName = "Saves exactly one new version when identical new content is submitted in parallel")]
        public async Task Submit_ParallelIdenticalContent_SavesOnce()
        {
            using (SvitloApiFactory factory = SvitloApiFactory.ForLocalDb())
            {
                HttpClient[] clients = new HttpClient[8];
                for (int index = 0; index < clients.Length; index++)
                {
                    clients[index] = await factory.CreateSignedInClientAsync();
                }

                await clients[0].SubmitAsync(FixtureJson.Load());
                string changed = FixtureJson.WithSlot(FixtureJson.Load(), "GPV1.1", 1, "no");

                SubmitScheduleResponse[] responses = await Task.WhenAll(clients.Select(client => client.SubmitAsync(changed)));

                List<DaySubmissionResult> results = ResultsFor(responses, "1.1").ToList();
                Assert.Single(results, result => result.Status == DaySubmissionStatus.Saved);
                Assert.Equal(7, results.Count(result => result.Status == DaySubmissionStatus.Unchanged));
                Assert.Equal(2, await factory.QueryDatabaseAsync(db => db.ScheduleSnapshots.CountAsync(snapshot => snapshot.Queue == "1.1")));
            }
        }

        [Fact(DisplayName = "Gives parallel submissions with different content consecutive versions whose hashes differ")]
        public async Task Submit_ParallelDifferentContent_SavesConsecutiveVersions()
        {
            using (SvitloApiFactory factory = SvitloApiFactory.ForLocalDb())
            {
                HttpClient first = await factory.CreateSignedInClientAsync();
                HttpClient second = await factory.CreateSignedInClientAsync();
                await first.SubmitAsync(FixtureJson.Load());
                string morning = FixtureJson.WithSlot(FixtureJson.Load(), "GPV1.1", 1, "no");
                string evening = FixtureJson.WithSlot(FixtureJson.Load(), "GPV1.1", 24, "yes");

                SubmitScheduleResponse[] responses = await Task.WhenAll(first.SubmitAsync(morning), second.SubmitAsync(evening));

                Assert.All(ResultsFor(responses, "1.1"), result => Assert.Equal(DaySubmissionStatus.Saved, result.Status));
                List<string> hashes = await factory.QueryDatabaseAsync(db => db.ScheduleSnapshots
                    .Where(snapshot => snapshot.Queue == "1.1")
                    .OrderBy(snapshot => snapshot.Version)
                    .Select(snapshot => snapshot.ContentHash)
                    .ToListAsync());
                List<int> versions = await factory.QueryDatabaseAsync(db => db.ScheduleSnapshots
                    .Where(snapshot => snapshot.Queue == "1.1")
                    .OrderBy(snapshot => snapshot.Version)
                    .Select(snapshot => snapshot.Version)
                    .ToListAsync());
                Assert.Equal(new[] { 1, 2, 3 }, versions);
                Assert.NotEqual(hashes[0], hashes[1]);
                Assert.NotEqual(hashes[1], hashes[2]);
            }
        }
    }
}
