using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using TMPro;
using UnityEngine.SceneManagement;
using System.Globalization;

public class MarketOverviewController : MonoBehaviour
{
    public enum SortColumn
    {
        Name,
        Price,
        Change,
        Volume,
        MarketCap,
        Value
    }

    [Serializable]
    public struct ColumnHeaderUI
    {
        public SortColumn columnType;
        public TMP_Text headerText;
        [HideInInspector] public string originalText;
    }

    [Header("CSV Data Settings")]
    [Tooltip("Assign CSV text files for all stocks. Name files as 'SYMBOL.csv' (e.g., ADMR.csv)")]
    public TextAsset[] csvFiles;

    [Tooltip("Assign lq45_market_caps_2025.csv (Date + ticker columns)")]
    public TextAsset marketCapCsvAsset;

    [Header("Day Selection")]
    public int currentDayIndex = 1;
    public TMP_Text dayHeaderLabel;

    [Header("UI Prefab & Container")]
    public GameObject stockRowPrefab;
    public Transform rowContainer;

    [Header("Sorting State & UI")]
    public SortColumn currentSortColumn = SortColumn.Name;
    public bool isAscending = true;
    public ColumnHeaderUI[] columnHeaders;

    private readonly string arrowUp = " ▲";
    private readonly string arrowDown = " ▼";

    [Header("Stock Metadata Mock")]
    public float defaultTotalShares = 5000000000f;

    [Header("Target Scene")]
    public string detailSceneName = "DetailPerusahaan";

    private List<StockRowData> currentMarketData = new List<StockRowData>();

    // Key: 1-based dataset row index -> (UPPERCASE TICKER -> Market Cap in Rp)
    private readonly Dictionary<int, Dictionary<string, float>> marketCapByRowAndTicker =
        new Dictionary<int, Dictionary<string, float>>();
    private int parsedMarketCapRowCount = 0;

    private void Awake()
    {
        if (columnHeaders != null)
        {
            for (int i = 0; i < columnHeaders.Length; i++)
            {
                if (columnHeaders[i].headerText != null)
                {
                    columnHeaders[i].originalText = columnHeaders[i].headerText.text;
                }
            }
        }

        LoadMarketCapMatrix();
    }

    private void OnEnable()
    {
        SubscribeToManagers();
    }

    private void OnDisable()
    {
        UnsubscribeFromManagers();
    }

