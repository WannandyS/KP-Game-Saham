using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class EduDay : MonoBehaviour
{
    [Header("Day Display (Spoofed Day)")]
    [Tooltip("Shows the synced spoofed day, e.g., 'Day 1 / 50'")]
    public TMP_Text spoofedDayText;

    [Tooltip("Optional debug/context label showing mapped dataset day, e.g., 'Dataset Day 103'")]
    public TMP_Text datasetDayText;

    [Header("Optional Synced Next Day Button")]
    [Tooltip("Optional button in the educational view that advances DaySimulationManager.")]
    public Button nextDayButton;

    [Header("Optional 4-Day Pop Quiz Hook")]
    public int quizIntervalDays = 4;
    public event Action<int> OnFourDayCheckpointReached;

    private int lastQuizTriggeredDay = -1;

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

    private void OnDisable()
    {
        if (nextDayButton != null)
        {
            nextDayButton.onClick.RemoveListener(AdvanceSimulationDay);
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
    }

    public void AdvanceSimulationDay()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.NextDay();
        }
        else
        {
            Debug.LogWarning("[EducationDaySync] DaySimulationManager.Instance not found.");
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

        if (quizIntervalDays > 0 && spoofedDay > 1 && spoofedDay % quizIntervalDays == 0 && spoofedDay != lastQuizTriggeredDay)
        {
            lastQuizTriggeredDay = spoofedDay;
            OnFourDayCheckpointReached?.Invoke(spoofedDay);
        }
    }
}