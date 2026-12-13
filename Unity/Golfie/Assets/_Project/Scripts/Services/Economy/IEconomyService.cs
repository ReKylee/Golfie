using System;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Courses;

namespace Golfie.Economy
{
    public enum OfferAvailability { Closed, BrowseOnly, Owned, LimitReached, InsufficientFunds, Purchasable }

    public interface IEconomyAssignment
    {
        EconomyDefinition Definition { get; }
        bool CanSpend { get; }
    }

    public interface ICourseEconomy : IEconomyAssignment
    {
        CourseCatalog Courses { get; }
        string BundledMapAddress { get; }
        void SwitchArea();
        bool IsPractice { get; }
        bool PracticingRound { get; set; }
        bool ShouldPractice(CourseDefinition course);
        (int BestStars, bool Unlocked) GetCourseProgress(CourseDefinition course,
            (string Id, int Stars) previous = default);
    }

    public interface IShopEconomy : IEconomyAssignment
    {
        event Action SaleWindowChanged;
        ShopEligibility Shop { get; }
        Task<CommandResult> BuyAsync(OfferDefinition offer);
    }

    /// <summary>
    /// Submits player actions against the terms accepted for the active round.
    /// </summary>
    public interface IEconomyService : ICourseEconomy, IShopEconomy
    {
        EconomyDefinition RoundRules(AttemptData attempt);
        int? AbilityPrice(AbilityDefinition ability, int uses);
        Task<CommandResult> BeginAsync(string courseId);
        Task<CommandResult> UseAbilityAsync(string abilityId);
        Task<CommandResult> ContinueAsync();
        Task<CommandResult> CompleteAsync(int remainingMoves, int coinPickups, int stickerBits);
        Task<CommandResult> AbandonAsync();
        Task<CommandResult> UpgradeClubAsync(int tier);
    }

    /// <summary>
    /// The player session owns the installation lifetime and its next local availability change.
    /// </summary>
    internal interface IPlayerEconomy : IEconomyService, IDisposable
    {
        Task PracticeEnded { get; }
        long NextContentBoundary(long now);
        void NotifyWindowChanged();
    }
}
