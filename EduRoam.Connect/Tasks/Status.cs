using EduRoam.Connect.Store;
using EduRoam.Localization;

using System;
using System.Globalization;

namespace EduRoam.Connect.Tasks
{
    public class Status
    {
        public IdentityProviderInfo? Identity { get; set; }

        public string? ProfileName => this.Identity?.DisplayName;

        public DateTime? ExpirationDate => this.Identity?.NotAfter;

        [MemberNotNullWhen(true, nameof(Identity))]
        [MemberNotNullWhen(true, nameof(ProfileName))]
        public bool ActiveProfile => this.Identity != null;

        /// <summary>
        /// The account has an end date and that date has passed
        /// </summary>
        public bool IsExpired => this.ExpirationDate != null && this.ExpirationDate <= DateTime.Now;

        /// <summary>
        /// How long the account is still valid, empty when that is not known or when the account has expired
        /// </summary>
        public string TimeLeft
        {
            get => this.ExpirationDate == null
                ? ""
                : FormatTimeLeft(this.ExpirationDate.Value - DateTime.Now);
        }

        /// <summary>
        /// One line that tells how long the account is valid, or that it has expired.
        /// Empty when the account has no end date.
        /// </summary>
        public string ValidityText
        {
            get
            {
                if (this.IsExpired)
                {
                    return Resources.AccountExpired;
                }

                var timeLeft = this.TimeLeft;
                return string.IsNullOrEmpty(timeLeft) ? "" : $"{Resources.LabelAccountValidFor}: {timeLeft}";
            }
        }

        /// <summary>
        /// Describes the remaining time in whole days, hours or minutes, rounded down.
        /// </summary>
        /// <returns>The description, empty when no time is left</returns>
        public static string FormatTimeLeft(TimeSpan timeLeft)
        {
            if (timeLeft <= TimeSpan.Zero)
            {
                return "";
            }

            if (timeLeft.TotalDays >= 2)
            {
                return string.Format(Resources.DaysLeft, ((int)timeLeft.TotalDays).ToString(CultureInfo.InvariantCulture));
            }
            else if (timeLeft.TotalHours >= 2)
            {
                return string.Format(Resources.HoursLeft, ((int)timeLeft.TotalHours).ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                return string.Format(Resources.MinutesLeft, ((int)timeLeft.TotalMinutes).ToString(CultureInfo.InvariantCulture));
            }
        }

        public string Version
        {
            get
            {
                var versionNumber = LetsWifi.Instance.VersionNumber;
                if (versionNumber == null)
                {
#if DEBUG
                    return Resources.VersionDebugNoVersion;
#else
                    return Resources.VersionReleaseNoVersion;
#endif
                }
                else
                {
#if DEBUG
                    return string.Format(Resources.VersionDebug, versionNumber);
#else
				    return string.Format(Resources.VersionRelease, versionNumber);
#endif
                }
            }
        }
    }
}
