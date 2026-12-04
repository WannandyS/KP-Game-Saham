using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class WarningPopUp : MonoBehaviour
{
    [Header("UI References")]
    public GameObject popupRoot;
    public TMP_Text bodyText;
    public Button closeButton;

    // Menyimpan kunci peringatan yang sudah ditampilkan agar tidak muncul berulang di hari yang sama
    private static readonly HashSet<string> shownWarnings = new HashSet<string>();

    private void Start()
    {
        if (popupRoot != null)
        {
            popupRoot.SetActive(false);
        }

        if (closeButton != null)
        {
            closeButton.onClick.RemoveAllListeners();
            closeButton.onClick.AddListener(ClosePopUp);
        }

        CheckAndShowWarning();
    }

    private void OnEnable()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
            DaySimulationManager.Instance.OnDayChanged += HandleDayChanged;
        }
    }

    private void OnDisable()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
        }
    }

    private void HandleDayChanged(int spoofedDay)
    {
        CheckAndShowWarning();
    }

    public void CheckAndShowWarning()
    {
        LQ45IndexManager indexMgr = LQ45IndexManager.Instance != null
            ? LQ45IndexManager.Instance
            : FindAnyObjectByType<LQ45IndexManager>();

        DaySimulationManager simMgr = DaySimulationManager.Instance != null
            ? DaySimulationManager.Instance
            : FindAnyObjectByType<DaySimulationManager>();

        if (indexMgr == null || simMgr == null) return;

        int currentDatasetDay = simMgr.CurrentDatasetDay;

        if (indexMgr.TryGetEvaluationReminder(currentDatasetDay, out LQ45IndexManager.EvaluationSummary info))
        {
            string warningKey = $"{info.effectiveDatasetDay}_{info.daysRemaining}";
            if (shownWarnings.Contains(warningKey)) return;

            shownWarnings.Add(warningKey);
            DisplayPopup(info, simMgr);
        }
    }

    private void DisplayPopup(LQ45IndexManager.EvaluationSummary info, DaySimulationManager simMgr)
    {
        if (popupRoot == null || bodyText == null) return;

        string removedList = info.removedTickers.Count > 0
            ? string.Join(", ", info.removedTickers)
            : "-";

        string addedList = info.addedTickers.Count > 0
            ? string.Join(", ", info.addedTickers)
            : "-";

        // Cek apakah pemain saat ini memiliki saham yang akan/sudah dikeluarkan
        List<string> ownedWarnedTickers = new List<string>();
        if (PortfolioManager.Instance != null)
        {
            foreach (string ticker in info.removedTickers)
            {
                if (PortfolioManager.Instance.GetOwnedLots(ticker) > 0)
                {
                    ownedWarnedTickers.Add(ticker);
                }
            }
        }

        string portfolioNote = ownedWarnedTickers.Count > 0
            ? $"\n\nPerhatian: Anda memiliki saham <b>{string.Join(", ", ownedWarnedTickers)}</b> di portofolio. Segera pertimbangkan untuk menjualnya."
            : "";

        if (info.daysRemaining > 0)
        {
            int targetSpoofedDay = simMgr.currentDay + info.daysRemaining;
            bodyText.text =
                $"Dalam <b>{info.daysRemaining} hari lagi</b> (Day {targetSpoofedDay}), Bursa akan melakukan evaluasi indeks LQ45.\n\n" +
                $"Saham yang akan <b>KELUAR</b>: <color=#FF5555><b>{removedList}</b></color>\n" +
                $"Saham yang akan <b>MASUK</b>: <color=#55FF77><b>{addedList}</b></color>" +
                portfolioNote;
        }
        else
        {
            bodyText.text =
                $"<b>Hari ini (Day {simMgr.currentDay})</b> evaluasi indeks LQ45 resmi berlaku.\n\n" +
                $"Saham yang <b>KELUAR</b>: <color=#FF5555><b>{removedList}</b></color>\n" +
                $"Saham yang <b>MASUK</b>: <color=#55FF77><b>{addedList}</b></color>" +
                portfolioNote;
        }

        popupRoot.SetActive(true);
        popupRoot.transform.SetAsLastSibling();
    }

    public void ClosePopUp()
    {
        if (popupRoot != null)
        {
            popupRoot.SetActive(false);
        }
    }

    public static void ResetShownWarnings()
    {
        shownWarnings.Clear();
    }
}