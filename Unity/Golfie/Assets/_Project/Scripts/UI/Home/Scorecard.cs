#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
using System;
using Golfie.Advertisements;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Save;
using Golfie.Services;
using LitMotion;
using LitMotion.Extensions;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    // Manual result tooling for development builds; commands still require the normal authority checks.
    public sealed partial class Scorecard : MonoBehaviour
    {
        [SerializeField, Required] private CanvasGroup group;
        [SerializeField, Required] private RectTransform card, shadow, badge, wallet;
        [SerializeField] private Vector2 fitPadding;
        [SerializeField, Required] private TMP_Text title, balance, status, priceLabel;
        [SerializeField, Required] private Button win, lose, upgrade, home;

        private CourseDefinition _course;
        private Action _closed;
        private MotionHandle _motion;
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
            roundAction.onClick.AddListener(UseAction);
            nextAbility.onClick.AddListener(NextAction);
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
        }

        private void OnDisable()
        {
            ++_visit;
            _motion.TryCancel();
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
            _outOfMoves = _ended = _won = _offlineResult = _watched = false;
            _selected = 0;
            _awaitingReward = null;
            _closed = closed;
            _pendingCommandId = null;
            gameObject.SetActive(true);
            bool practice = _economy.PracticingRound;
            title.text = practice ? $"Hole {hole}" : $"Test hole {hole}";
            status.text = "Choose a simulated result";
            upgrade.gameObject.SetActive(!practice);
            roundAction.gameObject.SetActive(!practice);
            nextAbility.gameObject.SetActive(false);
            loseLabel.text = "Lose";
            if (practice)
            {
                balance.text = "No rewards or saved progress";
                upgrade.interactable = false;
            }
            win.interactable = lose.interactable = true;
            wallet.localScale = status.transform.localScale = Vector3.one;
            badge.localRotation = Quaternion.identity;
            Refresh();

            Vector2 room = ((RectTransform)transform).rect.size;
            var fit = Vector3.one * Mathf.Min(1, Mathf.Min(room.x / (card.rect.width + fitPadding.x), room.y / (card.rect.height + fitPadding.y)));
            shadow.localScale = fit;
            group.interactable = false;
            _motion = LSequence.Create()
                .Append(LMotion.Create(0f, 1f, 0.24f).BindToAlpha(group))
                .Join(LMotion.Create(fit * 0.76f, fit, 0.45f).WithEase(Ease.OutBack).BindToLocalScale(card))
                .Join(LMotion.Create(-5f, 0f, 0.53f).WithEase(Ease.OutElastic).BindToLocalEulerAnglesZ(card))
                .Run(builder => builder.WithOnComplete(() => group.interactable = true));
        }

        private async void Close()
        {
            if (!group.interactable) return;
            group.interactable = false;
            if (_won && !_watched && _ads?.Available(AdPlacement.Interstitial) == true)
            {
                int visit = _visit;
                try { await _ads.ShowAsync(AdPlacement.Interstitial); }
                catch (Exception error) { Debug.LogWarning($"Interstitial unavailable ({error.GetType().Name})."); }
                if (!this || visit != _visit) return;
            }
            _motion.TryCancel();
            _motion = LSequence.Create()
                .Append(LMotion.Create(card.localScale, card.localScale * 0.8f, 0.23f).WithEase(Ease.InBack).BindToLocalScale(card))
                .Join(LMotion.Create(1f, 0f, 0.23f).BindToAlpha(group))
                .Run(builder => builder.WithOnComplete(() =>
                {
                    gameObject.SetActive(false);
                    _closed();
                }));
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
            RefreshActions(attempt, coins, diamonds);
        }

        private async void Submit(CommandKind action, string abilityId = null)
        {
            if (!isActiveAndEnabled || !group.interactable || !ReferenceEquals(_save, ServiceProvider.Save)) return;
            if (_economy.PracticingRound)
            {
                // A practice result is presentation only, even if the account reconnects.
                if (action is not (CommandKind.Win or CommandKind.Abandon) || !win.interactable) return;
                win.interactable = lose.interactable = false;
                status.text = action == CommandKind.Win ? "Hole complete" : "Out of moves";
                return;
            }
            if (_ended && action != CommandKind.Upgrade || _pendingCommandId != null) return;
            var save = _save;
            var economy = _economy;
            var course = _course;
            int visit = _visit;
            bool Visible() => this && visit == _visit;
            group.interactable = false;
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
                if (action == CommandKind.Abandon && !_outOfMoves && economy.CanSpend && !save.HasOfflineAttempt &&
                    attempt.Continues < economy.RoundRules(attempt).Continue.DiamondPrices.Length)
                {
                    _outOfMoves = true;
                    status.text = "Out of moves";
                    return;
                }

                CommandResult result;
                switch (action)
                {
                    case CommandKind.Win:
                        var rules = economy.RoundRules(attempt);
                        int moves = attempt.Continues > 0 ? rules.Continue.ExtraMoves : rules.Courses[course.Id].MoveLimit;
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
                    group.interactable = true;
                    Refresh();
                    _motion.TryCancel();
                    _motion = LSequence.Create()
                        .Append(LMotion.Punch.Create(Vector3.one, Vector3.one * 0.18f, 0.46f)
                            .BindToLocalScale(status.transform))
                        .Join(LMotion.Punch.Create(Vector3.one, Vector3.one * 0.09f, 0.42f)
                            .BindToLocalScale(wallet.transform))
                        .Join(LMotion.Create(-180f, 0f, 0.55f).WithEase(Ease.OutBack)
                            .BindToLocalEulerAnglesZ(badge))
                        .Run();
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
            if (action is CommandKind.Win or CommandKind.Abandon)
            {
                _ended = true;
                _won = action == CommandKind.Win && !_offlineResult;
            }
            _outOfMoves = false;
            status.text = action switch
            {
                CommandKind.Begin => "Choose a simulated result",
                CommandKind.Win => $"You won {result.CoinsDelta:N0} Coins",
                CommandKind.Abandon => "Out of moves",
                CommandKind.UseAbility => "Ability used",
                CommandKind.Continue => $"+{result.ExtraMoves} moves",
                _ => "Club upgraded"
            };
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
