using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

public class EduDay : MonoBehaviour
{
    [Header("Day Display (Optional)")]
    [Tooltip("Shows the synced spoofed day, e.g., 'Day 1 / 30'")]
    public TMP_Text spoofedDayText;

    [Tooltip("Optional debug label showing mapped dataset day, e.g., 'Dataset Day 103'")]
    public TMP_Text datasetDayText;

    [Header("4-Day Quiz Schedule & Difficulty Thresholds")]
    public int quizIntervalDays = 4;
    [Tooltip("Days before this trigger tier0 (Mudah). Default: Days 4 & 8")]
    public int tier1StartDay = 11;
    [Tooltip("Days from this onward trigger tier2 (Sulit - 1 question). Default: Days 20, 24, 28+")]
    public int tier2StartDay = 19;

    [Header("Optional Synced Next Day Button")]
    public Button nextDayButton;

    [Header("Notification Prefab Setup")]
    [Tooltip("Drag your QuizNotificationBanner.prefab asset here")]
    public GameObject quizNotificationPrefab;
    [Tooltip("Canvas where the notification prefab will spawn (auto-finds scene Canvas if left empty)")]
    public Transform notificationParentCanvas;

    [Header("Separate Quiz Scene")]
    [Tooltip("Exact name of your Quiz scene in Build Settings")]
    public string quizSceneName = "QuizScene";
    [Tooltip("True = overlays QuizScene additively so this scene stays loaded underneath")]
    public bool loadQuizSceneAdditively = true;

    public event Action<int, QuizDatabase.QuizCategory> OnFourDayCheckpointReached;

    private static readonly HashSet<int> completedQuizDays = new HashSet<int>();
    private static bool hasPendingQuiz = false;
    private static int pendingDay = 0;
    private static QuizDatabase.QuizCategory pendingTier = QuizDatabase.QuizCategory.tier0;

    private GameObject activeNotificationInstance;
    private TMP_Text activeNotificationText;
    private Button activeOpenButton;
    private Button activeCloseButton;

    public static bool IsScheduledQuizDay(int spoofedDay, int intervalDays)
    {
        return intervalDays > 0 && spoofedDay > 1 && spoofedDay % intervalDays == 0;
    }

    public static bool IsQuizAvailableForDay(int spoofedDay, int intervalDays)
    {
        return IsScheduledQuizDay(spoofedDay, intervalDays) && !completedQuizDays.Contains(spoofedDay);
    }

    public static bool HasCompletedQuizOnDay(int spoofedDay)
    {
        return completedQuizDays.Contains(spoofedDay);
    }

    public static void MarkQuizCompleted(int spoofedDay)
    {
        if (spoofedDay > 0)
        {
            completedQuizDays.Add(spoofedDay);
        }

        if (pendingDay == spoofedDay)
        {
            hasPendingQuiz = false;
            pendingDay = 0;
        }

        QuizSessionRequest.Clear();
    }

    private void OnEnable()
    {
        if (nextDayButton != null)
        {
            nextDayButton.onClick.RemoveListener(AdvanceSimulationDay);
            nextDayButton.onClick.AddListener(AdvanceSimulationDay);
        }

        SceneManager.sceneLoaded += HandleSceneLoaded;
        Subscribe();
        SyncNow();
    }

    private void Start()
    {
        Subscribe();
        SyncNow();
    }

    private void OnDisable()
    {
        if (nextDayButton != null)
        {
            nextDayButton.onClick.RemoveListener(AdvanceSimulationDay);
        }

        if (activeOpenButton != null)
        {
            activeOpenButton.onClick.RemoveListener(OpenAvailableQuiz);
        }

        if (activeCloseButton != null)
        {
            activeCloseButton.onClick.RemoveListener(DismissNotification);
        }

        SceneManager.sceneLoaded -= HandleSceneLoaded;
        Unsubscribe();
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RefreshNotificationForCurrentDay();
    }

