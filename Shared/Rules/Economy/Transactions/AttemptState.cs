using System;
#if GOLFIE_CLOUD
using System.Text.Json.Serialization;
#else
using Newtonsoft.Json;
#endif

namespace Golfie.Economy
{
    public readonly struct OfflineBatch
    {
        public const int Capacity = 6;
        public Guid Id { get; }
        public int RulesVersion { get; }
        public int Used { get; }

        [JsonConstructor]
        public OfflineBatch(Guid id, int rulesVersion, int used)
        {
            if (id == Guid.Empty ? rulesVersion != 0 || used != 0 : rulesVersion <= 0 || used < 0 || used > Capacity)
                throw new ArgumentException("Invalid offline attempt batch.");
            Id = id;
            RulesVersion = rulesVersion;
            Used = used;
        }

        // The protected receipt authorizes only the next slot. These IDs are not secrets.
        public Guid Ticket(int index)
        {
            if (Id == Guid.Empty || index < 0 || index >= Capacity)
                throw new ArgumentOutOfRangeException(nameof(index));
            byte[] bytes = Id.ToByteArray();
            bytes[15] ^= (byte)index;
            return new Guid(bytes);
        }
    }

    public readonly struct AttemptState
    {
        public Guid Id { get; }
        public int CourseId { get; }
        public int RulesVersion { get; }
        public long StartedAt { get; }
        public int Continues { get; }
        public int Undos { get; }
        public bool MagnetActive { get; }

        [JsonConstructor]
        public AttemptState(Guid id, int courseId, int rulesVersion,
            long startedAt, int continues = default, int undos = default,
            bool magnetActive = default)
        {
            Id = id;
            CourseId = courseId;
            RulesVersion = rulesVersion;
            StartedAt = startedAt;
            Continues = continues;
            Undos = undos;
            MagnetActive = magnetActive;
        }

        internal AttemptState Continue() =>
            new(Id, CourseId, RulesVersion, StartedAt, checked(Continues + 1), Undos, MagnetActive);

        internal AttemptState Undo() =>
            new(Id, CourseId, RulesVersion, StartedAt, Continues, checked(Undos + 1), MagnetActive);

        internal AttemptState ActivateMagnet() =>
            new(Id, CourseId, RulesVersion, StartedAt, Continues, Undos, true);
    }
}
