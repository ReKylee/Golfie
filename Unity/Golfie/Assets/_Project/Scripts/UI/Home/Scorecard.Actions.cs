#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
using System;
using System.Globalization;
using Golfie.Contracts;
using Golfie.Save;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    public sealed partial class Scorecard
    {
        [SerializeField, Required] private Button roundAction, nextAbility;
        [SerializeField, Required] private TMP_Text actionLabel, nextLabel, loseLabel;

        private bool _outOfMoves, _ended, _won, _offlineResult, _watched;
        private int _selected, _previousUses;
        private string _abilityId;
        private AdPlacement? _awaitingReward;
        private bool _rewardedUndo;

        private void RefreshActions(AttemptData attempt, int coins, int diamonds)
        {
            if (_awaitingReward != null) CheckReward(attempt);
            bool blocked = _pendingCommandId != null || _awaitingReward != null;
            win.interactable = !blocked && !_ended && !_outOfMoves;
            lose.interactable = !blocked && !_ended;
            loseLabel.text = _outOfMoves ? "End round" : "Lose";
            bool current = attempt == null || attempt.CourseId == _course.Id;
            bool canAct = !blocked && current && !_save.HasOfflineAttempt && _economy.CanSpend;
            bool doubleWin = _won && !_watched && _ads?.Available(AdPlacement.Win) == true;
            var rules = current && !_ended && !_save.HasOfflineAttempt && attempt != null
                ? _economy.RoundRules(attempt) : null;
            bool continuation = _outOfMoves && rules != null && attempt.Continues < rules.Continue.DiamondPrices.Length;
            bool abilities = !_outOfMoves && rules?.Abilities.Length > 0;
            bool visible = doubleWin || (!_ended && attempt == null) || continuation || abilities;
            bool secondary = continuation ? _ads?.Available(AdPlacement.Continue) == true :
                abilities && rules.Abilities.Length > 1;
            if (roundAction.gameObject.activeSelf != visible) roundAction.gameObject.SetActive(visible);
            if (nextAbility.gameObject.activeSelf != secondary) nextAbility.gameObject.SetActive(secondary);
            if (!visible) return;

            roundAction.interactable = canAct;
            if (_ended)
            {
                actionLabel.text = "Watch ad · Double Coins";
                return;
            }
            if (attempt == null)
            {
                actionLabel.text = "Start round";
                return;
            }
            if (continuation)
            {
                var offer = rules.Continue;
                int price = offer.DiamondPrices[attempt.Continues];
                actionLabel.text = $"+{offer.ExtraMoves} moves · {price} {(price == 1 ? "Diamond" : "Diamonds")}";
                roundAction.interactable = canAct && diamonds >= price;
                nextLabel.text = "Watch ad";
                nextAbility.interactable = canAct;
                return;
            }

            var actions = rules.Abilities;
            _selected %= actions.Length;
            var ability = actions[_selected];
            _abilityId = ability.Id;
            attempt.AbilityUses.TryGetValue(_abilityId, out int uses);
            var cost = _economy.AbilityPrice(ability, uses);
            _rewardedUndo = cost > coins && _abilityId == _economy.Definition.Advertising.RewardedUndoAbilityId &&
                _ads?.Available(AdPlacement.Undo) == true;
            string priceText = _rewardedUndo ? "Watch ad" : cost == null ? "Used" :
                cost == 0 ? "Free" : $"{cost:N0} Coins";
            string name = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(_abilityId.Replace('_', ' '));
            actionLabel.text = $"{name} · {priceText}";
            roundAction.interactable = canAct && (_rewardedUndo || cost <= coins);
            nextAbility.interactable = !blocked;
            nextLabel.text = "Next";
        }

        private void UseAction()
        {
            if (!roundAction.isActiveAndEnabled || !roundAction.interactable) return;
            if (_ended) Watch(AdPlacement.Win);
            else if (_save.ActiveAttempt == null) Submit(CommandKind.Begin);
            else if (_outOfMoves) Submit(CommandKind.Continue);
            else if (_rewardedUndo) Watch(AdPlacement.Undo);
            else Submit(CommandKind.UseAbility, _abilityId);
        }

        private void NextAction()
        {
            if (!nextAbility.isActiveAndEnabled || !nextAbility.interactable) return;
            if (_outOfMoves) Watch(AdPlacement.Continue);
            else
            {
                ++_selected;
                Refresh();
            }
        }

        private async void Watch(AdPlacement placement)
        {
            if (!group.interactable || _ads?.Available(placement) != true) return;
            int visit = _visit;
            group.interactable = false;
            if (placement == AdPlacement.Undo)
                _save.ActiveAttempt.AbilityUses.TryGetValue(_abilityId, out _previousUses);
            try
            {
                bool displayed = await _ads.ShowAsync(placement);
                if (!this || visit != _visit) return;
                if (!displayed)
                {
                    status.text = "Ad unavailable";
                    return;
                }
                _watched = placement == AdPlacement.Win;
#if UNITY_EDITOR
                status.text = "Ad preview · No rewards";
#else
                _awaitingReward = placement;
                status.text = "Pending confirmation";
#endif
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Rewarded ad unavailable ({error.GetType().Name}).");
                if (this && visit == _visit) status.text = "Ad unavailable";
            }
            finally
            {
                if (this && visit == _visit)
                {
                    group.interactable = true;
                    Refresh();
                }
            }
        }

        // An SDK display callback is not a grant. Only a later protected snapshot can confirm it.
        private void CheckReward(AttemptData attempt)
        {
            switch (_awaitingReward)
            {
                case AdPlacement.Continue when attempt?.Continues > 0:
                    _outOfMoves = false;
                    status.text = $"+{_economy.RoundRules(attempt).Continue.ExtraMoves} moves";
                    break;
                case AdPlacement.Win when _save.Load(AdProgress.WinCoins) == 0:
                    status.text = "Win Coins doubled";
                    break;
                case AdPlacement.Undo when attempt != null &&
                    attempt.AbilityUses.TryGetValue(_abilityId, out int uses) && uses > _previousUses:
                    status.text = "Undo confirmed";
                    break;
                default:
                    return;
            }
            _awaitingReward = null;
        }
    }
}
#endif