    private void Subscribe()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
            DaySimulationManager.Instance.OnDayChanged += HandleDayChanged;
        }
    }

    private void Unsubscribe()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
        }
    }

    public void SyncNow()
    {
        int spoofedDay = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.currentDay : 1;
        HandleDayChanged(spoofedDay, isInitialSync: true);
    }

    public void AdvanceSimulationDay()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.NextDay();
        }
        else
        {
            Debug.LogWarning("[EduDay] DaySimulationManager.Instance not found.");
        }
    }

    private void HandleDayChanged(int spoofedDay)
    {
        HandleDayChanged(spoofedDay, isInitialSync: false);
    }

    private void HandleDayChanged(int spoofedDay, bool isInitialSync)
    {
        int maxDays = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.maxTradingDays : 30;
        int datasetDay = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.CurrentDatasetDay : spoofedDay;

        if (spoofedDayText != null)
        {
            spoofedDayText.text = $"Day {spoofedDay} / {maxDays}";
        }

        if (datasetDayText != null)
        {
            datasetDayText.text = $"Dataset Day {datasetDay}";
        }

        if (IsQuizAvailableForDay(spoofedDay, quizIntervalDays))
        {
            bool isNewCheckpoint = (pendingDay != spoofedDay || !hasPendingQuiz);
            pendingDay = spoofedDay;
            pendingTier = GetTierForDay(spoofedDay);
            hasPendingQuiz = true;

            if (isNewCheckpoint && !isInitialSync)
            {
                OnFourDayCheckpointReached?.Invoke(pendingDay, pendingTier);
            }
        }
        else
        {
            // Expire any previous unplayed quiz when advancing to a non-quiz day or already-completed day
            hasPendingQuiz = false;
            pendingDay = 0;
            QuizSessionRequest.Clear();
        }

        RefreshNotificationForCurrentDay();
    }

    private void RefreshNotificationForCurrentDay()
    {
        int currentDay = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.currentDay : 1;
        bool inQuizScene = !string.IsNullOrEmpty(quizSceneName) &&
                           SceneManager.GetActiveScene().name.Equals(quizSceneName, StringComparison.OrdinalIgnoreCase);

        if (!inQuizScene && hasPendingQuiz && pendingDay == currentDay && IsQuizAvailableForDay(currentDay, quizIntervalDays))
        {
            ShowQuizNotification(pendingDay, pendingTier);
        }
        else
        {
            HideNotification();
        }
    }

    public QuizDatabase.QuizCategory GetTierForDay(int day)
    {
        if (day >= tier2StartDay) return QuizDatabase.QuizCategory.tier2;
        if (day >= tier1StartDay) return QuizDatabase.QuizCategory.tier1;
        return QuizDatabase.QuizCategory.tier0;
    }

    private void ShowQuizNotification(int day, QuizDatabase.QuizCategory tier)
    {
        if (activeNotificationInstance == null)
        {
            if (quizNotificationPrefab == null)
            {
                Debug.LogWarning("[EduDay] Quiz Notification Prefab is not assigned!");
                return;
            }

            Transform parent = notificationParentCanvas;
            if (parent == null)
            {
                Canvas sceneCanvas = FindFirstObjectByType<Canvas>();
                if (sceneCanvas != null) parent = sceneCanvas.transform;
            }

            activeNotificationInstance = Instantiate(quizNotificationPrefab, parent);

            QuizNotificationView view = activeNotificationInstance.GetComponent<QuizNotificationView>();
            if (view != null)
            {
                activeNotificationText = view.messageText;
                activeOpenButton = view.openQuizButton;
                activeCloseButton = view.closeButton;
            }
            else
            {
                activeNotificationText = activeNotificationInstance.GetComponentInChildren<TMP_Text>(true);
                Button[] buttons = activeNotificationInstance.GetComponentsInChildren<Button>(true);
                if (buttons.Length > 0) activeOpenButton = buttons[0];
                if (buttons.Length > 1) activeCloseButton = buttons[1];
            }
        }

        activeNotificationInstance.SetActive(true);
        activeNotificationInstance.transform.SetAsLastSibling();

        if (activeOpenButton != null)
        {
            activeOpenButton.onClick.RemoveListener(OpenAvailableQuiz);
            activeOpenButton.onClick.AddListener(OpenAvailableQuiz);
        }

        if (activeCloseButton != null)
        {
            activeCloseButton.onClick.RemoveListener(DismissNotification);
            activeCloseButton.onClick.AddListener(DismissNotification);
        }

        if (activeNotificationText != null)
        {
            string levelName = tier == QuizDatabase.QuizCategory.tier0 ? "Mudah"
                             : tier == QuizDatabase.QuizCategory.tier1 ? "Sedang"
                             : "Sulit";
            activeNotificationText.text = $"Kuis Hari ke-{day} Tersedia! (Level: {levelName})";
        }
    }

    private void HideNotification()
    {
        if (activeNotificationInstance != null)
        {
            activeNotificationInstance.SetActive(false);
        }
    }

    public void OpenAvailableQuiz()
    {
        int currentDay = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.currentDay : 1;
        if (!hasPendingQuiz || pendingDay != currentDay || !IsQuizAvailableForDay(currentDay, quizIntervalDays))
            return;

        HideNotification();

        string currentSceneName = SceneManager.GetActiveScene().name;
        QuizSessionRequest.SetRequest(pendingDay, pendingTier, loadQuizSceneAdditively, currentSceneName);

        if (loadQuizSceneAdditively)
        {
            SceneManager.LoadScene(quizSceneName, LoadSceneMode.Additive);
        }
        else
        {
            SceneManager.LoadScene(quizSceneName, LoadSceneMode.Single);
        }
    }

    public void DismissNotification()
    {
        // Hides the banner on screen while keeping the quiz available until the day advances
        HideNotification();
    }

    public static void ResetCheckpointHistory()
    {
        completedQuizDays.Clear();
        hasPendingQuiz = false;
        pendingDay = 0;
        pendingTier = QuizDatabase.QuizCategory.tier0;
        QuizSessionRequest.Clear();
    }
}
