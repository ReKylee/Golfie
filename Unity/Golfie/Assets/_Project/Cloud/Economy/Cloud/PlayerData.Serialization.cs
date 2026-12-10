using Newtonsoft.Json.Linq;

namespace Golfie.Cloud
{
    internal sealed partial class PlayerData
    {
        // Preserve an explicit JSON null inside the atomic batch; the SDK constructor rejects a CLR null.
        private static object Encode(object value) => value ?? JValue.CreateNull();

        // The server SDK exposes Cloud Save values as object; its JSON tokens retain their actual types.
        private static T Decode<T>(object value) =>
            value switch
            {
                T typed => typed,
                null    => default,
                _       => JToken.FromObject(value).ToObject<T>()
            };
    }
}
