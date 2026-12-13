using System;
using System.Globalization;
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
    internal enum RoundPhase { Playing, OutOfMoves, Won, Ended }

    /// <summary>
    /// Displays the available round actions. Choosing an offer requests a command or an ad
    /// from the host. Only the committed result changes the round.
    /// </summary>
    public sealed class RoundActions : MonoBehaviour
    {
        [SerializeField, Required] private Button primary, secondary;
        [SerializeField, Required] private TMP_Text actionLabel, nextLabel;

        private IEconomyService _economy;
        private ISaveService _save;
        private IAdDisplay _ads;
        private int _selected;
        private CommandKind _command;
        private AdPlacement? _ad;
        private string _abilityId;

        internal event Action<CommandKind, string> Selected;
        internal event Action<AdPlacement, string> AdRequested;

        private void Awake()
        {
            primary.onClick.AddListener(Choose);
            secondary.onClick.AddListener(Next);
        }

        private void OnEnable()
        {
            _economy = ServiceProvider.Economy;
            _save = ServiceProvider.Save;
            _ads = ServiceProvider.Ads;
            _selected = 0;
        }

        internal void Show(RoundPhase phase, string courseId, AttemptData attempt, bool blocked, int coins, int diamonds)
        {
            bool current = attempt == null || attempt.CourseId == courseId;
            bool online = current && !_save.HasOfflineAttempt;
            bool canAct = !blocked && online && _economy.CanSpend;
            _abilityId = null;
            _ad = null;
            if (phase == RoundPhase.Won && _ads?.Available(AdPlacement.Win) == true)
            {
                _ad = AdPlacement.Win;
                Display("Watch an ad to double Coins", canAct);
                return;
            }
            if (phase == RoundPhase.Playing && attempt == null)
            {
                _command = CommandKind.Begin;
                Display("Start round", canAct);
                return;
            }
            if (online && attempt != null && phase is RoundPhase.Playing or RoundPhase.OutOfMoves)
            {
                var rules = _economy.RoundRules(attempt);
                if (phase == RoundPhase.Playing && rules.Abilities.Length > 0)
                {
                    DisplayAbility(attempt, rules.Abilities, coins, canAct, !blocked);
                    return;
                }
                var offer = rules.Continue;
                if (phase == RoundPhase.OutOfMoves && attempt.Continues < offer.DiamondPrices.Length)
                {
                    _command = CommandKind.Continue;
                    int price = offer.DiamondPrices[attempt.Continues];
                    string alternate = _ads?.Available(AdPlacement.Continue) == true ? "Watch ad" : null;
                    Display($"+{offer.ExtraMoves} moves for {price} {(price == 1 ? "Diamond" : "Diamonds")}",
                        canAct && diamonds >= price, alternate, canAct);
                    return;
                }
            }
            Display(null, false);
        }

        private void DisplayAbility(AttemptData attempt, AbilityDefinition[] abilities, int coins, bool canAct, bool canCycle)
        {
            _command = CommandKind.UseAbility;
            _selected %= abilities.Length;
            var ability = abilities[_selected];
            _abilityId = ability.Id;
            attempt.AbilityUses.TryGetValue(_abilityId, out int uses);
            var cost = _economy.AbilityPrice(ability, uses);
            bool ad = cost > coins && _abilityId == _economy.Definition.Advertising.RewardedUndoAbilityId &&
                _ads?.Available(AdPlacement.Undo) == true;
            _ad = ad ? AdPlacement.Undo : null;
            string price = ad ? "Watch ad" : cost == null ? "Used" : cost == 0 ? "Free" : $"{cost:N0} Coins";
            string name = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(_abilityId.Replace('_', ' '));
            Display($"{name}   {price}", canAct && (ad || cost <= coins), abilities.Length > 1 ? "Next" : null, canCycle);
        }

        private void Display(string action, bool enabled, string alternate = null, bool allowAlternate = false)
        {
            if (primary.gameObject.activeSelf != (action != null)) primary.gameObject.SetActive(action != null);
            if (secondary.gameObject.activeSelf != (alternate != null)) secondary.gameObject.SetActive(alternate != null);
            if (action == null) return;
            primary.interactable = enabled;
            actionLabel.text = action;
            if (alternate == null) return;
            secondary.interactable = allowAlternate;
            nextLabel.text = alternate;
        }

        private void Choose()
        {
            if (!primary.isActiveAndEnabled || !primary.IsInteractable()) return;
            if (_ad.HasValue) AdRequested?.Invoke(_ad.Value, _abilityId);
            else Selected?.Invoke(_command, _abilityId);
        }

        private void Next()
        {
            if (!secondary.isActiveAndEnabled || !secondary.IsInteractable()) return;
            if (_command == CommandKind.Continue)
            {
                AdRequested?.Invoke(AdPlacement.Continue, null);
                return;
            }
            ++_selected;
            var attempt = _save.ActiveAttempt;
            DisplayAbility(attempt, _economy.RoundRules(attempt).Abilities, _save.Load(SaveKeys.Coins), _economy.CanSpend, true);
        }
    }
}
