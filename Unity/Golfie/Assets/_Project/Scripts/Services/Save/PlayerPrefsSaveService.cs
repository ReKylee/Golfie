using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Economy;
using Newtonsoft.Json;
using UnityEngine;

namespace Golfie.Save
{
	// Unity main thread only. Offline progress never establishes online entitlements.
	public sealed class PlayerPrefsSaveService : ISaveService, ITransactionSaveService
	{
		private readonly Dictionary<string, object> _pending = new();
		private readonly string _prefix;
		private readonly string _receiptKey;
		private string _encoded;
		private EconomyReceipt _last;

		public PlayerPrefsSaveService(string prefix = "Golfie_Demo_")
		{
			_prefix = prefix;
			_receiptKey = prefix + SaveKeys.LastReceipt.Name;
		}

		public T Load<T>(SaveKey<T> key) where T : notnull
		{
			if (key == null)
				throw new ArgumentNullException(nameof(key));
			if (ReferenceEquals(key, SaveKeys.LastReceipt))
				return (T)(object)ReadReceipt();

			string name = _prefix + key.Name;
			return _pending.TryGetValue(name, out object value) ? (T)value : Read(name, key);
		}

		public void Save<T>(PreferenceKey<T> key, T value) where T : notnull
		{
			if (key == null)
				throw new ArgumentNullException(nameof(key));
			if (value is null)
				throw new ArgumentNullException(nameof(value));
			string name = _prefix + key.Name;
			if (EqualityComparer<T>.Default.Equals(Read(name, key), value))
				_pending.Remove(name);
			else
				_pending[name] = value;
		}

		public ValueTask FlushAsync(CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (_pending.Count != 0)
				Flush();
			return default;
		}

		public event Action ProgressChanged;

#if UNITY_EDITOR
		public void AddTenCoins()
		{
			if (!Application.isPlaying)
				return;

			_pending[_prefix + SaveKeys.Coins.Name] = checked(Load(SaveKeys.Coins) + 10);
			Flush();
			ProgressChanged?.Invoke();
		}
#endif

		string ITransactionSaveService.PlayerId => "local-demo";

		ValueTask<bool> ITransactionSaveService.TryCommitAsync(long expectedRevision,
															   EconomyReceipt receipt,
															   IReadOnlyDictionary<ProgressKey<int>, int> changes)
		{
			// No suspension between checking the revision and publishing this batch.
			if (ReadReceipt().Revision != expectedRevision)
				return new ValueTask<bool>(false);
			if (receipt.Status != EconomyStatus.Applied || receipt.RequestId == Guid.Empty ||
				string.IsNullOrEmpty(receipt.RequestHash) || receipt.Revision != checked(expectedRevision + 1))
				throw new ArgumentException("Invalid transaction receipt.", nameof(receipt));

			string encoded = JsonConvert.SerializeObject(receipt);
			foreach (KeyValuePair<ProgressKey<int>, int> change in changes)
			{
				string key = _prefix + change.Key.Name;
				if (PlayerPrefs.GetInt(key, change.Key.DefaultValue) != change.Value)
					PlayerPrefs.SetInt(key, change.Value);
			}

			PlayerPrefs.SetString(_receiptKey, encoded);
			Flush();
			_encoded = encoded;
			_last = receipt;
			ProgressChanged?.Invoke();
			return new ValueTask<bool>(true);
		}

		private static T Read<T>(string name, SaveKey<T> key) where T : notnull
		{
			object value = key switch
			{
				SaveKey<int> entry    => PlayerPrefs.GetInt(name, entry.DefaultValue),
				SaveKey<float> entry  => PlayerPrefs.GetFloat(name, entry.DefaultValue),
				SaveKey<string> entry => PlayerPrefs.GetString(name, entry.DefaultValue),
				SaveKey<bool> entry   => PlayerPrefs.GetInt(name, entry.DefaultValue ? 1 : 0) != 0,
				_                     => throw new NotSupportedException($"PlayerPrefs cannot store {typeof(T).Name}.")
			};
			return (T)value;
		}

		private void Flush()
		{
			foreach (KeyValuePair<string, object> entry in _pending)
				switch (entry.Value)
				{
					case int number:   PlayerPrefs.SetInt(entry.Key, number); break;
					case float number: PlayerPrefs.SetFloat(entry.Key, number); break;
					case string text:  PlayerPrefs.SetString(entry.Key, text); break;
					case bool flag:    PlayerPrefs.SetInt(entry.Key, flag ? 1 : 0); break;
				}

			PlayerPrefs.Save();
			_pending.Clear();
		}

		private EconomyReceipt ReadReceipt()
		{
			string encoded = PlayerPrefs.GetString(_receiptKey);
			if (encoded == _encoded)
				return _last;

			try
			{
				_last = string.IsNullOrEmpty(encoded)
							? default
							: JsonConvert.DeserializeObject<EconomyReceipt>(encoded);
			}
			catch (JsonException)
			{
				_last = default;
				Debug.LogWarning("Unreadable offline receipt. Resetting the attempt and revision. Saved progress is unchanged.");
			}

			_encoded = encoded;
			return _last;
		}
	}
}
