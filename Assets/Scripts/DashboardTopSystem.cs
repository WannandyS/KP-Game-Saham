using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using TMPro;

public class DashboardTopSystem : MonoBehaviour
{
    [Serializable]
    public class StockMoverSlotUI
    {
        [Tooltip("Opsional: GameObject baris untuk disembunyikan jika data kurang dari 5.")]
        public GameObject rowRoot;

        [Tooltip("Teks kode emiten saham (misal: AKRA).")]
        public TMP_Text tickerText;

        [Tooltip("Teks harga penutupan hari ini (misal: 1,100).")]
        public TMP_Text priceText;

        [Tooltip("Teks persentase perubahan harian (misal: +22.22% atau -14.98%).")]
        public TMP_Text changePercentText;
    }

    [Header("Dataset Saham (CSV LQ45)")]
    [Tooltip("Masukkan semua file CSV saham dari folder Assets/lq45_csvs (kecuali file indeks jika tidak ingin ikut).")]
    public List<TextAsset> stockCsvAssets = new List<TextAsset>();

    [Tooltip("Opsional: Nama file CSV yang dikecualikan (misal: indeks).")]
    public List<string> excludedFileNames = new List<string> { "indeks", "LQ45" };

    [Header("Filter Kenaikan & Penurunan")]
    [Tooltip("Jika true, Kenaikan Hari Ini hanya menampilkan saham dengan % > 0.")]
    public bool onlyPositiveForGainers = true;

    [Tooltip("Jika true, Penurunan Hari Ini hanya menampilkan saham dengan % < 0.")]
    public bool onlyNegativeForLosers = true;

    [Header("5 Slot UI Kenaikan Hari Ini (Top Gainers)")]
    public StockMoverSlotUI[] topGainerSlots = new StockMoverSlotUI[5];

    [Header("5 Slot UI Penurunan Hari Ini (Top Losers)")]
    public StockMoverSlotUI[] topLoserSlots = new StockMoverSlotUI[5];

    [Header("Warna Teks Persentase")]
    public Color gainColor = new Color(0.18f, 0.80f, 0.44f, 1f); // Hijau
    public Color lossColor = new Color(0.91f, 0.30f, 0.24f, 1f); // Merah
    public Color neutralColor = Color.white;

    private struct DailyCandle
    {
        public float close;
    }

    private class StockDailyData
    {
        public string ticker;
        public List<DailyCandle> candles = new List<DailyCandle>();
    }

    private struct StockMoverResult
    {
        public string ticker;
        public float price;
        public float changePercent;
    }

    private readonly List<StockDailyData> parsedStocks = new List<StockDailyData>();
    private bool isSubscribed = false;

    private void Awake()
    {
        ParseAllStockCsvs();
    }

    private void OnEnable()
    {
        TrySubscribeAndRefresh();
    }

    private void Start()
    {
        TrySubscribeAndRefresh();
    }

    private void Update()
    {
        if (!isSubscribed && DaySimulationManager.Instance != null)
        {
            TrySubscribeAndRefresh();
        }
    }

