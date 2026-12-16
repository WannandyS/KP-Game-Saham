using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using TMPro;

public class WalletHudUI : MonoBehaviour
{
    [Header("Cash & Equity Display (Assign What You Need)")]
    public TMP_Text cashText;
    public TMP_Text equityText;
    public TMP_Text netWorthText;
    public TMP_Text profitLossText;

    [Header("Formatting")]
    public string prefix = "Rp";
    public bool useIndonesianCulture = true;

    [Header("Optional Price CSVs (Fallback to Resources if empty)")]
    public List<TextAsset> csvDatasets = new List<TextAsset>();

    private bool isSubscribedToPortfolio;
    private bool isSubscribedToDay;
    private int lastObservedDay = -1;
    private float lastObservedCash = float.NaN;

    private void OnEnable()
    {
        TrySubscribe();
        RefreshHud();
    }

    private void Start()
    {
        TrySubscribe();
        RefreshHud();
    }

    private void Update()
    {
        if ((!isSubscribedToPortfolio && PortfolioManager.Instance != null) ||
            (!isSubscribedToDay && DaySimulationManager.Instance != null))
        {
            TrySubscribe();
            RefreshHud();
        }

        int currentDay = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.currentDay : 1;
        float currentCash = PortfolioManager.Instance != null ? PortfolioManager.Instance.currentCash : 0f;

        if (currentDay != lastObservedDay || !Mathf.Approximately(currentCash, lastObservedCash))
        {
            RefreshHud();
        }
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    private void OnDestroy()
    {
        Unsubscribe();
    }

    private void TrySubscribe()
    {
        if (PortfolioManager.Instance != null)
        {
            PortfolioManager.Instance.OnPortfolioUpdated -= RefreshHud;
            PortfolioManager.Instance.OnPortfolioUpdated += RefreshHud;
            isSubscribedToPortfolio = true;
        }

        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
            DaySimulationManager.Instance.OnDayChanged += HandleDayChanged;
            isSubscribedToDay = true;
        }
    }

    private void Unsubscribe()
    {
        if (PortfolioManager.Instance != null)
        {
            PortfolioManager.Instance.OnPortfolioUpdated -= RefreshHud;
        }
        isSubscribedToPortfolio = false;

        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
        }
        isSubscribedToDay = false;
    }

    private void HandleDayChanged(int day)
    {
        RefreshHud();
    }

    public void RefreshHud()
    {
        if (PortfolioManager.Instance == null) return;

        float cash = PortfolioManager.Instance.currentCash;
        float totalEquity = 0f;

        foreach (var kvp in PortfolioManager.Instance.GetAllHoldings())
        {
            var pos = kvp.Value;
            if (pos == null || pos.totalShares <= 0) continue;

            float price = ResolveCurrentPrice(pos.stockSymbol);
            if (price <= 0f) price = pos.AverageBuyPrice;

            totalEquity += pos.totalShares * price;
        }

        float netWorth = cash + totalEquity;
        float startingCash = PortfolioManager.Instance.startingCash;
        float totalPnL = netWorth - startingCash;

        lastObservedCash = cash;
        lastObservedDay = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.currentDay : 1;

        IFormatProvider culture = useIndonesianCulture ? new CultureInfo("id-ID") : CultureInfo.InvariantCulture;

        if (cashText != null)
            cashText.text = $"{prefix}{cash.ToString("N0", culture)}";

        if (equityText != null)
            equityText.text = $"{prefix}{totalEquity.ToString("N0", culture)}";

        if (netWorthText != null)
            netWorthText.text = $"{prefix}{netWorth.ToString("N0", culture)}";

        if (profitLossText != null)
        {
            string sign = totalPnL >= 0f ? "+" : "";
            string color = totalPnL >= 0f ? "#1FBA77" : "#E63946";
            profitLossText.text = $"<color={color}>{sign}{prefix}{totalPnL.ToString("N0", culture)}</color>";
        }
    }

    private float ResolveCurrentPrice(string stockSymbol)
    {
        if (string.IsNullOrWhiteSpace(stockSymbol)) return 0f;

        string normalized = stockSymbol.Trim().ToLowerInvariant().Replace(".csv", "").Replace("_csv", "");
        TextAsset targetCsv = null;

        if (csvDatasets != null)
        {
            targetCsv = csvDatasets.Find(csv =>
                csv != null &&
                csv.name.Trim().ToLowerInvariant().Replace(".csv", "").Replace("_csv", "") == normalized);
        }

        if (targetCsv == null)
        {
            targetCsv = Resources.Load<TextAsset>(stockSymbol.Trim().ToUpperInvariant());
        }

        if (targetCsv == null) return 0f;

        string[] lines = targetCsv.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length <= 1) return 0f;

        string[] headers = lines[0].Split(',');
        int closeIndex = -1;
        for (int i = 0; i < headers.Length; i++)
        {
            if (string.Equals(headers[i].Trim().Trim('"'), "Close", StringComparison.OrdinalIgnoreCase))
            {
                closeIndex = i;
                break;
            }
        }

        if (closeIndex == -1) return 0f;

        List<float> closes = new List<float>();
        for (int i = 1; i < lines.Length; i++)
        {
            string[] cols = lines[i].Split(',');
            if (cols.Length > closeIndex &&
                float.TryParse(cols[closeIndex].Trim().Trim('"'), NumberStyles.Float, CultureInfo.InvariantCulture, out float closeVal))
            {
                closes.Add(closeVal);
            }
        }

        if (closes.Count == 0) return 0f;

        int activeDatasetDay = DaySimulationManager.Instance != null
            ? DaySimulationManager.Instance.CurrentDatasetDay
            : closes.Count;

        int idx = Mathf.Clamp(activeDatasetDay - 1, 0, closes.Count - 1);
        return closes[idx];
    }
}
