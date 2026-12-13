using System;
using Golfie.Contracts;
using Golfie.Save;
using Golfie.UI.Rewards;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.UI
{
    public sealed partial class HomeScreen
    {
        [Header("Rewards")]
        [SerializeField, Required] private DailyRewardPopup dailyRewardPopup;
        [SerializeField, Required] private CoinRewardEffect coinRewards;

        private int _rewardCoinCount;

        private void OnCommandsApplied(GameCommand[] _, BatchResult batch)
        {
            if (_economy.IsPractice || _economy.PracticingRound || batch.Status != CommandStatus.Applied) return;
            foreach (CommandResult result in batch.Results)
            {
                if (_rewardCoinCount == CoinRewardEffect.Capacity) break;
                if (result.Status != CommandStatus.Applied || result.CoinsDelta <= 0) continue;
                _rewardCoinCount = Math.Min(CoinRewardEffect.Capacity,
                    _rewardCoinCount + Math.Min(result.CoinsDelta, CoinRewardEffect.Capacity));
            }
            ShowRewardCoins();
        }

        private void ShowRewardCoins()
        {
            if (_rewardCoinCount == 0 || !IsReady) return;
            coinRewards.Play(_rewardCoinCount);
            _rewardCoinCount = 0;
        }

        private void RefreshGiftDefinitions()
        {
            if (!_economy.IsPractice)
                dailyRewardPopup.Initialize(_economy.Definition.DailyGifts);
        }

        private void ShowPendingGift()
        {
            if (!IsReady || _economy.PracticingRound || _save.ActiveAttempt != null) return;
            var gift = _save.TakeGift();
            if (gift == null) return;
            dailyRewardPopup.Open(_save.Load(SaveKeys.GiftDay));
            if (gift.CoinsDelta > 0)
                coinRewards.Play(Math.Min(CoinRewardEffect.Capacity, gift.CoinsDelta));
        }
    }
}
