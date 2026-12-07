using System;
using System.Collections.Generic;

namespace Golfie.Contracts
{
    public enum CommandKind
    {
        Begin = 0, Win = 1, Abandon = 2, UseAbility = 3,
        Continue = 5, Upgrade = 6, Buy = 7, DailyGift = 8, PrepareOffline = 9, OfflineWin = 10
    }

    public enum CommandStatus
    {
        Applied = 0, Rejected = 1, Conflict = 2, RulesChanged = 3, Pending = 4
    }

    [Serializable]
    public sealed class GameCommand
    {
        public string Id { get; set; }
        public CommandKind Kind { get; set; }
        public int RulesVersion { get; set; }
        public string AttemptId { get; set; }
        public string CourseId { get; set; }
        public int RemainingMoves { get; set; }
        public int CoinPickups { get; set; }
        public int StickerBits { get; set; }
        public int Tier { get; set; }
        public string AbilityId { get; set; }
        public string CatalogListingId { get; set; }
        public string USku { get; set; }
        public int OfflineSlot { get; set; }
    }

    [Serializable]
    public sealed class ExecuteBatchRequest
    {
        public string BatchId { get; set; }
        public long ExpectedRevision { get; set; }
        public GameCommand[] Commands { get; set; } = Array.Empty<GameCommand>();
        public string IntegrityToken { get; set; }
    }

    [Serializable]
    public sealed class AttemptData
    {
        public string Id { get; set; }
        public string CourseId { get; set; }
        public int RulesVersion { get; set; }
        public long StartedAt { get; set; }
        public string AssignmentId { get; set; }
        public string ConfigAssignmentHash { get; set; }
        public int Continues { get; set; }
        public Dictionary<string, int> AbilityUses { get; set; } = new Dictionary<string, int>();
    }

    [Serializable]
    public sealed class OfflinePermit
    {
        public string Id { get; set; }
        public int RulesVersion { get; set; }
        public int NextSlot { get; set; }
        public int Capacity { get; set; }
        public long ExpiresAt { get; set; }
        public string AssignmentId { get; set; }
        public string ConfigAssignmentHash { get; set; }
    }

    [Serializable]
    public sealed class CommandResult
    {
        public string Id { get; set; }
        public CommandStatus Status { get; set; }
        public string Reason { get; set; }
        public int CoinsDelta { get; set; }
        public int DiamondsDelta { get; set; }
        public int Xp { get; set; }
        public int Stars { get; set; }
        public bool FirstClear { get; set; }
        public int NewStickers { get; set; }
        public int ExtraMoves { get; set; }
    }

    [Serializable]
    public sealed class BatchResult
    {
        public string AssignmentId { get; set; }
        public string ConfigAssignmentHash { get; set; }
        public string BatchId { get; set; }
        public CommandStatus Status { get; set; }
        public string Reason { get; set; }
        public long Revision { get; set; }
        public CommandResult[] Results { get; set; } = Array.Empty<CommandResult>();
        public Dictionary<string, int> Changes { get; set; } = new Dictionary<string, int>();
        public AttemptData Attempt { get; set; }
        public OfflinePermit Offline { get; set; }
    }

    [Serializable]
    public sealed class SessionInfo
    {
        public EconomyDefinition Definition { get; set; }
        public EconomyDefinition[] RetainedDefinitions { get; set; } = Array.Empty<EconomyDefinition>();
        public string ConfigAssignmentHash { get; set; }
        public string AssignmentId { get; set; }
        public long Revision { get; set; }
        public long ServerUnixTime { get; set; }
        public string AccountId { get; set; }
        public string ProfileKey { get; set; }
        public bool RequiresIntegrity { get; set; } = true;
    }
}