    private void OnDisable()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
        }
        isSubscribed = false;
    }

    private void TrySubscribeAndRefresh()
    {
        if (parsedStocks.Count == 0)
        {
            ParseAllStockCsvs();
        }

        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
            DaySimulationManager.Instance.OnDayChanged += HandleDayChanged;
            isSubscribed = true;

            HandleDayChanged(DaySimulationManager.Instance.currentDay);
        }
        else
        {
            RefreshForDatasetDay(1);
        }
    }

    private void ParseAllStockCsvs()
    {
        parsedStocks.Clear();
        if (stockCsvAssets == null) return;

        foreach (TextAsset csv in stockCsvAssets)
        {
            if (csv == null || string.IsNullOrWhiteSpace(csv.text)) continue;

            bool isExcluded = excludedFileNames.Any(ex =>
                !string.IsNullOrWhiteSpace(ex) &&
                csv.name.Equals(ex.Trim(), StringComparison.OrdinalIgnoreCase));

            if (isExcluded) continue;

            StockDailyData stock = new StockDailyData
            {
                ticker = csv.name.Trim().ToUpperInvariant()
            };

            using (var reader = new StringReader(csv.text))
            {
                string line;
                int closeColIndex = 4; // Default: Date(0), Open(1), High(2), Low(3), Close(4)
                bool headerChecked = false;

                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    string[] cols = line.Split(',');

                    if (!headerChecked)
                    {
                        headerChecked = true;
                        string firstCol = cols[0].Trim().Trim('"');
                        if (firstCol.Equals("Date", StringComparison.OrdinalIgnoreCase))
                        {
                            for (int c = 0; c < cols.Length; c++)
                            {
                                string colName = cols[c].Trim().Trim('"');
                                if (colName.Equals("Close", StringComparison.OrdinalIgnoreCase))
                                {
                                    closeColIndex = c;
                                    break;
                                }
                            }
                            continue;
                        }
                    }

                    if (cols.Length > closeColIndex)
                    {
                        string rawClose = cols[closeColIndex].Trim().Trim('"');
                        if (float.TryParse(rawClose, NumberStyles.Any, CultureInfo.InvariantCulture, out float closeVal))
                        {
                            stock.candles.Add(new DailyCandle { close = closeVal });
                        }
                    }
                }
            }

            if (stock.candles.Count > 0)
            {
                parsedStocks.Add(stock);
            }
        }
    }

    private void HandleDayChanged(int spoofedDay)
    {
        int datasetDay = DaySimulationManager.Instance != null
            ? DaySimulationManager.Instance.CurrentDatasetDay
            : Mathf.Max(1, spoofedDay);

        RefreshForDatasetDay(datasetDay);
    }

    public void RefreshForDatasetDay(int datasetDay)
    {
        if (parsedStocks.Count == 0) return;

        int dayIndex = Mathf.Max(0, datasetDay - 1);
        List<StockMoverResult> todayMovers = new List<StockMoverResult>(parsedStocks.Count);

        foreach (var stock in parsedStocks)
        {
            if (stock.candles.Count == 0) continue;

            int clampedIdx = Mathf.Clamp(dayIndex, 0, stock.candles.Count - 1);
            float todayClose = stock.candles[clampedIdx].close;
            float prevClose = clampedIdx > 0 ? stock.candles[clampedIdx - 1].close : todayClose;

            float pctChange = prevClose > 0f ? ((todayClose - prevClose) / prevClose) * 100f : 0f;

            todayMovers.Add(new StockMoverResult
            {
                ticker = stock.ticker,
                price = todayClose,
                changePercent = pctChange
            });
        }

        // 1. Urutkan Top 5 Kenaikan Terbesar (descending)
        var gainersQuery = todayMovers
            .OrderByDescending(m => m.changePercent)
            .ThenBy(m => m.ticker);

        List<StockMoverResult> topGainers = (onlyPositiveForGainers
            ? gainersQuery.Where(m => m.changePercent > 0.0001f)
            : gainersQuery)
            .Take(topGainerSlots.Length)
            .ToList();

        // 2. Urutkan Top 5 Penurunan Terbesar (ascending: paling minus di atas)
        var losersQuery = todayMovers
            .OrderBy(m => m.changePercent)
            .ThenBy(m => m.ticker);

        List<StockMoverResult> topLosers = (onlyNegativeForLosers
            ? losersQuery.Where(m => m.changePercent < -0.0001f)
            : losersQuery)
            .Take(topLoserSlots.Length)
            .ToList();

        ApplyToSlots(topGainerSlots, topGainers, isGainerList: true);
        ApplyToSlots(topLoserSlots, topLosers, isGainerList: false);
    }

    private void ApplyToSlots(StockMoverSlotUI[] slots, List<StockMoverResult> items, bool isGainerList)
    {
        if (slots == null) return;

        for (int i = 0; i < slots.Length; i++)
        {
            StockMoverSlotUI slot = slots[i];
            if (slot == null) continue;

            bool hasData = i < items.Count;

            if (slot.rowRoot != null)
            {
                slot.rowRoot.SetActive(hasData);
            }

            if (!hasData)
            {
                if (slot.tickerText != null) slot.tickerText.text = "-";
                if (slot.priceText != null) slot.priceText.text = "-";
                if (slot.changePercentText != null)
                {
                    slot.changePercentText.text = "0.00%";
                    slot.changePercentText.color = neutralColor;
                }
                continue;
            }

            StockMoverResult item = items[i];

            if (slot.tickerText != null)
            {
                slot.tickerText.text = item.ticker;
            }

            if (slot.priceText != null)
            {
                slot.priceText.text = item.price.ToString("N0", CultureInfo.InvariantCulture);
            }

            if (slot.changePercentText != null)
            {
                string sign = item.changePercent > 0.0001f ? "+" : "";
                slot.changePercentText.text = $"{sign}{item.changePercent:0.00}%";

                if (item.changePercent > 0.0001f)
                    slot.changePercentText.color = gainColor;
                else if (item.changePercent < -0.0001f)
                    slot.changePercentText.color = lossColor;
                else
                    slot.changePercentText.color = neutralColor;
            }
        }
    }
}