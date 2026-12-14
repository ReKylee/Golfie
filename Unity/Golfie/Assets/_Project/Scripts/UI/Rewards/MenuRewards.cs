using System;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Save;
using Golfie.Services;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.UI.Rewards
{
    /// <summary>
    /// Presents confirmed rewards once the map and wallet are visible.
    /// </summary>
    public sealed class MenuRewards : MonoBehaviour
    {
        [SerializeField, Required] private HomeScreen home;
        [SerializeField, Required] private PopupLayer popups;
        [SerializeField, Required] private DailyRewardPopup dailyRewardPopup;
        [SerializeField, Required] private CoinRewardEffect coinRewards;

        private int _coins;
        private string _courseId;
        private ISaveService _save;
        private ICourseEconomy _economy;

        private void OnEnable()
        {
            _save = ServiceProvider.Save;
            _economy = ServiceProvider.Economy;
            if (_save == null) return;
            home.Revealed += ShowRewards;
            popups.Cleared += ShowRewards;
            _save.StatusChanged += ShowRewards;
            _save.CommandsApplied += Collect;
        }

        private void OnDisable()
        {
            if (_save == null) return;
            home.Revealed -= ShowRewards;
            popups.Cleared -= ShowRewards;
            _save.StatusChanged -= ShowRewards;
            _save.CommandsApplied -= Collect;
            _coins = 0;
            _courseId = null;
            if (coinRewards) coinRewards.Clear();
        }

        private void Collect(GameCommand[] commands, BatchResult batch)
        {
            if (_economy.IsPractice || _economy.PracticingRound || batch.Status != CommandStatus.Applied) return;
            for (int i = 0; i < batch.Results.Length; i++)
            {
                var result = batch.Results[i];
                if (result.Status != CommandStatus.Applied || result.CoinsDelta <= 0) continue;
                // A combined payout from different holes has no single launch point.
                string course = commands[i].CourseId;
                _courseId = _coins == 0 || _courseId == course ? course : null;
                _coins += Math.Min(CoinRewardEffect.Capacity - _coins, result.CoinsDelta);
                if (_coins == CoinRewardEffect.Capacity && _courseId == null) break;
            }
            if (_coins > 0) ShowRewards();
        }

        private void ShowRewards()
        {
            if (!home.IsReady || !popups.IsClear || _economy.IsPractice || _economy.PracticingRound) return;
            if (_save.ActiveAttempt == null && _save.TakeGift() is { } gift)
            {
                dailyRewardPopup.Open(_economy.Definition.DailyGifts, _save.Load(SaveKeys.GiftDay),
                    new RewardDefinition { Coins = gift.CoinsDelta, Diamonds = gift.DiamondsDelta });
                return;
            }

            if (_coins == 0) return;
            coinRewards.Play(_coins, _courseId != null ? home.FindHole(_courseId) : null);
            _coins = 0;
            _courseId = null;
        }
    }
}
