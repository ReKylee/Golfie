using System;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Courses;

namespace Golfie.Economy
{
    public enum OfferAvailability { Closed, BrowseOnly, Owned, LimitReached, InsufficientFunds, Purchasable }

    /// <summary>
    /// Presents the player's installed rules and submits actions against the terms accepted for each round.
    /// </summary>
    public interface IEconomyService : IDisposable
    {
        EconomyDefinition Definition { get; }
        CourseCatalog Courses { get; }
        string BundledMapAddress { get; }
        bool IsPractice { get; }
        bool PracticingRound { get; set; }
        bool CanSpend { get; }

        bool ShouldPractice(CourseDefinition course);
        EconomyDefinition RoundRules(AttemptData attempt);
        int? AbilityPrice(AbilityDefinition ability, int uses);
        (int BestStars, bool Unlocked) GetCourseProgress(CourseDefinition course,
            (string Id, int Stars) previous = default);

        Task<CommandResult> BeginAsync(string courseId);
        Task<CommandResult> UseAbilityAsync(string abilityId);
        Task<CommandResult> ContinueAsync();
        Task<CommandResult> CompleteAsync(int remainingMoves, int coinPickups, int stickerBits);
        Task<CommandResult> AbandonAsync();
        Task<CommandResult> UpgradeClubAsync(int tier);

        event Action SaleWindowChanged;
        ShopEligibility Shop { get; }
        Task<CommandResult> BuyAsync(OfferDefinition offer);
    }
}
