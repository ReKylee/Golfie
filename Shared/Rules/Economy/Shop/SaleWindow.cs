using System;
using System.Globalization;
using System.Runtime.Serialization;
using Golfie.Save;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	public enum SaleStart { Always, Scheduled, FirstWin, Closed }

#if UNITY_EDITOR
	[AttributeUsage(AttributeTargets.Field)]
	public sealed class UtcScheduleAttribute : Attribute { }
#endif

	[Serializable, DataContract]
	public struct SaleWindow
	{
#pragma warning disable CS0649 // Both Unity and the server deserialize these fields.
		[DataMember(IsRequired = true), SerializeField, HideLabel]
		[ValidateInput(nameof(ValidStart), "Choose when this sale opens.")]
		[Tooltip("Always follows the parent window. Scheduled starts in UTC. First Win starts per player. Closed stops new sales.")]
		private SaleStart start;

#if UNITY_EDITOR
		[ShowIf(nameof(start), SaleStart.Scheduled), UtcSchedule]
#endif
		[SerializeField, ValidateInput(nameof(ValidDate), "Choose a UTC date or clear the schedule.")]
		[Tooltip("Pick the UTC release date and time. Without a date, this sale stays closed.")]
		private long startUtcTicks;

#if UNITY_EDITOR
		[ShowIf(nameof(start), SaleStart.FirstWin), LabelText("Course ID"), LabelWidth(65)]
#endif
		[DataMember(IsRequired = true), SerializeField, MinValue(0), ValidateInput(nameof(ValidCourse), "Enter a course ID above zero.")]
		[Tooltip("The player's first win on this course opens the sale. Replays do not extend it.")]
		private int courseId;

#if UNITY_EDITOR
		[ShowIf(nameof(Timed)), LabelText("Duration"), LabelWidth(65), Unit(Units.Hour, ForceDisplayUnit = true)]
#endif
		[DataMember(IsRequired = true), SerializeField, MinValue(0), ValidateInput(nameof(ValidDuration), "Enter at least one hour.")]
		[Tooltip("Whole hours the sale stays open. Purchases stop at the exact expiry time.")]
		private int hours;
#pragma warning restore CS0649

		public readonly SaleStart Start => start;
		public readonly DateTimeOffset? StartUtc => start == SaleStart.Scheduled && startUtcTicks > 0 && ValidDate
			? new DateTimeOffset(startUtcTicks, TimeSpan.Zero) : null;
		public readonly TimeSpan Duration => Timed ? TimeSpan.FromHours(hours) : TimeSpan.Zero;
		public readonly int FirstWinCourseId => start == SaleStart.FirstWin ? courseId : 0;
		private readonly bool Timed => start is SaleStart.Scheduled or SaleStart.FirstWin;
		private readonly bool ValidStart => Timed || start is SaleStart.Always or SaleStart.Closed;
		private readonly bool ValidDuration => !Timed || hours > 0;
		private readonly bool ValidCourse => start != SaleStart.FirstWin || courseId > 0;
		private readonly bool ValidDate => startUtcTicks >= 0 && startUtcTicks <= DateTime.MaxValue.Ticks &&
			startUtcTicks % TimeSpan.TicksPerMinute == 0;

		internal readonly bool Valid => ValidStart && ValidCourse && ValidDuration && ValidDate;

#if UNITY_EDITOR || GOLFIE_CLOUD
		// Remote Config uses UTC to the same minute precision as the date picker.
		private const string ReleaseFormat = "yyyy-MM-dd HH:mm";
		[DataMember(Name = "startUtc", IsRequired = true)]
		private string Release
		{
			readonly get => StartUtc?.ToString(ReleaseFormat, CultureInfo.InvariantCulture) ?? string.Empty;
			set
			{
				if (string.IsNullOrEmpty(value))
					startUtcTicks = 0;
				else if (DateTimeOffset.TryParseExact(value, ReleaseFormat, CultureInfo.InvariantCulture,
					DateTimeStyles.AssumeUniversal, out var release) && release.Ticks != 0)
					startUtcTicks = release.Ticks;
				else
					throw new SerializationException("Invalid UTC sale date.");
			}
		}
#endif

		public readonly bool IsOpen(ISaveReader player, DateTimeOffset now)
		{
			if (!Timed)
				return start == SaleStart.Always;

			DateTimeOffset from;
			if (start == SaleStart.FirstWin)
			{
				int seconds = player.Load(SaveKeys.FirstWinTime(courseId));
				if (seconds <= 0) return false;
				from = SaveKeys.FirstWinEpoch.AddSeconds(seconds);
			}
			else
			{
				if (StartUtc is not DateTimeOffset release) return false;
				from = release;
			}

			return now >= from && now - from < Duration;
		}
	}
}
