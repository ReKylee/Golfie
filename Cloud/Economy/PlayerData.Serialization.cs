using Newtonsoft.Json.Linq;

namespace Golfie.Cloud;

internal sealed partial class PlayerData
{
    // The server SDK exposes Cloud Save values as object; its JSON tokens retain their actual types.
    private static T Decode<T>(object value) =>
        value is T typed ? typed : value == null ? default : JToken.FromObject(value).ToObject<T>();
}
