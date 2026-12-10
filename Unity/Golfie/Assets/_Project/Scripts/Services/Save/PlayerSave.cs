using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Golfie.Contracts;

namespace Golfie.Save
{
    /// <summary>
    /// Durable confirmed state and unconfirmed commands. Mutate a candidate, write it, then publish it.
    /// </summary>
    [Serializable]
    internal sealed partial class PlayerSave
    {
        public string PlayerId { get; set; }
        public string Environment { get; set; }
        public SessionInfo Session { get; set; }
        public long Revision { get; set; }
        public Dictionary<string, int> Values { get; set; } = new();
        public AttemptData Attempt { get; set; }
        public OfflinePermit Offline { get; set; }
        public AttemptData LocalAttempt { get; set; }
        // The round keeps its original permit and reserved slot if a refreshed server permit changes.
        public string LocalPermitId { get; set; }
        public int LocalSlot { get; set; }
        public List<GameCommand> Pending { get; set; } = new();
        public ExecuteBatchRequest InFlight { get; set; }
        public string Conflict { get; set; }

        internal PlayerSave Clone() =>
            Clone(new Dictionary<string, int>(Values, StringComparer.Ordinal), Copy(Attempt), Copy(Offline));

        // A refresh transfers its detached server snapshot; local and uncertain work still need their own copies.
        internal PlayerSave Clone(Dictionary<string, int> values, AttemptData attempt, OfflinePermit offline) => new()
        {
            PlayerId = PlayerId, Environment = Environment,
            // Canonical definitions are immutable by ownership. Expose Copy(Session), never this reference.
            Session = Session, Revision = Revision,
            Values = values ?? throw new ArgumentNullException(nameof(values)),
            Attempt = attempt, Offline = offline, LocalAttempt = Copy(LocalAttempt),
            LocalPermitId = LocalPermitId, LocalSlot = LocalSlot,
            Pending = Pending.Select(Copy).ToList(), InFlight = Copy(InFlight), Conflict = Conflict
        };

        internal bool PrepareBatch()
        {
            if (InFlight != null) return false;
            if (Pending.Count == 0) throw new InvalidOperationException("A batch requires pending commands.");
            // A retained online round and an offline permit can use different rules versions.
            var first = Pending[0];
            int count = 1;
            if (first.Kind == CommandKind.OfflineWin)
                while (count < Pending.Count && count < EconomyLimits.BatchCommands &&
                    Pending[count].Kind == CommandKind.OfflineWin &&
                    Pending[count].AttemptId == first.AttemptId &&
                    Pending[count].RulesVersion == first.RulesVersion) count++;
            var commands = new GameCommand[count];
            for (int i = 0; i < count; i++) commands[i] = Copy(Pending[i]);
            InFlight = new ExecuteBatchRequest
            {
                BatchId = Guid.NewGuid().ToString("N"), ExpectedRevision = Revision, Commands = commands
            };
            return true;
        }

        internal void Validate()
        {
            if (string.IsNullOrWhiteSpace(PlayerId) || string.IsNullOrWhiteSpace(Environment) ||
                Values == null || Pending == null || Revision < 0 || Pending.Count > 32 ||
                Values.Keys.Any(string.IsNullOrEmpty))
                throw new InvalidDataException("The local save has invalid state.");
            if (Session == null && (Pending.Count > 0 || Attempt != null || Offline != null || LocalAttempt != null))
                throw new InvalidDataException("Player progress requires its cached session.");
            if (Session != null)
            {
                if (Session.Definition == null || Session.Definition.Version < 1 ||
                    Session.RetainedDefinitions == null || Session.RetainedDefinitions.Any(value => value == null || value.Version < 1) ||
                    string.IsNullOrEmpty(Session.ProfileKey) || !Session.ProfileKey.EndsWith("/" + PlayerId, StringComparison.Ordinal) ||
                    Session.AccountId != RequestFingerprint.AccountId(Session.ProfileKey))
                    throw new InvalidDataException("The cached session has invalid identity or rules.");
            }
            ValidateAttempt(Attempt);
            ValidateAttempt(LocalAttempt);
            if (LocalAttempt == null ? LocalPermitId != null || LocalSlot != 0 :
                !ValidId(LocalPermitId) || LocalSlot < 0 || LocalSlot >= EconomyLimits.OfflineClaims)
                throw new InvalidDataException("The offline round has invalid permit terms.");
            if (Offline != null && (!ValidId(Offline.Id) || Offline.RulesVersion < 1 ||
                Offline.Capacity < 1 || Offline.Capacity > EconomyLimits.OfflineClaims ||
                Offline.NextSlot < 0 || Offline.NextSlot > Offline.Capacity))
                throw new InvalidDataException("The cached offline permit is invalid.");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var command in Pending)
            {
                if (command == null || !ValidId(command.Id) || command.RulesVersion < 1 ||
                    !Enum.IsDefined(typeof(CommandKind), command.Kind) || !ids.Add(command.Id))
                    throw new InvalidDataException("The pending command queue is invalid.");
                if (command.Kind is CommandKind.Win or CommandKind.OfflineWin && !ValidId(command.AttemptId))
                    throw new InvalidDataException("A pending result has no valid attempt.");
            }
            if (InFlight != null)
            {
                if (Session == null || !ValidId(InFlight.BatchId) || InFlight.ExpectedRevision < 0 ||
                    InFlight.ExpectedRevision > Revision || !string.IsNullOrEmpty(InFlight.IntegrityToken))
                    throw new InvalidDataException("The saved batch has invalid identity or revision.");
                RequirePrefix(InFlight);
            }
        }

