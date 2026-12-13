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
    public sealed class EconomyService : IEconomyService
    {
        private readonly EconomyDefinition _bundled;
        private readonly ISaveService _save;
        private TaskCompletionSource<bool> _practice;

        public EconomyDefinition Definition { get; private set; }
        public CourseCatalog Courses { get; }
        public string BundledMapAddress => _bundled.Areas[Courses.Id].MapPrefabAddress;
        public bool IsPractice => _save.Session == null;
        public bool CanSpend => !IsPractice && !PracticingRound && _save.IsOnline &&
            !_save.IsSyncing && !_save.NeedsReview && _save.PendingCount == 0;

        internal Task PracticeEnded => _practice?.Task ?? Task.CompletedTask;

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
            Courses = Object.Instantiate(courses);
            Courses.hideFlags = HideFlags.DontSave;
            ApplyAssignment();
            _save.SessionChanged += ApplyAssignment;
        }

        private void ApplyAssignment()
        {
            var next = _save.Session?.Definition ?? _bundled;
            if (ReferenceEquals(Definition, next)) return;
            if (!ReferenceEquals(Definition?.CourseCatalogs, next.CourseCatalogs))
            {
                next.Areas.TryGetValue(Courses.Id, out var area);
                Courses.SetDefinition(area);
            }
            Definition = next;
        }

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
            if (IsPractice) return (0, true);
            int stars = _save.Load(SaveKeys.BestStars(course.Id));
            return (stars, stars > 0 || string.IsNullOrEmpty(course.PreviousId) ||
                (previous.Id == course.PreviousId ? previous.Stars : _save.Load(SaveKeys.BestStars(course.PreviousId))) > 0);
        }

        private bool Offline => !_save.IsOnline || _save.PendingCount != 0;

        public bool ShouldPractice(CourseDefinition course)
        {
            if (IsPractice) return true;
            if (_save.ActiveAttempt is { } active) return active.CourseId != course.Id;
            if (!course.Approved || _save.NeedsReview) return true;
            if (Offline) return !_save.CanBeginOffline(course.Id);
            long deadline = EconomyResources.RewardDeadline(Definition, _save.Session.Deadlines, course.Id);
            return deadline > 0 && deadline <= _save.EstimatedServerUnixTime;
        }

        public Task<CommandResult> BeginAsync(string courseId)
        {
            if (PracticingRound || IsPractice) return Rejected("Practice rounds have no rewards.");
            if (_save.ActiveAttempt != null) return Rejected("Finish or abandon the current round.");
            if (Offline) return _save.BeginOfflineAsync(courseId);
            if (!Definition.Courses.TryGetValue(courseId, out var course) || !course.Approved ||
                !GetCourseProgress(course).Unlocked) return Rejected("This course is unavailable for rewards.");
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
        public ShopEligibility Shop => new(Definition, _save, CanSpend && _save.ActiveAttempt == null, _save.EstimatedServerUnixTime);

        internal void NotifySaleWindowChanged() => SaleWindowChanged?.Invoke();
        internal long NextSaleBoundary(long now) => new ShopEligibility(Definition, _save, false, now).NextBoundary();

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
            PracticingRound = false;
            if (Application.isPlaying) Object.Destroy(Courses);
            else Object.DestroyImmediate(Courses);
        }
    }
}
