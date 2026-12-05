using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Economy;
using Newtonsoft.Json;
using UnityEngine;

namespace Golfie.Save
{
	// One writer on Unity's main thread. The cache is never a source of online grants.
	public sealed class ProfileSaveService : ISaveService
#if UNITY_EDITOR || GOLFIE_DEMO
		, ITransactionStore
#endif
	{
		private const string SettingsPrefix = "Golfie_";
		private readonly Dictionary<string, object> _preferences = new();
		private readonly string _path;
		private readonly string _account;
		private string _encoded;
		private Profile _profile;

		private sealed class Profile
		{
			[JsonRequired] public string Account;
			[JsonRequired] public EconomyReceipt Confirmed;
			[JsonRequired] public Dictionary<string, int> Values;
			[JsonRequired] public EconomyRequest[] Pending;
			[JsonRequired] public AttemptState OfflineAttempt;
			[JsonRequired] public Guid OfflineTicket;
		}

		public string PlayerId { get; }
		public bool IsDemo { get; }
		public EconomyReceipt Confirmed => _profile.Confirmed;
		public IReadOnlyList<EconomyRequest> Pending => _profile.Pending;
		public AttemptState OfflineAttempt => _profile.OfflineAttempt;
		public Guid OfflineTicket => _profile.OfflineTicket;
		public event Action ProgressChanged;

		public ProfileSaveService(string directory, string playerId, bool demo = false)
		{
			if (string.IsNullOrWhiteSpace(playerId))
				throw new ArgumentException("A scoped player ID is required.", nameof(playerId));
			PlayerId = playerId;
			IsDemo = demo;
			_account = (demo ? "demo:" : "account:") + playerId;
			_path = Path.Combine(directory, ProofHash.Fingerprint(_account) + ".json");
			Directory.CreateDirectory(directory);
			_profile = new Profile { Account = _account, Values = new(), Pending = Array.Empty<EconomyRequest>() };
			if (File.Exists(_path)) Restore(File.ReadAllText(_path));
		}

		private void Restore(string encoded)
		{
			var profile = WalletJson.Parse(encoded).ToObject<Profile>(WalletJson.Serializer);
			if (profile?.Account != _account || (profile.OfflineAttempt.Id == Guid.Empty) != (profile.OfflineTicket == Guid.Empty))
				throw new InvalidDataException("Invalid saved account or offline attempt.");
			_profile = profile;
			_encoded = encoded;
		}

		public T Load<T>(SaveKey<T> key) where T : notnull
		{
			if (key == null) throw new ArgumentNullException(nameof(key));
			if (ReferenceEquals(key, SaveKeys.LastReceipt)) return (T)(object)VisibleReceipt();
			if (key is ProgressKey<int>)
				return _profile.Values.TryGetValue(key.Name, out int amount) ? (T)(object)amount : key.DefaultValue;
			if (key is not PreferenceKey<T> setting)
				throw new NotSupportedException($"Unknown progress key {key.Name}.");
			string name = SettingsPrefix + setting.Name;
			return _preferences.TryGetValue(name, out object value) ? (T)value : Read(name, setting);
		}

		private EconomyReceipt VisibleReceipt()
		{
			var last = Confirmed;
			if (OfflineAttempt.Id == Guid.Empty &&
				(Pending.Count == 0 || Pending[0].Action != EconomyAction.Win || Pending[0].AttemptId != last.Attempt.Id))
				return last;

			// Project the active attempt for gameplay. Only confirmed values are spendable.
			return new EconomyReceipt(last.Status, last.RequestId, last.Revision, last.RequestHash,
				last.Action, last.RulesVersion, OfflineAttempt, last.CoinsDelta, last.DiamondsDelta,
				last.CatalogListingId, last.USku, last.Win, last.ExtraMoves, last.Offline, last.LastWinHash);
		}

		internal void Store(EconomyReceipt confirmed, IReadOnlyDictionary<string, int> values,
			IReadOnlyList<EconomyRequest> pending, AttemptState offlineAttempt, Guid offlineTicket = default)
		{
			if (IsDemo || confirmed.Revision < Confirmed.Revision ||
				(offlineAttempt.Id == Guid.Empty) != (offlineTicket == Guid.Empty))
				throw new InvalidOperationException("Invalid profile update.");
			var next = new Profile
			{
				Account = _account, Confirmed = confirmed, Pending = pending.ToArray(),
				Values = values == null ? _profile.Values : new Dictionary<string, int>(values),
				OfflineAttempt = offlineAttempt, OfflineTicket = offlineTicket
			};
			if (!Write(next))
				throw new IOException("Another writer updated this profile. Refresh before retrying.");
		}

#if UNITY_EDITOR || GOLFIE_DEMO
		ValueTask<bool> ITransactionStore.TryCommitAsync(long expectedRevision, EconomyReceipt receipt,
			IReadOnlyDictionary<ProgressKey<int>, int> changes)
		{
			if (!IsDemo) throw new InvalidOperationException("Only the server can grant online progress.");
			if (Confirmed.Revision != expectedRevision) return new ValueTask<bool>(false);
			if (receipt.Status != EconomyStatus.Applied || receipt.RequestId == Guid.Empty ||
				string.IsNullOrEmpty(receipt.RequestHash) || receipt.Revision != checked(expectedRevision + 1))
				throw new ArgumentException("Invalid transaction receipt.", nameof(receipt));

			var values = new Dictionary<string, int>(_profile.Values);
			foreach (var change in changes) values[change.Key.Name] = change.Value;
			return new ValueTask<bool>(Write(new Profile
			{
				Account = _account, Confirmed = receipt, Values = values, Pending = Array.Empty<EconomyRequest>()
			}));
		}
#endif

		private bool Write(Profile next)
		{
			using var text = new StringWriter();
			WalletJson.Serializer.Serialize(text, next);
			string encoded = text.ToString();
			if (encoded == _encoded) return true;
			string current = File.Exists(_path) ? File.ReadAllText(_path) : null;
			if (current != _encoded)
			{
				if (current == null) throw new IOException("The profile disappeared during play.");
				Restore(current);
				ProgressChanged?.Invoke();
				return false;
			}

			// A crash before replacement leaves the last complete snapshot and queue together.
			string staging = _path + ".tmp";
			using (var file = File.Create(staging))
			{
				byte[] bytes = Encoding.UTF8.GetBytes(encoded);
				file.Write(bytes, 0, bytes.Length);
				file.Flush(true);
			}
			if (_encoded == null) File.Move(staging, _path);
			else File.Replace(staging, _path, null);

			_encoded = encoded;
			_profile = next;
			ProgressChanged?.Invoke();
			return true;
		}

		public void Save<T>(PreferenceKey<T> key, T value) where T : notnull
		{
			if (key == null)
				throw new ArgumentNullException(nameof(key));
			if (value is null)
				throw new ArgumentNullException(nameof(value));
			string name = SettingsPrefix + key.Name;
			if (EqualityComparer<T>.Default.Equals(Read(name, key), value))
				_preferences.Remove(name);
			else
				_preferences[name] = value;
		}

		public ValueTask FlushAsync(CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (_preferences.Count != 0)
				Flush();
			return default;
		}

		private static T Read<T>(string name, PreferenceKey<T> key) where T : notnull
		{
			object value = key switch
			{
				PreferenceKey<int> entry    => PlayerPrefs.GetInt(name, entry.DefaultValue),
				PreferenceKey<float> entry  => PlayerPrefs.GetFloat(name, entry.DefaultValue),
				PreferenceKey<string> entry => PlayerPrefs.GetString(name, entry.DefaultValue),
				PreferenceKey<bool> entry   => PlayerPrefs.GetInt(name, entry.DefaultValue ? 1 : 0) != 0,
				_                     => throw new NotSupportedException($"PlayerPrefs cannot store {typeof(T).Name}.")
			};
			return (T)value;
		}

		private void Flush()
		{
			foreach (KeyValuePair<string, object> entry in _preferences)
				switch (entry.Value)
				{
					case int number:   PlayerPrefs.SetInt(entry.Key, number); break;
					case float number: PlayerPrefs.SetFloat(entry.Key, number); break;
					case string text:  PlayerPrefs.SetString(entry.Key, text); break;
					case bool flag:    PlayerPrefs.SetInt(entry.Key, flag ? 1 : 0); break;
				}

			PlayerPrefs.Save();
			_preferences.Clear();
		}
	}
}
