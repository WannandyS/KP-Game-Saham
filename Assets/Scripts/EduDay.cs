using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

public class EduDay : MonoBehaviour
{
    [Header("Day Display (Optional)")]
    [Tooltip("Shows the synced spoofed day, e.g., 'Day 1 / 50'")]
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

    // Static so an unclicked notification persists if the player switches between gameplay scenes
    private static int lastQuizTriggeredDay = -1;
    private static bool hasPendingQuiz = false;
    private static int pendingDay = 0;
    private static QuizDatabase.QuizCategory pendingTier = QuizDatabase.QuizCategory.tier0;

    private GameObject activeNotificationInstance;
    private TMP_Text activeNotificationText;
    private Button activeOpenButton;
    private Button activeCloseButton;

    private void OnEnable()
    {
        if (nextDayButton != null)
        {
            nextDayButton.onClick.RemoveListener(AdvanceSimulationDay);
            nextDayButton.onClick.AddListener(AdvanceSimulationDay);
        }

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

        Unsubscribe();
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
        HandleDayChanged(spoofedDay);

        if (hasPendingQuiz)
        {
            ShowQuizNotification(pendingDay, pendingTier);
        }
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
        int maxDays = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.maxTradingDays : 50;
        int datasetDay = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.CurrentDatasetDay : spoofedDay;

        if (spoofedDayText != null)
        {
            spoofedDayText.text = $"Day {spoofedDay} / {maxDays}";
        }

        if (datasetDayText != null)
        {
            datasetDayText.text = $"Dataset Day {datasetDay}";
        }

        if (quizIntervalDays > 0 &&
            spoofedDay > 1 &&
            spoofedDay % quizIntervalDays == 0 &&
            spoofedDay != lastQuizTriggeredDay)
        {
            lastQuizTriggeredDay = spoofedDay;
            pendingDay = spoofedDay;
            pendingTier = GetTierForDay(spoofedDay);
            hasPendingQuiz = true;

            ShowQuizNotification(pendingDay, pendingTier);
            OnFourDayCheckpointReached?.Invoke(pendingDay, pendingTier);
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
                // Fallback if QuizNotificationView wasn't attached to the prefab root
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

    public void OpenAvailableQuiz()
    {
        if (!hasPendingQuiz) return;

        hasPendingQuiz = false;
        if (activeNotificationInstance != null)
        {
            activeNotificationInstance.SetActive(false);
        }

        string currentSceneName = SceneManager.GetActiveScene().name;
        QuizSessionRequest.SetRequest(pendingTier, loadQuizSceneAdditively, currentSceneName);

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
        hasPendingQuiz = false;
        if (activeNotificationInstance != null)
        {
            activeNotificationInstance.SetActive(false);
        }
    }

    public static void ResetCheckpointHistory()
    {
        lastQuizTriggeredDay = -1;
        hasPendingQuiz = false;
        pendingDay = 0;
        pendingTier = QuizDatabase.QuizCategory.tier0;
    }
}