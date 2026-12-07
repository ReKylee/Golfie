#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
using System;
using Golfie.Courses;
using Golfie.Contracts;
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
    public sealed class Scorecard : MonoBehaviour
    {
        [SerializeField, Required] private CanvasGroup group;
        [SerializeField, Required] private RectTransform card, shadow, badge, wallet;
        [SerializeField, Required] private TMP_Text title, balance, status, priceLabel;
        [SerializeField, Required] private Button win, lose, upgrade, home;

        private Course _course;
        private Action _closed;
        private MotionHandle _motion;
        private int _visit;

        private void Awake()
        {
            win.onClick.AddListener(() => Submit(CommandKind.Win));
            lose.onClick.AddListener(() => Submit(CommandKind.Abandon));
            upgrade.onClick.AddListener(() => Submit(CommandKind.Upgrade));
            home.onClick.AddListener(Close);
        }

        private void OnDisable()
        {
            ++_visit;
            _motion.TryCancel();
        }

        internal void Open(Course course, int hole, Action closed)
        {
            _course = course;
            _closed = closed;
            gameObject.SetActive(true);
            title.text = $"Test hole {hole}";
            status.text = "Choose a simulated result";
            win.interactable = lose.interactable = true;
            wallet.localScale = status.transform.localScale = Vector3.one;
            badge.localRotation = Quaternion.identity;
            Refresh();

            Vector2 room = ((RectTransform)transform).rect.size;
            var fit = Vector3.one * Mathf.Min(1, Mathf.Min(room.x / (card.rect.width + 100), room.y / (card.rect.height + 320)));
            shadow.localScale = fit;
            group.interactable = false;
            _motion = LSequence.Create()
                .Append(LMotion.Create(0f, 1f, 0.24f).BindToAlpha(group))
                .Join(LMotion.Create(fit * 0.76f, fit, 0.45f).WithEase(Ease.OutBack).BindToLocalScale(card))
                .Join(LMotion.Create(-5f, 0f, 0.53f).WithEase(Ease.OutElastic).BindToLocalEulerAnglesZ(card))
                .Run(builder => builder.WithOnComplete(() => group.interactable = true));
        }

        private void Close()
        {
            group.interactable = false;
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
            var save = ServiceProvider.Save;
            var economy = ServiceProvider.Economy;
            int tier = save.Load(SaveKeys.ClubTier);
            int coins = save.Load(SaveKeys.Coins);
            balance.text = $"Club tier {tier}     {coins:N0} Coins";
            var tiers = economy.Config.Definition?.Club.Tiers;
            bool capped = tiers != null && tier >= tiers.Length - 1;
            int price = tiers == null || capped ? 0 : tiers[tier + 1].CoinsPrice;
            priceLabel.text = tiers == null ? "Connect to load upgrades" :
                capped ? "Club fully upgraded" : $"Upgrade Club for {price:N0} Coins";
            upgrade.interactable = tiers != null && !capped && coins >= price &&
                save.ActiveAttempt == null && economy.CanSpend;
        }

        private async void Submit(CommandKind action)
        {
            if (!group.interactable) return;
            var save = ServiceProvider.Save;
            var economy = ServiceProvider.Economy;
            var course = _course;
            int visit = _visit;
            bool Visible() => this && visit == _visit;
            group.interactable = false;
            status.text = "Saving";
            try
            {
                if (action != CommandKind.Upgrade && save.ActiveAttempt?.CourseId != course.Id)
                {
                    var begun = await economy.BeginAsync(course);
                    if (!Visible() || !Applied(begun)) return;
                }
                CommandResult result;
                if (action == CommandKind.Win)
                {
                    var attempt = save.ActiveAttempt;
                    var assignedCourse = attempt == null ? null : economy.Config.FindCourse(course.Id, attempt.RulesVersion);
                    if (assignedCourse == null)
                    {
                        status.text = "Connect to load this round's rules";
                        return;
                    }
                    result = await economy.CompleteAsync(assignedCourse.MoveLimit - 1, 0, 0);
                }
                else if (action == CommandKind.Abandon)
                    result = await economy.AbandonAsync();
                else
                    result = await economy.UpgradeClubAsync(save.Load(SaveKeys.ClubTier) + 1);
                if (!Visible() || !Applied(result)) return;
                if (action != CommandKind.Upgrade)
                    win.interactable = lose.interactable = false;
                status.text = action switch
                {
                    CommandKind.Win => $"You won {result.CoinsDelta:N0} Coins",
                    CommandKind.Abandon => "Out of moves",
                    _ => "Club upgraded"
                };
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

        private bool Applied(CommandResult result)
        {
            if (result.Status == CommandStatus.Applied) return true;
            status.text = result.Status == CommandStatus.Pending
                ? "Pending confirmation" : result.Reason ?? "Could not save. Check your connection.";
            win.interactable = lose.interactable = false;
            return false;
        }
    }
}
#endif
