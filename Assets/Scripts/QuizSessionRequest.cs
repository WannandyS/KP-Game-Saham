public static class QuizSessionRequest
{
    public static bool HasPendingRequest { get; private set; }
    public static int ScheduledDay { get; private set; }
    public static QuizDatabase.QuizCategory RequestedTier { get; private set; }
    public static bool LoadedAdditively { get; private set; }
    public static string ReturnSceneName { get; private set; }

    public static void SetRequest(int scheduledDay, QuizDatabase.QuizCategory tier, bool loadAdditively, string returnSceneName)
    {
        ScheduledDay = scheduledDay;
        RequestedTier = tier;
        LoadedAdditively = loadAdditively;
        ReturnSceneName = returnSceneName;
        HasPendingRequest = true;
    }

    public static void Clear()
    {
        HasPendingRequest = false;
        ScheduledDay = 0;
        LoadedAdditively = false;
        ReturnSceneName = null;
    }

    public static bool TryConsumeValid(int currentSpoofedDay, out int day, out QuizDatabase.QuizCategory tier, out bool loadAdditively, out string returnSceneName)
    {
        day = ScheduledDay;
        tier = RequestedTier;
        loadAdditively = LoadedAdditively;
        returnSceneName = ReturnSceneName;

        if (!HasPendingRequest || ScheduledDay != currentSpoofedDay)
        {
            Clear();
            return false;
        }

        HasPendingRequest = false;
        return true;
    }
}
