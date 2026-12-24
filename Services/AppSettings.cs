namespace MauiApp3.Services
{
    public class AppSettings
    {
        /// <summary>
        /// Mantra recommends 14000 on the 0-100000 scale in its guide. This SDK build caps scores
        /// at 10000, so the same proportion is 1400. Never accept less than that.
        /// </summary>
        public const int StandardThreshold = 1400;

        public AppTheme Theme
        {
            get => (AppTheme)Preferences.Default.Get(nameof(Theme), (int)AppTheme.Unspecified);
            set => Preferences.Default.Set(nameof(Theme), (int)value);
        }

        /// <summary>Lowest score, out of 10000, that counts as the same finger.</summary>
        public int MatchThreshold
        {
            get => Math.Max(StandardThreshold, Preferences.Default.Get(nameof(MatchThreshold), StandardThreshold));
            set => Preferences.Default.Set(nameof(MatchThreshold), value);
        }

        public bool Sounds
        {
            get => Preferences.Default.Get(nameof(Sounds), true);
            set => Preferences.Default.Set(nameof(Sounds), value);
        }

        public void PlayResult(bool success)
        {
            if (!Sounds) return;
            if (success) System.Media.SystemSounds.Asterisk.Play();
            else System.Media.SystemSounds.Hand.Play();
        }
    }
}
