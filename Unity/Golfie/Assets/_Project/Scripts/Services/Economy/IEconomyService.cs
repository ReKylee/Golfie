using System;
using Golfie.Courses;
using System.Threading.Tasks;

namespace Golfie.Economy
{
    public interface IEconomyService
    {
        ValueTask<EconomyReceipt> ExecuteAsync(EconomyRequest request);
    }

    public static class EconomyRequests
    {
        // Create once per player action. Retry the same request, including its ID and revision.
        public static EconomyRequest RequestDailyGift(this Economy economy, EconomyReceipt last) =>
            new(Guid.NewGuid(), last.Revision, economy.Version, EconomyAction.DailyGift);

        public static EconomyRequest RequestBegin(this Economy economy, EconomyReceipt last, Course course)
        {
            return new EconomyRequest(Guid.NewGuid(), last.Revision, economy.Version, EconomyAction.Begin,
                last.Attempt.Id, course.Id);
        }

        public static EconomyRequest RequestWin(this Economy economy, EconomyReceipt last, int remainingMoves, int coinPickups,
            int stickerBits, string evidenceHash = null)
        {
            return new EconomyRequest(Guid.NewGuid(), last.Revision, economy.Version, EconomyAction.Win,
                last.Attempt.Id, remainingMoves: remainingMoves, coinPickups: coinPickups,
                stickerBits: stickerBits, evidenceHash: evidenceHash);
        }
    }
}
