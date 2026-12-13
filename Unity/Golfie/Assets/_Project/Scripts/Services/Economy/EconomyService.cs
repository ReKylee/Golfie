using System;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Courses;
using Golfie.Save;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Golfie.Economy
{
    /// <summary>
    /// Binds a player's current assignment to the map and pins commands to their accepted rules.
    /// </summary>
    public sealed class EconomyService : IPlayerEconomy
    {
        private readonly EconomyDefinition _bundled;
        private readonly ISaveService _save;
        private readonly CourseCatalogDefinition _home;
        private TaskCompletionSource<bool> _practice;
        private readonly ShopSchedule _sales = new();
        private long _lastClock;

        public EconomyDefinition Definition { get; private set; }
        public CourseCatalog Courses { get; }
        public string BundledMapAddress => _home.MapPrefabAddress;
        public bool IsPractice => _save.Session == null;
        public bool CanSpend => !IsPractice && !PracticingRound && _save.IsOnline &&
            !_save.IsSyncing && !_save.NeedsReview && _save.PendingCount == 0;

        Task IPlayerEconomy.PracticeEnded => _practice?.Task ?? Task.CompletedTask;

        // A reconnect cannot promote an in-flight practice shot to a rewarded attempt.
        public bool PracticingRound
        {
            get => _practice != null;
            set
            {
                if (value)
                    _practice ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                else if (_practice != null)
                {
                    _practice.SetResult(true);
                    _practice = null;
                }
            }
        }

        public EconomyService(EconomyDefinition bundled, CourseCatalog courses, ISaveService save)
        {
            _bundled = bundled ?? throw new ArgumentNullException(nameof(bundled));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _home = bundled.Areas[courses.Id];
            Courses = Object.Instantiate(courses);
            Courses.hideFlags = HideFlags.DontSave;
            ApplyAssignment();
            _save.SessionChanged += ApplyAssignment;
            _save.ProgressChanged += _sales.ProgressChanged;
        }

        private void ApplyAssignment()
        {
            _sales.Reset();
            var previous = Definition;
            Definition = _save.Session?.Definition ?? _bundled;
            if (!ReferenceEquals(previous?.CourseCatalogs, Definition.CourseCatalogs) ||
                Courses.HasWindows || _save.Session?.Deadlines?.Count > 0)
                SelectArea(Courses.Id);
        }

        public void SwitchArea()
        {
            if (Courses.NextArea != null) SelectArea(Courses.NextArea.Id);
        }

        private void SelectArea(string id) => Courses.SelectArea(Definition, _home, id,
            _save.Session?.Deadlines, _save.EstimatedServerUnixTime);

        public EconomyDefinition RoundRules(AttemptData attempt)
        {
            if (attempt.RulesVersion == Definition.Version) return Definition;
            foreach (var accepted in _save.Session.RetainedDefinitions)
                if (accepted.Version == attempt.RulesVersion) return accepted;
            throw new InvalidOperationException("The active round's accepted rules are missing.");
        }

        public int? AbilityPrice(AbilityDefinition ability, int uses)
        {
            if (ability.MaxUsesPerAttempt > 0 && uses >= ability.MaxUsesPerAttempt) return null;
            var free = SaveKeys.FreeUses(ability.Id);
            return ability.FreeUsesAvailable(_save.Load(free.Remaining), _save.Load(free.Week),
                AbilityDefinition.WeekAt(_save.EstimatedServerUnixTime)) > 0 ? 0 : ability.CoinsPrice;
        }

        public (int BestStars, bool Unlocked) GetCourseProgress(CourseDefinition course,
            (string Id, int Stars) previous = default)
        {
            if (IsPractice || Courses.PracticeOnly) return (0, true);
            int stars = _save.Load(SaveKeys.BestStars(course.Id));
            return (stars, stars > 0 || string.IsNullOrEmpty(course.PreviousId) ||
                (previous.Id == course.PreviousId ? previous.Stars : _save.Load(SaveKeys.BestStars(course.PreviousId))) > 0);
        }

        private bool Offline => !_save.IsOnline || _save.PendingCount != 0;

        public bool ShouldPractice(CourseDefinition course)
        {
            if (IsPractice || Courses.PracticeOnly) return true;
            if (_save.ActiveAttempt is { } active) return active.CourseId != course.Id;
            if (!course.Approved || _save.NeedsReview) return true;
            if (Offline) return !_save.CanBeginOffline(course.Id);
            return RewardExpired(course.Id);
        }

        private bool RewardExpired(string courseId)
        {
            long deadline = EconomyResources.RewardDeadline(Definition, _save.Session.Deadlines, courseId);
            return deadline > 0 && deadline <= _save.EstimatedServerUnixTime;
        }

        public Task<CommandResult> BeginAsync(string courseId)
        {
            if (PracticingRound || IsPractice || Courses.PracticeOnly) return Rejected("Practice rounds have no rewards.");
            if (_save.ActiveAttempt != null) return Rejected("Finish or abandon the current round.");
            if (Offline) return _save.BeginOfflineAsync(courseId);
            if (!Definition.Courses.TryGetValue(courseId, out var course) || !course.Approved ||
                _save.NeedsReview || RewardExpired(courseId) || !GetCourseProgress(course).Unlocked)
                return Rejected("This course is unavailable for rewards.");
            var command = Command(CommandKind.Begin);
            command.CourseId = courseId;
            return _save.SubmitAsync(command);
        }

        public Task<CommandResult> CompleteAsync(int remainingMoves, int coinPickups, int stickerBits)
        {
            var attempt = _save.ActiveAttempt;
            if (attempt == null || PracticingRound) return Rejected("There is no rewarded round.");
            var win = Command(CommandKind.Win, attempt);
            win.RemainingMoves = remainingMoves;
            win.CoinPickups = coinPickups;
            win.StickerBits = stickerBits;
            return _save.HasOfflineAttempt ? _save.CompleteOfflineAsync(win) : _save.SubmitAsync(win);
        }

        public Task<CommandResult> AbandonAsync()
        {
            if (PracticingRound || _save.ActiveAttempt is not { } attempt)
                return Rejected("There is no rewarded round.");
            return _save.HasOfflineAttempt ? _save.AbandonOfflineAsync() :
                _save.SubmitAsync(Command(CommandKind.Abandon, attempt));
        }

        public Task<CommandResult> UseAbilityAsync(string abilityId) =>
            SpendInRoundAsync(CommandKind.UseAbility, abilityId);

        public Task<CommandResult> ContinueAsync() => SpendInRoundAsync(CommandKind.Continue);

        private Task<CommandResult> SpendInRoundAsync(CommandKind kind, string abilityId = null)
        {
            if (!CanSpend || _save.HasOfflineAttempt || _save.ActiveAttempt is not { } attempt)
                return Rejected("This action requires an online round.");
            var command = Command(kind, attempt);
            command.AbilityId = abilityId;
            return _save.SubmitAsync(command);
        }

        public event Action SaleWindowChanged;
        public ShopEligibility Shop => _sales.Evaluate(Definition, _save, CanSpend && _save.ActiveAttempt == null);

        void IPlayerEconomy.NotifyWindowChanged()
        {
            if (Courses.NextDeadline <= _save.EstimatedServerUnixTime) SelectArea(Courses.Id);
            SaleWindowChanged?.Invoke();
        }

        long IPlayerEconomy.NextContentBoundary(long now)
        {
            // The first trusted clock sample can move an offline estimate backwards.
            if (now < _lastClock)
            {
                _sales.Reset();
                if (Courses.HasWindows) SelectArea(Courses.Id);
            }
            _lastClock = now;
            return Math.Min(Courses.NextDeadline, _sales.NextBoundary(Definition, _save, now));
        }

        public Task<CommandResult> BuyAsync(OfferDefinition offer)
        {
            if (offer.Kind != PurchaseKind.Wallet || Shop.Availability(offer) != OfferAvailability.Purchasable)
                return Rejected("Refresh the shop before purchasing.");
            var command = Command(CommandKind.Buy);
            command.CatalogListingId = offer.CatalogListingId;
            command.USku = offer.USku;
            return _save.SubmitAsync(command);
        }

        public Task<CommandResult> UpgradeClubAsync(int tier)
        {
            if (!CanSpend) return Rejected("Connect before upgrading.");
            var command = Command(CommandKind.Upgrade);
            command.Tier = tier;
            return _save.SubmitAsync(command);
        }

        private GameCommand Command(CommandKind kind, AttemptData attempt = null) => new()
        {
            Id = Guid.NewGuid().ToString("N"),
            Kind = kind,
            RulesVersion = attempt?.RulesVersion ?? Definition.Version,
            CourseId = attempt?.CourseId,
            AttemptId = attempt?.Id
        };

        private static Task<CommandResult> Rejected(string reason) =>
            Task.FromResult(new CommandResult { Status = CommandStatus.Rejected, Reason = reason });

        public void Dispose()
        {
            _save.SessionChanged -= ApplyAssignment;
            _save.ProgressChanged -= _sales.ProgressChanged;
            PracticingRound = false;
            if (Application.isPlaying) Object.Destroy(Courses);
            else Object.DestroyImmediate(Courses);
        }
    }
}
