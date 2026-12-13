using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Golfie.Contracts
{
    public enum CommandKind
    {
        Begin = 0, Win = 1, Abandon = 2, UseAbility = 3,
        Continue = 4, Upgrade = 5, Buy = 6, OfflineWin = 7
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
        public string RulesVersion { get; set; }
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
        public string RulesVersion { get; set; }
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
        public string RulesVersion { get; set; }
        public Dictionary<string, long> Deadlines { get; set; }
        public string[] EligibleCourses { get; set; } = Array.Empty<string>();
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
        // Commands return a permit only when eligibility or consumption changed.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public OfflinePermit Offline { get; set; }
    }

    /// <summary>
    /// Reconnect submits one durable offline batch or checks the receipt of an uncertain online action.
    /// </summary>
    [Serializable]
    public sealed class SessionRequest
    {
        public string[] InstalledKeys { get; set; }
        public long KnownRevision { get; set; }
        public string ReceiptId { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<AdPlacement, string> AdTickets { get; set; }
        public ExecuteBatchRequest OfflineClaims { get; set; }
        public bool HasMorePending { get; set; }
        public string IntegrityToken { get; set; }
    }

    [Serializable]
    public sealed class SessionInfo
    {
        // Omitted when the device already has this exact revision.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<string, int> Progress { get; set; }
        public AttemptData Attempt { get; set; }
        public OfflinePermit Offline { get; set; }
        public ProcessedBatch ConfirmedBatch { get; set; }
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool ClaimRejected { get; set; }
        public CommandResult Gift { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<AdPlacement, AdReceipt> AdReceipts { get; set; }
        public string Selection { get; set; }
        public string[] RetainedSelections { get; set; } = Array.Empty<string>();
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<string, string> Resources { get; set; }
        // These are views of the installation. Account snapshots only persist the selected keys.
        [JsonIgnore] public EconomyDefinition Definition { get; set; }
        [JsonIgnore] public EconomyDefinition[] RetainedDefinitions { get; set; } = Array.Empty<EconomyDefinition>();
        public string ConfigAssignmentHash { get; set; }
        public string AssignmentId { get; set; }
        public long ServerUnixTime { get; set; }
        public Dictionary<string, long> Deadlines { get; set; }
        // The earliest active selection deadline. Zero means no scheduled change.
        public long AssignmentEndsAt { get; set; }
        // Zero is a real revision. A missing revision must fail session validation.
        public long RevisionAtOpen { get; set; } = -1;
        public string AccountId { get; set; }
        public string ProfileKey { get; set; }
        public bool RequiresIntegrity { get; set; } = true;
    }
}
