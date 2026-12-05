using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Golfie.Server;

internal static class RemoteConfig
{
    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false, MaxDepth = 32 };

    // Admin defaults are independent of player targeting. Only the release publisher needs these credentials.
    public static async Task VerifyAsync(string project, string environment, string keyId, string secret,
        int version, (string Economy, string Courses) approved, HttpMessageHandler? transport = null)
    {
        using var economy = JsonDocument.Parse(approved.Economy, Strict);
        using var courses = JsonDocument.Parse(approved.Courses, Strict);
        if (version <= 0 || economy.RootElement.GetProperty("version").GetInt32() != version)
            throw new InvalidDataException("The approved economy does not match the requested version.");

        using var http = new HttpClient(transport ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(30),
            MaxResponseContentBufferSize = 4 * 1024 * 1024
        };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes(keyId + ":" + secret)));
        string url = $"https://services.api.unity.com/remote-config/v1/projects/{Guid.Parse(project)}/environments/{Guid.Parse(environment)}/configs";
        using var response = JsonDocument.Parse(await http.GetByteArrayAsync(url), Strict);
        var config = FindOne(response.RootElement.GetProperty("configs"), "type", "settings");
        if (config.GetProperty("projectId").GetString() != project ||
            config.GetProperty("environmentId").GetString() != environment)
            throw new InvalidDataException("Remote Config returned settings for a different project or environment.");

        var entries = config.GetProperty("value");
        VerifyEntry(entries, "economy_v2", economy.RootElement);
        VerifyEntry(entries, "courses_v2", courses.RootElement);
    }

    private static void VerifyEntry(JsonElement entries, string key, JsonElement approved)
    {
        var entry = FindOne(entries, "key", key);
        if (entry.GetProperty("type").GetString() != "json")
            throw new InvalidDataException($"Remote Config setting {key} must have type json.");

        var value = entry.GetProperty("value");
        using var decoded = value.ValueKind == JsonValueKind.String ? JsonDocument.Parse(value.GetString()!, Strict) : null;
        // Compare by value. Archive the original export so __type stays first for DataContractJsonSerializer.
        if (approved.ValueKind != JsonValueKind.Object || !JsonElement.DeepEquals(approved, decoded?.RootElement ?? value))
            throw new InvalidDataException($"Remote Config setting {key} differs from the approved export.");
    }

    private static JsonElement FindOne(JsonElement array, string field, string name)
    {
        var matches = array.EnumerateArray().Where(x => x.GetProperty(field).GetString() == name).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] :
            throw new InvalidDataException($"Expected exactly one Remote Config entry for {name}.");
    }
}
