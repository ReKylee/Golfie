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
    /// Creates gameplay commands from confirmed progress and the player's assigned rules.
    /// </summary>
    public sealed class EconomyService : IEconomyService
    {
        private readonly ISaveService _save;
        private SessionInfo _session;
        public EconomyConfig Config { get; }
        public CourseCatalog Courses { get; }
        public bool CanSpend => _save.Session != null && _save.IsOnline && !_save.IsSyncing &&
            !_save.NeedsReview && _save.PendingCount == 0;

        public EconomyService(EconomyConfig config, CourseCatalog courses, ISaveService save)
        {
            if (!config) throw new ArgumentNullException(nameof(config));
            if (!courses) throw new ArgumentNullException(nameof(courses));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            Config = Object.Instantiate(config);
            Config.hideFlags = HideFlags.DontSave;
            Courses = Object.Instantiate(courses);
            Courses.hideFlags = HideFlags.DontSave;
            _save.SessionChanged += ApplySession;
            if (_save.Session == null) Courses.SetDefinition(Config.FindCourseCatalog(Courses.Id));
            else ApplySession();
        }

        private void ApplySession()
        {
            var session = _save.Session;
            if (ReferenceEquals(session, _session)) return;
            if (session != null) Config.SetDefinitions(session.Definition, session.RetainedDefinitions);
            Courses.SetDefinition(Config.FindCourseCatalog(Courses.Id));
            _session = session;
        }

        public bool IsCourseUnlocked(string courseId, int version = 0) =>
            IsCourseUnlocked(Config.FindCourse(courseId, version));

        private bool IsCourseUnlocked(CourseDefinition course) =>
            course != null && (_save.Load(SaveKeys.BestStars(course.Id)) > 0 ||
                string.IsNullOrEmpty(course.PreviousId) || _save.Load(SaveKeys.BestStars(course.PreviousId)) > 0);

        public OfferAvailability GetOfferAvailability(OfferDefinition offer)
        {
            var catalog = Config.CatalogFor(offer);
            if (catalog == null) return OfferAvailability.Closed;
            long now = _save.EstimatedServerUnixTime;
            if (!IsOpen(catalog.Window, now) || !IsOpen(offer.Window, now)) return OfferAvailability.Closed;
            if (!CanSpend || _save.ActiveAttempt != null) return OfferAvailability.BrowseOnly;
            if (offer.Kind == PurchaseKind.Wallet &&
                (_save.Load(SaveKeys.Coins) < offer.CoinsPrice ||
                 _save.Load(SaveKeys.Diamonds) < offer.DiamondsPrice)) return OfferAvailability.BrowseOnly;
            var item = Config.FindItemDefinition(offer.USku);
            if (item == null) return OfferAvailability.Closed;
            foreach (var grant in item.Grants)
                if (grant.Limit > 0 &&
                    (long)_save.Load(new SaveKey<int>(grant.Key)) + grant.Amount > grant.Limit)
                    return OfferAvailability.BrowseOnly;
            return OfferAvailability.Purchasable;
        }

        private bool IsOpen(SaleDefinition window, long now)
        {
            if (window == null) return true;
            int cleared = window.Kind == SaleKind.FirstWin ? _save.Load(SaveKeys.FirstWinTime(window.FirstWinCourseId)) : 0;
            long firstWin = cleared > 0 ? SaveKeys.FirstWinEpoch.ToUnixTimeSeconds() + cleared : 0;
            return window.ExpiresAt(now, firstWin) > now;
        }

        public Task<CommandResult> BeginAsync(string courseId)
        {
            if (_save.Session == null) return Rejected("Connect once before starting a rewarded round.");
            if (_save.ActiveAttempt != null) return Rejected("Finish or abandon the current round.");
            bool offline = !_save.IsOnline || _save.PendingCount > 0;
            var permit = offline ? _save.Load(SaveKeys.Offline) : null;
            if (offline && permit == null) return Rejected("Connect to prepare offline rounds.");
            int version = offline ? permit.RulesVersion : _save.Session.Definition.Version;
            var assigned = Config.FindCourse(courseId, version);
            if (assigned?.Approved != true) return Rejected("This course is unavailable for rewarded play.");
            if (!IsCourseUnlocked(assigned)) return Rejected("This course is locked.");
            if (offline) return _save.BeginOfflineAsync(courseId);
            var request = CurrentCommand(CommandKind.Begin);
            request.CourseId = courseId;
            return _save.SubmitAsync(request);
        }

        public Task<CommandResult> CompleteAsync(int remainingMoves, int coinPickups, int stickerBits)
        {
            var attempt = _save.ActiveAttempt;
            if (attempt == null) return Rejected("There is no active round.");
            var request = RoundCommand(CommandKind.Win, attempt);
            request.RemainingMoves = remainingMoves;
            request.CoinPickups = coinPickups;
            request.StickerBits = stickerBits;
            return _save.HasOfflineAttempt
                ? _save.CompleteOfflineAsync(request) : _save.SubmitAsync(request);
        }

        public Task<CommandResult> AbandonAsync()
        {
            if (_save.HasOfflineAttempt) return _save.AbandonOfflineAsync();
            var attempt = _save.ActiveAttempt;
            return attempt == null ? Rejected("There is no active round.") :
                _save.SubmitAsync(RoundCommand(CommandKind.Abandon, attempt));
        }

        public Task<CommandResult> ClaimDailyGiftAsync() => !CanSpend
            ? Rejected("Connect before claiming a daily gift.")
            : _save.SubmitAsync(CurrentCommand(CommandKind.DailyGift));

        public Task<CommandResult> BuyAsync(OfferDefinition offer)
        {
            if (GetOfferAvailability(offer) != OfferAvailability.Purchasable || offer.Kind != PurchaseKind.Wallet)
                return Rejected("Refresh the shop before purchasing.");
            var request = CurrentCommand(CommandKind.Buy);
            request.CatalogListingId = offer.CatalogListingId;
            request.USku = offer.USku;
            return _save.SubmitAsync(request);
        }

        public Task<CommandResult> UpgradeClubAsync(int tier)
        {
            if (!CanSpend) return Rejected("Connect before upgrading.");
            var request = CurrentCommand(CommandKind.Upgrade);
            request.Tier = tier;
            return _save.SubmitAsync(request);
        }

        public Task<CommandResult> UseAbilityAsync(string abilityId)
        {
            var attempt = _save.ActiveAttempt;
            if (!CanSpend || _save.HasOfflineAttempt || attempt == null)
                return Rejected("This action requires an online round.");
            if (Config.FindAbility(abilityId, attempt.RulesVersion) == null)
                return Rejected("This ability is unavailable for this round.");
            var request = RoundCommand(CommandKind.UseAbility, attempt);
            request.AbilityId = abilityId;
            return _save.SubmitAsync(request);
        }

        public Task<CommandResult> ContinueAsync()
        {
            var attempt = _save.ActiveAttempt;
            return !CanSpend || _save.HasOfflineAttempt || attempt == null
                ? Rejected("This action requires an online round.")
                : _save.SubmitAsync(RoundCommand(CommandKind.Continue, attempt));
        }

        public async Task PrepareOfflineAsync()
        {
            if (!CanSpend || _save.ActiveAttempt != null) return;
            var permit = _save.Load(SaveKeys.Offline);
            if (permit != null && permit.RulesVersion == _save.Session.Definition.Version &&
                permit.ExpiresAt > _save.EstimatedServerUnixTime && permit.NextSlot < permit.Capacity) return;
            await _save.SubmitAsync(CurrentCommand(CommandKind.PrepareOffline));
        }

        private GameCommand CurrentCommand(CommandKind kind) => new()
        {
            Id = Guid.NewGuid().ToString("N"), Kind = kind, RulesVersion = _save.Session.Definition.Version
        };

        private static GameCommand RoundCommand(CommandKind kind, AttemptData attempt) => new()
        {
            Id = Guid.NewGuid().ToString("N"), Kind = kind, RulesVersion = attempt.RulesVersion,
            CourseId = attempt.CourseId, AttemptId = attempt.Id
        };

        private static Task<CommandResult> Rejected(string reason) =>
            Task.FromResult(new CommandResult { Status = CommandStatus.Rejected, Reason = reason });

        public void Dispose()
        {
            _save.SessionChanged -= ApplySession;
            if (Application.isPlaying)
            {
                Object.Destroy(Courses);
                Object.Destroy(Config);
            }
            else
            {
                Object.DestroyImmediate(Courses);
                Object.DestroyImmediate(Config);
            }
        }
    }
}
