using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Economy;
using Golfie.Courses;

#if !GOLFIE_CLOUD
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Services")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Golfie.EditMode.Tests")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Golfie.PlayMode.Tests")]
#endif

namespace Golfie.Save
{
#if GOLFIE_CLOUD
    public
#else
    internal
#endif
    interface ITransactionSaveService : ISaveReader
    {
        string PlayerId { get; }

        /// <summary>
        /// Fetch the receipt and the keys needed by the request. A null request refreshes
        /// only the receipt after a conflict. Local keys are already available.
        /// </summary>
        ValueTask PrepareAsync(EconomyRequest? request, Golfie.Economy.Economy rules, CourseCatalog courses) => default;

        /// <summary>
        /// Apply changed progress and its receipt only if the revision still matches.
        /// Online commits must be atomic. Offline persistence is best effort.
        /// </summary>
        ValueTask<bool> TryCommitAsync(long expectedRevision, EconomyReceipt receipt,
            IReadOnlyDictionary<ProgressKey<int>, int> changes);
    }
}
