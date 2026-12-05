using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Server;

internal static class RemoteConfigChecks
{
    private const string Project = "4caee884-83bc-4705-88a4-1fab382d4cd2";
    private const string EnvironmentId = "1848be38-aa00-4ccb-b655-b1c148ea27cc";

    public static async Task RunAsync()
    {
        const string economy = """{"version":2,"shop":{"items":[{"__type":"Skin:#Golfie.Economy","uSKU":"com.theclub.golfie.ball.01"}]}}""";
        const string courses = """{"entries":[{"id":12}]}""";
        const string settings = $$$"""
            {"configs":[{"type":"settings","projectId":"{{{Project}}}","environmentId":"{{{EnvironmentId}}}",
            "value":[
                {"key":"other","type":"int","value":5},
                {"key":"economy_v2","type":"json","value":{"shop":{"items":[{"uSKU":"com.theclub.golfie.ball.01","__type":"Skin:#Golfie.Economy"}]},"version":2}},
                {"key":"courses_v2","type":"json","value":"{\"entries\":[{\"id\":12}]}"}
            ]}]}
            """;

        Task Verify(string body, int version = 2) =>
            RemoteConfig.VerifyAsync(Project, EnvironmentId, "test", "key", version,
                (economy, courses), new Response(body));

        await Verify(settings);
        await Reject(Verify(settings, 3));
        await Reject(Verify(settings.Replace(EnvironmentId, Project)));
        await Reject(Verify(settings.Replace("settings", "override")));
        await Reject(Verify(settings.Replace("courses_v2", "missing")));
        await Reject(Verify(settings.Replace("other", "economy_v2")));
        await Reject(Verify(settings.Replace("\"json\"", "\"string\"")));
        await Reject(Verify(settings.Replace("com.theclub.golfie.ball.01", "club")));
        await Reject(Verify(settings.Replace(":12}", ":13}")));
        await Reject(Verify(settings.Replace("\"version\":2", "\"version\":3,\"version\":2")));
    }

    private static async Task Reject(Task verification)
    {
        try
        {
            await verification;
        }
        catch (Exception error) when (error is InvalidDataException or JsonException)
        {
            return;
        }
        throw new InvalidOperationException("Unapproved Remote Config settings were accepted.");
    }

    private sealed class Response(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Method != HttpMethod.Get || request.Headers.Authorization?.ToString() != "Basic dGVzdDprZXk=" ||
                request.RequestUri.AbsoluteUri !=
                $"https://services.api.unity.com/remote-config/v1/projects/{Project}/environments/{EnvironmentId}/configs")
                throw new InvalidOperationException("Expected a scoped Remote Config admin read.");
            return Task.FromResult(new HttpResponseMessage { Content = new StringContent(body) });
        }
    }
}
