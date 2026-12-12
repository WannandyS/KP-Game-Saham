using UnityEngine;
using TMPro;

public class DayIndicator : MonoBehaviour
{
    private TextMeshProUGUI dayText;

    private void Awake()
    {
        dayText = GetComponent<TextMeshProUGUI>();
    }

    private void OnEnable()
    {
        SubscribeAndRefresh();
    }

    private void Start()
    {
        SubscribeAndRefresh();
    }

    private void OnDisable()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
        }
    }

    private void SubscribeAndRefresh()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
            DaySimulationManager.Instance.OnDayChanged += HandleDayChanged;
            HandleDayChanged(DaySimulationManager.Instance.currentDay);
        }
    }

    private void HandleDayChanged(int spoofedDay)
    {
        if (dayText != null)
        {
            int cap = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.maxTradingDays : 30;
            dayText.text = $"Day {spoofedDay} / {cap}";
        }
    }
}