namespace MauiApp3.Services
{
    public class FingerprintMatcher(IFingerprintScanner scanner, UserStore store, AppSettings settings)
    {
        public bool IsMatch(int score) => score >= settings.MatchThreshold;

        /// <summary>Best score of a template against all of a user's samples.</summary>
        public Task<int> ScoreAsync(byte[] template, EnrolledUser user) =>
            Task.Run(() => user.GetTemplates().Max(t => scanner.Match(template, t)));

        /// <summary>The enrolled user this template belongs to, or null, with the best score found.</summary>
        public Task<(EnrolledUser? User, int Score)> IdentifyAsync(byte[] template)
        {
            var users = store.Users.ToList();
            return Task.Run(() =>
            {
                EnrolledUser? best = null;
                int bestScore = 0;

                foreach (var user in users)
                {
                    int score = user.GetTemplates().Max(t => scanner.Match(template, t));
                    if (score > bestScore) (best, bestScore) = (user, score);
                }

                return (IsMatch(bestScore) ? best : null, bestScore);
            });
        }
    }
}