        internal void Acknowledge(ExecuteBatchRequest request, BatchResult response)
        {
            RequirePrefix(request);
            if (response == null || response.BatchId != request.BatchId || response.Status != CommandStatus.Applied ||
                response.Results == null || response.Results.Length != request.Commands.Length || response.Changes == null ||
                request.ExpectedRevision == long.MaxValue || response.Revision != request.ExpectedRevision + 1)
                throw new InvalidDataException("The batch did not confirm the saved request.");
            for (int i = 0; i < request.Commands.Length; i++)
                if (response.Results[i]?.Status != CommandStatus.Applied || response.Results[i].Id != request.Commands[i].Id)
                    throw new InvalidDataException("Cloud Code did not confirm every saved command.");
            if (response.Revision > Revision && response.Revision != Revision + 1)
                throw new InvalidDataException("Refresh before applying a later revision.");

            if (response.Revision > Revision)
            {
                foreach (var pair in response.Changes) Values[pair.Key] = pair.Value;
                Revision = response.Revision;
                Attempt = Copy(response.Attempt);
                Offline = Copy(response.Offline);
            }
            Pending.RemoveRange(0, request.Commands.Length);
            InFlight = null;
            Conflict = null;
        }

        internal void RemoveAcknowledged(ExecuteBatchRequest request)
        {
            RequirePrefix(request);
            Pending.RemoveRange(0, request.Commands.Length);
        }

        internal bool CanRebaseResults(ExecuteBatchRequest request)
        {
            RequirePrefix(request);
            foreach (var command in request.Commands)
            {
                if (command.Kind == CommandKind.Win)
                {
                    if (Attempt?.Id != command.AttemptId || Attempt.RulesVersion != command.RulesVersion) return false;
                }
                else if (command.Kind == CommandKind.OfflineWin)
                {
                    if (Offline?.Id != command.AttemptId || Offline.RulesVersion != command.RulesVersion ||
                        command.OfflineSlot < Offline.NextSlot || command.OfflineSlot >= Offline.Capacity) return false;
                }
                else return false;
            }
            return true;
        }

        private void RequirePrefix(ExecuteBatchRequest request)
        {
            if (InFlight?.Commands == null || request?.Commands == null || request.Commands.Length < 1 ||
                request.Commands.Length > EconomyLimits.BatchCommands || Pending.Count < request.Commands.Length)
                throw new InvalidDataException("The saved command queue is incomplete.");
            if (InFlight.BatchId != request.BatchId || InFlight.ExpectedRevision != request.ExpectedRevision ||
                InFlight.Commands.Length != request.Commands.Length)
                throw new InvalidDataException("Another batch is awaiting confirmation.");
            for (int i = 0; i < request.Commands.Length; i++)
            {
                if (!SameCommand(Pending[i], request.Commands[i]))
                    throw new InvalidDataException("The saved batch does not match the pending command queue.");
                if (!SameCommand(InFlight.Commands[i], request.Commands[i]))
                    throw new InvalidDataException("Another batch is awaiting confirmation.");
            }
        }

