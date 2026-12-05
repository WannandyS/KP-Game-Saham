public static class QuizSessionRequest
{
    public static bool HasPendingRequest { get; private set; }
    public static QuizDatabase.QuizCategory RequestedTier { get; private set; }
    public static bool LoadedAdditively { get; private set; }
    public static string ReturnSceneName { get; private set; }

    public static void SetRequest(QuizDatabase.QuizCategory tier, bool loadAdditively, string returnSceneName)
    {
        RequestedTier = tier;
        LoadedAdditively = loadAdditively;
        ReturnSceneName = returnSceneName;
        HasPendingRequest = true;
    }

    public static bool Consume(out QuizDatabase.QuizCategory tier, out bool loadAdditively, out string returnSceneName)
    {
        tier = RequestedTier;
        loadAdditively = LoadedAdditively;
        returnSceneName = ReturnSceneName;

        if (!HasPendingRequest) return false;

        HasPendingRequest = false;
        return true;
    }
}