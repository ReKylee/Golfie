using System;

namespace Golfie.Save
{
	public abstract class SaveKey<T> where T : notnull
	{
		private protected SaveKey(string name, T defaultValue)
		{
			if (string.IsNullOrWhiteSpace(name))
				throw new ArgumentException("A save key name is required.", nameof(name));

			Name = name;
			DefaultValue = defaultValue ?? throw new ArgumentNullException(nameof(defaultValue));
		}

		public string Name { get; }
		public T DefaultValue { get; }
	}

	public sealed class ProgressKey<T> : SaveKey<T>, IEquatable<ProgressKey<T>> where T : notnull
	{
		internal ProgressKey(string name, T defaultValue) : base(name, defaultValue) { }

		public bool Equals(ProgressKey<T> other) => other != null && Name == other.Name;
		public override bool Equals(object obj) => obj is ProgressKey<T> other && Equals(other);
		public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Name);
	}

	public sealed class PreferenceKey<T> : SaveKey<T> where T : notnull
	{
		internal PreferenceKey(string name, T defaultValue) : base(name, defaultValue)
		{
			if (name.StartsWith("eco_", StringComparison.OrdinalIgnoreCase))
				throw new ArgumentException("Transaction keys cannot be written as preferences.", nameof(name));
		}
	}
}