    private void SubscribeToManagers()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
            DaySimulationManager.Instance.OnDayChanged += HandleDayChanged;
        }

        LQ45IndexManager indexMgr = LQ45IndexManager.Instance != null
            ? LQ45IndexManager.Instance
            : FindAnyObjectByType<LQ45IndexManager>();

        if (indexMgr != null)
        {
            indexMgr.OnIndexConstituentsUpdated -= HandleIndexUpdated;
            indexMgr.OnIndexConstituentsUpdated += HandleIndexUpdated;
        }
    }

    private void UnsubscribeFromManagers()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
        }

        LQ45IndexManager indexMgr = LQ45IndexManager.Instance != null
            ? LQ45IndexManager.Instance
            : FindAnyObjectByType<LQ45IndexManager>();

        if (indexMgr != null)
        {
            indexMgr.OnIndexConstituentsUpdated -= HandleIndexUpdated;
        }
    }

    private void Start()
    {
        SubscribeToManagers();

        if (marketCapByRowAndTicker.Count == 0 && marketCapCsvAsset != null)
        {
            LoadMarketCapMatrix();
        }

        DaySimulationManager simMgr = DaySimulationManager.Instance != null
            ? DaySimulationManager.Instance
            : FindAnyObjectByType<DaySimulationManager>();

        if (simMgr != null)
        {
            UpdateMarketOverview(simMgr.currentDay, simMgr.CurrentDatasetDay);
        }
        else
        {
            UpdateMarketOverview(currentDayIndex, currentDayIndex);
        }
    }

    private void LoadMarketCapMatrix()
    {
        marketCapByRowAndTicker.Clear();
        parsedMarketCapRowCount = 0;

        if (marketCapCsvAsset == null || string.IsNullOrWhiteSpace(marketCapCsvAsset.text))
            return;

        string[] lines = marketCapCsvAsset.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length <= 1) return;

        string[] headers = lines[0].Split(',');
        string[] tickerByCol = new string[headers.Length];
        for (int c = 1; c < headers.Length; c++)
        {
            tickerByCol[c] = headers[c].Trim().Trim('"').ToUpperInvariant();
        }

        int dayRow = 1;
        for (int r = 1; r < lines.Length; r++)
        {
            string line = lines[r].Trim();
            if (string.IsNullOrWhiteSpace(line)) continue;

            string[] cols = line.Split(',');
            var rowMap = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

            for (int c = 1; c < cols.Length && c < tickerByCol.Length; c++)
            {
                string ticker = tickerByCol[c];
                if (string.IsNullOrEmpty(ticker)) continue;

                string rawVal = cols[c].Trim().Trim('"');
                if (!string.IsNullOrEmpty(rawVal) &&
                    float.TryParse(rawVal, NumberStyles.Any, CultureInfo.InvariantCulture, out float parsedCap))
                {
                    rowMap[ticker] = parsedCap;
                }
            }

            marketCapByRowAndTicker[dayRow] = rowMap;
            dayRow++;
        }

        parsedMarketCapRowCount = marketCapByRowAndTicker.Count;
    }

    private bool TryGetMarketCapFromCsv(string symbol, int datasetDay, out float marketCap)
    {
        marketCap = 0f;
        if (parsedMarketCapRowCount == 0 || string.IsNullOrWhiteSpace(symbol))
            return false;

        string cleanSymbol = symbol.Trim().ToUpperInvariant();
        int clampedRow = Mathf.Clamp(datasetDay, 1, parsedMarketCapRowCount);

        if (marketCapByRowAndTicker.TryGetValue(clampedRow, out var rowMap) &&
            rowMap.TryGetValue(cleanSymbol, out float exactCap))
        {
            marketCap = exactCap;
            return true;
        }

        return false;
    }

    private void HandleIndexUpdated()
    {
        DaySimulationManager simMgr = DaySimulationManager.Instance != null
            ? DaySimulationManager.Instance
            : FindAnyObjectByType<DaySimulationManager>();

        if (simMgr != null)
        {
            UpdateMarketOverview(simMgr.currentDay, simMgr.CurrentDatasetDay);
        }
    }

    private void HandleDayChanged(int spoofedDay)
    {
        DaySimulationManager simMgr = DaySimulationManager.Instance != null
            ? DaySimulationManager.Instance
            : FindAnyObjectByType<DaySimulationManager>();

        int datasetDay = simMgr != null ? simMgr.CurrentDatasetDay : spoofedDay;
        UpdateMarketOverview(spoofedDay, datasetDay);
    }

    public void UpdateMarketOverview(int spoofedDay, int datasetDay)
    {
        currentDayIndex = Mathf.Max(1, spoofedDay);
        if (dayHeaderLabel != null)
        {
            dayHeaderLabel.text = $"Day {currentDayIndex}";
        }

        currentMarketData.Clear();

        LQ45IndexManager indexMgr = LQ45IndexManager.Instance != null
            ? LQ45IndexManager.Instance
            : FindAnyObjectByType<LQ45IndexManager>();

        if (csvFiles != null)
        {
            int resolvedDatasetDay = Mathf.Max(1, datasetDay);
            foreach (TextAsset csvAsset in csvFiles)
            {
                if (csvAsset == null) continue;

                string stockSymbol = csvAsset.name;

                if (indexMgr != null &&
                    !indexMgr.IsStockInLQ45OnDatasetDay(stockSymbol, resolvedDatasetDay))
                {
                    continue;
                }

                StockRowData data = ParseCSVForDay(csvAsset.text, stockSymbol, resolvedDatasetDay);

                if (data != null)
                {
                    currentMarketData.Add(data);
                }
            }
        }

        ApplySort();
        RebuildRowUI();
        UpdateHeaderVisuals();
    }

    public void OnColumnHeaderClicked(int columnIndex)
    {
        SortColumn clickedColumn = (SortColumn)columnIndex;

        if (currentSortColumn == clickedColumn)
        {
            isAscending = !isAscending;
        }
        else
        {
            currentSortColumn = clickedColumn;
            isAscending = clickedColumn == SortColumn.Name;
        }

        ApplySort();
        RebuildRowUI();
        UpdateHeaderVisuals();
    }

    public void ApplySort()
    {
        switch (currentSortColumn)
        {
            case SortColumn.Name:
                currentMarketData = isAscending
                    ? currentMarketData.OrderBy(s => s.stockSymbol).ToList()
                    : currentMarketData.OrderByDescending(s => s.stockSymbol).ToList();
                break;
            case SortColumn.Price:
                currentMarketData = isAscending
                    ? currentMarketData.OrderBy(s => s.price).ToList()
                    : currentMarketData.OrderByDescending(s => s.price).ToList();
                break;
            case SortColumn.Change:
                currentMarketData = isAscending
                    ? currentMarketData.OrderBy(s => s.changePercent).ToList()
                    : currentMarketData.OrderByDescending(s => s.changePercent).ToList();
                break;
            case SortColumn.Volume:
                currentMarketData = isAscending
                    ? currentMarketData.OrderBy(s => s.volume).ToList()
                    : currentMarketData.OrderByDescending(s => s.volume).ToList();
                break;
            case SortColumn.MarketCap:
                currentMarketData = isAscending
                    ? currentMarketData.OrderBy(s => s.marketCap).ToList()
                    : currentMarketData.OrderByDescending(s => s.marketCap).ToList();
                break;
            case SortColumn.Value:
                currentMarketData = isAscending
                    ? currentMarketData.OrderBy(s => s.value).ToList()
                    : currentMarketData.OrderByDescending(s => s.value).ToList();
                break;
        }
    }

    private void UpdateHeaderVisuals()
    {
        if (columnHeaders == null) return;

        for (int i = 0; i < columnHeaders.Length; i++)
        {
            if (columnHeaders[i].headerText == null) continue;

            columnHeaders[i].headerText.text = columnHeaders[i].originalText;

            if (columnHeaders[i].columnType == currentSortColumn)
            {
                string arrow = isAscending ? arrowUp : arrowDown;
                columnHeaders[i].headerText.text = columnHeaders[i].originalText + arrow;
            }
        }
    }

    private void RebuildRowUI()
    {
        if (rowContainer == null) return;

        foreach (Transform child in rowContainer)
        {
            Destroy(child.gameObject);
        }

        foreach (StockRowData data in currentMarketData)
        {
            InstantiateRowUI(data);
        }
    }

    private StockRowData ParseCSVForDay(string csvContent, string symbol, int day)
    {
        string[] lines = csvContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length <= 1) return null;

        int maxRowIndex = lines.Length - 1;
        int rowIndex = Mathf.Clamp(day, 1, maxRowIndex);

        string[] currentCols = lines[rowIndex].Split(',');
        if (currentCols.Length < 7) return null;

        float currentClose = float.Parse(currentCols[2], CultureInfo.InvariantCulture);
        float currentVolume = float.Parse(currentCols[6], CultureInfo.InvariantCulture);

        float closePercentChange = 0f;
        if (rowIndex > 1)
        {
            string[] prevCols = lines[rowIndex - 1].Split(',');
            float prevClose = float.Parse(prevCols[2], CultureInfo.InvariantCulture);
            if (prevClose > 0f)
            {
                closePercentChange = ((currentClose - prevClose) / prevClose) * 100f;
            }
        }

        float calculatedValue = currentClose * currentVolume;

        float calculatedMarketCap;
        if (TryGetMarketCapFromCsv(symbol, rowIndex, out float matrixMarketCap))
        {
            calculatedMarketCap = matrixMarketCap;
        }
        else if (currentCols.Length >= 8 &&
                 float.TryParse(currentCols[7], NumberStyles.Any, CultureInfo.InvariantCulture, out float parsedMarketCap))
        {
            calculatedMarketCap = parsedMarketCap;
        }
        else
        {
            calculatedMarketCap = currentClose * defaultTotalShares;
        }

        return new StockRowData
        {
            stockSymbol = symbol,
            date = currentCols[0],
            price = currentClose,
            volume = currentVolume,
            changePercent = closePercentChange,
            value = calculatedValue,
            marketCap = calculatedMarketCap
        };
    }

    private void InstantiateRowUI(StockRowData data)
    {
        if (stockRowPrefab == null || rowContainer == null) return;

        GameObject newRow = Instantiate(stockRowPrefab, rowContainer);
        StockRowUI rowUI = newRow.GetComponent<StockRowUI>();

        if (rowUI != null)
        {
            TextAsset priceCsv = GetCsvAssetBySymbol(data.stockSymbol);
            string companyName = SelectedStockData.GetCompanyName(data.stockSymbol);

            rowUI.SetupRow(data, priceCsv, companyName);
        }
    }

    private TextAsset GetCsvAssetBySymbol(string symbol)
    {
        if (csvFiles == null) return null;
        foreach (TextAsset csv in csvFiles)
        {
            if (csv != null && csv.name.Equals(symbol, StringComparison.OrdinalIgnoreCase))
            {
                return csv;
            }
        }
        return null;
    }

    public void OnDetailsButtonClicked(StockRowData data)
    {
        if (data == null) return;

        SelectedStockData.StockTicker = data.stockSymbol;
        SelectedStockData.CompanyName = SelectedStockData.GetCompanyName(data.stockSymbol);
        SelectedStockData.PriceCsvAsset = GetCsvAssetBySymbol(data.stockSymbol);
        SelectedStockData.OpenOnGraphTab = false;

        PlayerPrefs.SetString("SelectedStockSymbol", data.stockSymbol);
        int activeDay = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.currentDay : currentDayIndex;
        PlayerPrefs.SetInt("SelectedDayIndex", activeDay);
        PlayerPrefs.Save();

        SceneManager.LoadScene(detailSceneName);
    }

    public void NextDay()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.NextDay();
        }
        else
        {
            UpdateMarketOverview(currentDayIndex + 1, currentDayIndex + 1);
        }
    }

    public void PreviousDay()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.PreviousDay();
        }
        else
        {
            UpdateMarketOverview(currentDayIndex - 1, currentDayIndex - 1);
        }
    }
}