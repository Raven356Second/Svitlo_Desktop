using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Svitlo_Api.Tests.TestInfrastructure;
using Svitlo_Contracts.Settings;

namespace Svitlo_Api.Tests.Endpoints
{
    public class SettingsEndpointTests
    {
        private const string Route = "/api/v1/settings/queue";

        [Fact(DisplayName = "Returns no queue before one is saved, then the saved queue, updating the single row")]
        public async Task Queue_SaveAndUpdate_KeepsOneRow()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();

                QueueSettingDto? initial = await client.GetFromJsonAsync<QueueSettingDto>(Route);
                await client.PutAsJsonAsync(Route, new QueueSettingDto("2.1"));
                HttpResponseMessage update = await client.PutAsJsonAsync(Route, new QueueSettingDto("5.2"));
                QueueSettingDto? saved = await client.GetFromJsonAsync<QueueSettingDto>(Route);

                Assert.Null(initial!.Queue);
                Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
                Assert.Equal("5.2", saved!.Queue);
                Assert.Equal(1, await factory.QueryDatabaseAsync(db => db.UserSettings.CountAsync()));
            }
        }

        [Fact(DisplayName = "Keeps each account's queue separate")]
        public async Task Queue_TwoAccounts_AreIsolated()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient first = await factory.CreateSignedInClientAsync();
                HttpClient second = await factory.CreateSignedInClientAsync();

                await first.PutAsJsonAsync(Route, new QueueSettingDto("3.2"));
                await second.PutAsJsonAsync(Route, new QueueSettingDto("1.1"));

                Assert.Equal("3.2", (await first.GetFromJsonAsync<QueueSettingDto>(Route))!.Queue);
                Assert.Equal("1.1", (await second.GetFromJsonAsync<QueueSettingDto>(Route))!.Queue);
            }
        }

        [Fact(DisplayName = "Rejects a value that is not one of the 12 queues with 400 and keeps the saved queue")]
        public async Task Queue_UnknownValue_Returns400()
        {
            using (SvitloApiFactory factory = new SvitloApiFactory())
            {
                HttpClient client = await factory.CreateSignedInClientAsync();
                await client.PutAsJsonAsync(Route, new QueueSettingDto("4.1"));

                HttpResponseMessage response = await client.PutAsJsonAsync(Route, new QueueSettingDto("7.1"));

                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                Assert.Equal("4.1", (await client.GetFromJsonAsync<QueueSettingDto>(Route))!.Queue);
            }
        }
    }
}
