#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
using System;
using Golfie.Advertisements;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Save;
using Golfie.Services;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    // Manual result tooling for development builds; commands still require the normal authority checks.
    public sealed class Scorecard : MonoBehaviour
    {
        [SerializeField, Required] private Popup popup;
        [SerializeField, Required] private RoundActions actions;
        [SerializeField, Required] private ElementFeedback badge, wallet, resultPulse;
        [SerializeField, Required] private TMP_Text title, balance, status, priceLabel, loseLabel;
        [SerializeField, Required] private Button win, lose, upgrade, home;

        private CourseDefinition _course;
        private RoundPhase _phase;
        private bool _offlineResult, _watched;
        private AdPlacement? _awaitingReward;
        private string _rewardAbility;
        private int _previousUses;
        private int _visit;
        private ISaveService _save;
        private IAdDisplay _ads;
        private IEconomyService _economy;
        private string _pendingCommandId;
        private CommandKind _pendingAction;

        private void Awake()
        {
            win.onClick.AddListener(() => Submit(CommandKind.Win));
            lose.onClick.AddListener(() => Submit(CommandKind.Abandon));
            upgrade.onClick.AddListener(() => Submit(CommandKind.Upgrade));
            home.onClick.AddListener(Close);
        }

        private void OnEnable()
        {
            _ads = ServiceProvider.Ads;
            if (_ads != null) _ads.Changed += Refresh;
            _save = ServiceProvider.Save;
            _economy = ServiceProvider.Economy;
            _save.ProgressChanged += Refresh;
            _save.SessionChanged += Refresh;
            _save.StatusChanged += RefreshStatus;
            _save.CommandsApplied += CommandsApplied;
            actions.Selected += Submit;
            actions.AdRequested += Watch;
        }

        private void OnDisable()
        {
            ++_visit;
            actions.Selected -= Submit;
            actions.AdRequested -= Watch;
            if (_ads != null) _ads.Changed -= Refresh;
            if (_save == null) return;
            _save.ProgressChanged -= Refresh;
            _save.SessionChanged -= Refresh;
            _save.StatusChanged -= RefreshStatus;
            _save.CommandsApplied -= CommandsApplied;
            _save = null;
            _economy = null;
        }

        internal void Open(CourseDefinition course, int hole, Action closed)
        {
            _course = course;
            _phase = RoundPhase.Playing;
            _offlineResult = _watched = false;
            _awaitingReward = null;
            _pendingCommandId = null;
            popup.Open(closed);
            bool practice = _economy.PracticingRound;
            title.text = practice ? $"Hole {hole}" : $"Test hole {hole}";
            status.text = "Choose a simulated result";
            upgrade.gameObject.SetActive(!practice);
            actions.gameObject.SetActive(!practice);
            loseLabel.text = "Lose";
            if (practice)
            {
                balance.text = ServiceProvider.Account?.LocalOnly == true
                    ? "Next hole remembered on this device"
                    : "No rewards or saved progress";
                upgrade.interactable = false;
            }
            win.interactable = lose.interactable = true;
            Refresh();
        }

        private async void Close()
        {
            if (!popup.Interactable) return;
            LockInput();
            // A late command still settles in the save. It must not replace the exit motion.
            _pendingCommandId = null;
            if (_phase == RoundPhase.Won && !_watched && _ads?.Available(AdPlacement.Interstitial) == true)
            {
                int visit = _visit;
                try { await _ads.ShowAsync(AdPlacement.Interstitial); }
                catch (Exception error) { Debug.LogWarning($"Interstitial unavailable ({error.GetType().Name})."); }
                if (!this || visit != _visit) return;
            }
            popup.Close();
        }

        private void Refresh()
        {
            if (_economy.PracticingRound) return;
            int tier = _save.Load(SaveKeys.ClubTier);
            int coins = _save.Load(SaveKeys.Coins);
            int diamonds = _save.Load(SaveKeys.Diamonds);
            balance.text = $"Club {tier}     {coins:N0} Coins     {diamonds:N0} Diamonds";
            var tiers = _economy.Definition.Club.Tiers;
            bool capped = tier >= tiers.Length - 1;
            int price = capped ? 0 : tiers[tier + 1].CoinsPrice;
            var attempt = _save.ActiveAttempt;
            priceLabel.text = capped ? "Club fully upgraded" : $"Upgrade Club for {price:N0} Coins";
            upgrade.interactable = !capped && coins >= price && attempt == null && _economy.CanSpend;
            if (_awaitingReward != null) CheckReward(attempt);
            bool blocked = _pendingCommandId != null;
            win.interactable = !blocked && _phase == RoundPhase.Playing;
            lose.interactable = !blocked && _phase is RoundPhase.Playing or RoundPhase.OutOfMoves;
            loseLabel.text = _phase == RoundPhase.OutOfMoves ? "End round" : "Lose";
            actions.Show(_phase, _course.Id, attempt, blocked, coins, diamonds);
        }

        private async void Submit(CommandKind action, string abilityId = null)
        {
            if (!isActiveAndEnabled || !popup.Interactable || !ReferenceEquals(_save, ServiceProvider.Save)) return;
            if (_economy.PracticingRound)
            {
                // A practice result is presentation only, even if the account reconnects.
                if (action is not (CommandKind.Win or CommandKind.Abandon) || !win.interactable) return;
                win.interactable = lose.interactable = false;
                if (action == CommandKind.Win && ServiceProvider.Account?.LocalOnly == true)
                {
                    var courses = _economy.Courses;
                    int next = (courses.IndexOf(_course.Id) + 1) % courses.Count;
                    ServiceProvider.Settings.NextPracticeCourse = courses[next].Id;
                }
                status.text = action == CommandKind.Win ? "Hole complete" : "Out of moves";
                return;
            }
            if (_pendingCommandId != null || action != CommandKind.Upgrade && _phase is RoundPhase.Won or RoundPhase.Ended) return;
            LockInput();
            var save = _save;
            var economy = _economy;
            var course = _course;
            int visit = _visit;
            bool Visible() => this && visit == _visit;
            status.text = "Saving";
            try
            {
                var attempt = save.ActiveAttempt;
                if (action != CommandKind.Upgrade && attempt == null)
                {
                    var begun = await economy.BeginAsync(course.Id);
                    if (!Visible() || !Applied(CommandKind.Begin, begun)) return;
                    if (action == CommandKind.Begin)
                    {
                        ShowConfirmed(action, begun);
                        return;
                    }
                    attempt = save.ActiveAttempt;
                }

                if (action != CommandKind.Upgrade && attempt?.CourseId != course.Id)
                {
                    status.text = "Finish your previous round first";
                    return;
                }
                if (action == CommandKind.Abandon && _phase == RoundPhase.Playing && economy.CanSpend && !save.HasOfflineAttempt &&
                    attempt.Continues < economy.RoundRules(attempt).Continue.DiamondPrices.Length)
                {
                    _phase = RoundPhase.OutOfMoves;
                    status.text = "Out of moves";
                    return;
                }

                CommandResult result;
                switch (action)
                {
                    case CommandKind.Win:
                        var rules = economy.RoundRules(attempt);
                        int moves = attempt.Continues > 0 ? rules.Continue.ExtraMoves : rules.Courses[course.Id].Course.MoveLimit;
                        _offlineResult = save.HasOfflineAttempt;
                        result = await economy.CompleteAsync(moves - 1, 0, 0);
                        break;
                    case CommandKind.Abandon:
                        result = await economy.AbandonAsync();
                        break;
                    case CommandKind.UseAbility:
                        result = await economy.UseAbilityAsync(abilityId);
                        break;
                    case CommandKind.Continue:
                        result = await economy.ContinueAsync();
                        break;
                    case CommandKind.Upgrade:
                        result = await economy.UpgradeClubAsync(save.Load(SaveKeys.ClubTier) + 1);
                        break;
                    default:
                        return;
                }
                if (!Visible() || !Applied(action, result)) return;
                ShowConfirmed(action, result);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (Visible()) status.text = "Could not save. Return Home to retry.";
            }
            finally
            {
                if (Visible())
                {
                    popup.Interactable = true;
                    Refresh();
                }
            }
        }

        private void RefreshStatus()
        {
            if (_pendingCommandId != null)
            {
                if (_save.NeedsReview) status.text = _save.SyncMessage;
                else if (_save.IsSyncing) status.text = "Saving";
                else if (_save.PendingCount > 0) status.text = "Pending confirmation";
                else
                {
                    _pendingCommandId = null;
                    status.text = "The request was not applied. Try again.";
                }
            }
            Refresh();
        }

        private void CommandsApplied(GameCommand[] commands, BatchResult batch)
        {
            if (_pendingCommandId == null) return;
            foreach (var result in batch.Results)
            {
                if (result.Id != _pendingCommandId) continue;
                var action = _pendingAction;
                _pendingCommandId = null;
                if (Applied(action, result)) ShowConfirmed(action, result);
                Refresh();
                return;
            }
        }

        private void ShowConfirmed(CommandKind action, CommandResult result)
        {
            if (action == CommandKind.Win) _phase = _offlineResult ? RoundPhase.Ended : RoundPhase.Won;
            else if (action == CommandKind.Abandon) _phase = RoundPhase.Ended;
            else if (_phase == RoundPhase.OutOfMoves) _phase = RoundPhase.Playing;
            status.text = action switch
            {
                CommandKind.Begin => "Choose a simulated result",
                CommandKind.Win => $"You won {result.CoinsDelta:N0} Coins",
                CommandKind.Abandon => "Out of moves",
                CommandKind.UseAbility => "Ability used",
                CommandKind.Continue => $"+{result.ExtraMoves} moves",
                _ => "Club upgraded"
            };

            resultPulse.Play();
            badge.Play();
            if (result.CoinsDelta != 0 || result.DiamondsDelta != 0) wallet.Play();
        }

        private void LockInput()
        {
            popup.Interactable = false;
            // A later purchase or ability use must never be presented as an ad reward.
            _awaitingReward = null;
            resultPulse.Finish();
            wallet.Finish();
            badge.Finish();
        }

        private async void Watch(AdPlacement placement, string abilityId)
        {
            if (!popup.Interactable || _ads?.Available(placement) != true) return;
            LockInput();
            int visit = _visit;
            try
            {
                if (placement == AdPlacement.Undo)
                {
                    _rewardAbility = abilityId;
                    _save.ActiveAttempt.AbilityUses.TryGetValue(abilityId, out _previousUses);
                }
                bool displayed = await _ads.ShowAsync(placement);
                if (!this || visit != _visit) return;
                if (!displayed)
                {
                    status.text = "Ad unavailable";
                    return;
                }
                _watched = true;
#if UNITY_EDITOR
                status.text = "Ad previews give no rewards";
#else
                _awaitingReward = placement;
                status.text = "Reward unconfirmed";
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
                    popup.Interactable = true;
                    Refresh();
                }
            }
        }

        // Only the protected snapshot confirms the reward for the selected offer.
        private void CheckReward(AttemptData attempt)
        {
            switch (_awaitingReward)
            {
                case AdPlacement.Continue when attempt?.Continues > 0:
                    _phase = RoundPhase.Playing;
                    status.text = $"+{_economy.RoundRules(attempt).Continue.ExtraMoves} moves";
                    break;
                case AdPlacement.Win when _save.Load(AdProgress.WinCoins) == 0:
                    status.text = "Win Coins doubled";
                    break;
                case AdPlacement.Undo when attempt != null &&
                    attempt.AbilityUses.TryGetValue(_rewardAbility, out int uses) && uses > _previousUses:
                    status.text = "Undo confirmed";
                    break;
                default:
                    return;
            }
            _awaitingReward = null;
        }

        private bool Applied(CommandKind action, CommandResult result)
        {
            if (result.Status == CommandStatus.Applied) return true;
            if (result.Status == CommandStatus.Pending)
            {
                _pendingCommandId = result.Id;
                _pendingAction = action;
            }
            status.text = result.Status == CommandStatus.Pending
                ? "Pending confirmation" : result.Reason ?? "Could not save. Check your connection.";
            return false;
        }
    }
}
#endif
