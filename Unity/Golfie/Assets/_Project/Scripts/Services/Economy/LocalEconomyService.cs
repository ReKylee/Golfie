#if UNITY_EDITOR || GOLFIE_DEMO
using Golfie.Save;
using Golfie.Courses;
using System.Threading.Tasks;

namespace Golfie.Economy
{
    internal sealed class LocalEconomyService : IEconomyService
    {
        private readonly EconomyAuthority _authority;

        public LocalEconomyService(Economy economy, CourseCatalog courses, ITransactionSaveService store)
        {
            _authority = new EconomyAuthority(economy, courses, store, new DemoVerifier());
        }

        public ValueTask<EconomyReceipt> ExecuteAsync(EconomyRequest request) =>
            _authority.ExecuteAsync(request, null);

        // The local demo has no independent evidence of a win or app integrity.
        private sealed class DemoVerifier : IEconomyVerifier
        {
            public ValueTask<bool> VerifyAsync(string playerId, EconomyRequest request, string requestHash,
                AttemptState attempt, string proof) => new(true);
        }
    }
}
#endif
