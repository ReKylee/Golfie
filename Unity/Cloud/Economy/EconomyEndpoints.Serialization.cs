using Newtonsoft.Json.Linq;

namespace Golfie.Cloud;

public sealed partial class EconomyEndpoints
{
    private static T ReadResponse<T>(object value) =>
        JToken.FromObject(value).ToObject<T>()
            ?? throw new InvalidDataException("Cloud Code returned an empty result.");
}
