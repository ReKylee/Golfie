using System;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Courses;

namespace Golfie.Economy
{
    public interface IEconomyService : IDisposable
    {
        EconomyConfig Config { get; }
        CourseCatalog Courses { get; }
        bool CanSpend { get; }
        bool IsCourseUnlocked(string courseId, int version = 0);
        bool IsOfferOpen(OfferDefinition offer);
        bool CanPurchase(OfferDefinition offer);
        Task<CommandResult> BeginAsync(string courseId);
        Task<CommandResult> CompleteAsync(int remainingMoves, int coinPickups, int stickerBits);
        Task<CommandResult> AbandonAsync();
        Task<CommandResult> ClaimDailyGiftAsync();
        Task<CommandResult> BuyAsync(OfferDefinition offer);
        Task<CommandResult> UpgradeClubAsync(int tier);
        Task<CommandResult> UseAbilityAsync(string abilityId);
        Task<CommandResult> ContinueAsync();
        Task PrepareOfflineAsync();
    }
}
