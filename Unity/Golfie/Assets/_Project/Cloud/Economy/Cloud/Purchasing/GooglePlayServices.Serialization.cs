using System.IO;
using Google.Apis.Auth.OAuth2;
using Newtonsoft.Json;

namespace Golfie.Cloud
{
    public sealed partial class GooglePlayServices
    {
        internal static GooglePlayPolicy ReadPolicy(string value) =>
            JsonConvert.DeserializeObject<GooglePlayPolicy>(value)
                ?? throw new InvalidDataException("Google Play policy is missing.");

        private static GoogleCredential ReadCredential(string value) =>
            GoogleCredential.FromServiceAccountCredential(CredentialFactory.FromJson<ServiceAccountCredential>(value));
    }
}
