using System;
using System.Threading;
using System.Threading.Tasks;

namespace Golfie.Save
{
	public interface ISaveService : ISaveReader
	{
		event Action ProgressChanged;

		/// <summary>
		///     Stages a preference until the next flush. Progress keys are read-only.
		/// </summary>
		void Save<T>(PreferenceKey<T> key, T value) where T : notnull;

		/// <summary>
		///     Persists pending writes. Atomicity depends on the backend.
		/// </summary>
		ValueTask FlushAsync(CancellationToken cancellationToken = default);
	}
}