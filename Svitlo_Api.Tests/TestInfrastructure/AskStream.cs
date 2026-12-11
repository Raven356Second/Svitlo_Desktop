using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using Svitlo_Contracts.Ask;

namespace Svitlo_Api.Tests.TestInfrastructure
{
    /// <summary>Calls <c>POST /api/v1/ask</c> and reads its server-sent events in the tests.</summary>
    public static class AskStream
    {
        public static Task<HttpResponseMessage> PostAskAsync(this HttpClient client, string question, string queue = "1.1")
        {
            HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/ask")
            {
                Content = JsonContent.Create(new AskRequest(question, queue)),
            };
            return client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        }

        /// <summary>Reads every event to the end of the stream.</summary>
        public static async Task<List<SseItem<string>>> ReadEventsAsync(this HttpResponseMessage response)
        {
            List<SseItem<string>> events = new List<SseItem<string>>();
            using (Stream stream = await response.Content.ReadAsStreamAsync())
            {
                await foreach (SseItem<string> item in SseParser.Create(stream).EnumerateAsync())
                {
                    events.Add(item);
                }
            }

            return events;
        }

        public static T Payload<T>(this SseItem<string> item)
        {
            return JsonSerializer.Deserialize<T>(item.Data, JsonSerializerOptions.Web)!;
        }
    }
}
