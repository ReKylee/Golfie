using System;
#if GOLFIE_CLOUD
using System.Text.Json.Serialization;
#else
using Newtonsoft.Json;
#endif

namespace Golfie.Economy
{
    public readonly struct AttemptState
    {
        public Guid Id { get; }
        public int CourseId { get; }
        public int RulesVersion { get; }
        public long StartedAt { get; }
        public int Continues { get; }
        public int Undos { get; }
        public bool MagnetActive { get; }
        public string EvidenceHash { get; }

        [JsonConstructor]
        public AttemptState(Guid id, int courseId, int rulesVersion,
            long startedAt, int continues = default, int undos = default,
            bool magnetActive = default, string evidenceHash = default)
        {
            Id = id;
            CourseId = courseId;
            RulesVersion = rulesVersion;
            StartedAt = startedAt;
            Continues = continues;
            Undos = undos;
            MagnetActive = magnetActive;
            EvidenceHash = evidenceHash;
        }

        internal AttemptState Continue(string evidence) =>
            new(Id, CourseId, RulesVersion, StartedAt, checked(Continues + 1), Undos, MagnetActive, evidence);

        internal AttemptState Undo(string evidence) =>
            new(Id, CourseId, RulesVersion, StartedAt, Continues, checked(Undos + 1), MagnetActive, evidence);

        internal AttemptState ActivateMagnet(string evidence) =>
            new(Id, CourseId, RulesVersion, StartedAt, Continues, Undos, true, evidence);
    }
}