        private static bool SameCommand(GameCommand left, GameCommand right) => left != null && right != null &&
            left.Id == right.Id && left.Kind == right.Kind && left.RulesVersion == right.RulesVersion &&
            left.AttemptId == right.AttemptId && left.CourseId == right.CourseId &&
            left.RemainingMoves == right.RemainingMoves && left.CoinPickups == right.CoinPickups &&
            left.StickerBits == right.StickerBits && left.Tier == right.Tier && left.AbilityId == right.AbilityId &&
            left.CatalogListingId == right.CatalogListingId && left.USku == right.USku && left.OfflineSlot == right.OfflineSlot;

        private static bool ValidId(string value) => Guid.TryParseExact(value, "N", out _);

        private static void ValidateAttempt(AttemptData value)
        {
            if (value != null && (!ValidId(value.Id) || value.RulesVersion < 1 || !EconomyIndex.ValidId(value.CourseId) ||
                value.AbilityUses == null || value.AbilityUses.Any(pair => string.IsNullOrEmpty(pair.Key) || pair.Value < 0)))
                throw new InvalidDataException("The cached attempt is invalid.");
        }

        internal void RetainLocalDefinitions(SessionInfo incoming)
        {
            if (incoming?.Definition == null || incoming.RetainedDefinitions == null)
                throw new InvalidDataException("The refreshed session has incomplete rules.");
            ValidateDefinition(incoming.Definition);
            var retained = new List<EconomyDefinition>();
            var included = new HashSet<int> { incoming.Definition.Version };
            foreach (var definition in incoming.RetainedDefinitions)
            {
                ValidateDefinition(definition);
                if (included.Add(definition.Version)) retained.Add(definition);
            }

            if (Session != null)
            {
                var needed = new HashSet<int>();
                if (LocalAttempt != null) needed.Add(LocalAttempt.RulesVersion);
                // InFlight is an exact prefix of Pending, so its uncertain claims are covered here.
                foreach (var command in Pending)
                    if (command.Kind is CommandKind.Win or CommandKind.OfflineWin) needed.Add(command.RulesVersion);
                Keep(Session.Definition);
                foreach (var definition in Session.RetainedDefinitions) Keep(definition);

                void Keep(EconomyDefinition definition)
                {
                    // These canonical definitions were validated when first adopted or read from disk.
                    if (needed.Contains(definition.Version) && included.Add(definition.Version)) retained.Add(definition);
                }
            }
            incoming.RetainedDefinitions = retained.ToArray();
        }

        // Run at cache read and session adoption, never for each balance or queue write.
        internal static void ValidateDefinitions(SessionInfo session)
        {
            if (session == null) return;
            if (session.RetainedDefinitions == null)
                throw new InvalidDataException("The cached retained definitions are incomplete.");
            try
            {
                ValidateDefinition(session.Definition);
                _ = new EconomyIndex(session.Definition);
                foreach (var definition in session.RetainedDefinitions)
                {
                    ValidateDefinition(definition);
                    _ = new EconomyIndex(definition);
                }
            }
            catch (ArgumentException error)
            {
                throw new InvalidDataException("The saved economy definition is invalid.", error);
            }
        }

        private static void ValidateDefinition(EconomyDefinition value)
        {
            if (value == null || value.CourseCatalogs == null ||
                value.CourseCatalogs.Any(catalog => catalog?.Courses == null || catalog.Courses.Any(course => course == null)) ||
                value.Wins?.CoinsByStars == null || value.DailyGifts == null ||
                value.Abilities == null || value.Abilities.Any(ability => ability == null) || value.Continue?.DiamondPrices == null ||
                value.Progression?.Ranks == null || value.Club?.Tiers == null ||
                value.Catalogs == null || value.Catalogs.Any(catalog => catalog?.Window == null ||
                    catalog.Items == null || catalog.Items.Any(item => item?.Grants == null) ||
                    catalog.Offers == null || catalog.Offers.Any(offer => offer?.Window == null)))
                throw new InvalidDataException("The cached definition is incomplete.");
            if (value.Manifest is { } manifest && (manifest.Version != value.Version ||
                manifest.Abilities == null || manifest.CourseCatalogs == null || manifest.Catalogs == null))
                throw new InvalidDataException("The cached configuration manifest is incomplete.");
        }
    }
}
