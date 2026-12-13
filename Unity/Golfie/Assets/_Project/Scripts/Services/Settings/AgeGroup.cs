namespace Golfie.Services
{
    public enum AgeGroup { Unknown, Under13, Teen, Adult }

    /// <summary>
    /// Local play needs no identity. The store challenge cannot verify parental consent for UGS.
    /// </summary>
    public static class AgePolicy
    {
        public const string PreferenceKey = "Golfie.age";

        public static bool AllowsCloudPlay(this AgeGroup age) => age is AgeGroup.Teen or AgeGroup.Adult;

        // Eligibility only. Analytics and advertising each require their own opt-in.
        public static bool AllowsTracking(this AgeGroup age) => age == AgeGroup.Adult;

        public static AgeGroup FromYears(int years) => years switch
        {
            < 1 or > 120 => AgeGroup.Unknown,
            < 13 => AgeGroup.Under13,
            < 18 => AgeGroup.Teen,
            _ => AgeGroup.Adult
        };
    }
}
