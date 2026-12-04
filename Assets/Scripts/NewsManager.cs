using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using TMPro;

[System.Serializable]
public class NewsItem
{
    public DateTime Date;
    public string Title;
    public string Ticker;
    public string Description;
    public int MappedDatasetDay = -1;
}

public class NewsManager : MonoBehaviour
{
    [Header("CSV Text Assets")]
    public TextAsset priceCsvAsset;

    [Tooltip("Masukkan semua file CSV dari folder 'STOCK NEWS CSV' dan 'NewsData.xlsx - INDEKS' ke array ini.")]
    public TextAsset[] allNewsCsvAssets;

    [Header("UI References")]
    public NewsRowUI[] newsRows = new NewsRowUI[4];
    public TextMeshProUGUI headerDateText;

    private List<NewsItem> allNewsList = new List<NewsItem>();
    private Dictionary<string, int> dateToDatasetDayMap = new Dictionary<string, int>();
    private Dictionary<int, string> datasetDayToDateMap = new Dictionary<int, string>();

    private List<NewsItem> activeAvailableNews = new List<NewsItem>();
    private int currentNewsPageIndex = 0;

    private void Start()
    {
        InitializeNewsData();
    }

    public void InitializeNewsData()
    {
        if (SelectedStockData.PriceCsvAsset != null)
        {
            priceCsvAsset = SelectedStockData.PriceCsvAsset;
        }

        if (priceCsvAsset == null)
        {
            priceCsvAsset = Resources.Load<TextAsset>("BBCA");
        }

        allNewsList.Clear();
        dateToDatasetDayMap.Clear();
        datasetDayToDateMap.Clear();

        ParsePriceDataset();
        ParseAllNewsDatasets();

        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
            DaySimulationManager.Instance.OnDayChanged += HandleDayChanged;
            HandleDayChanged(DaySimulationManager.Instance.currentDay);
        }
        else
        {
            HandleDayChanged(1);
        }
    }

    private void OnDestroy()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
        }
    }

    /// <summary>
    /// Dipanggil saat pemain mengganti saham di Dropdown agar daftar berita langsung ikut diperbarui.
    /// </summary>
    public void RefreshNewsForActiveStock()
    {
        int activeSpoofedDay = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.currentDay : 1;
        HandleDayChanged(activeSpoofedDay);
    }

    private void ParsePriceDataset()
    {
        if (priceCsvAsset == null) return;

        using (StringReader reader = new StringReader(priceCsvAsset.text))
        {
            string line;
            bool isHeader = true;
            int dayCounter = 1;

            while ((line = reader.ReadLine()) != null)
            {
                if (isHeader) { isHeader = false; continue; }

                string[] columns = line.Split(',');
                if (columns.Length > 0)
                {
                    string rawDate = columns[0].Trim().Trim('"');
                    string normalizedKey = rawDate;

                    if (TryParseFlexibleDate(rawDate, out DateTime parsedDt))
                    {
                        normalizedKey = parsedDt.ToString("yyyy-MM-dd");
                    }

                    if (!dateToDatasetDayMap.ContainsKey(normalizedKey))
                    {
                        dateToDatasetDayMap.Add(normalizedKey, dayCounter);
                        datasetDayToDateMap.Add(dayCounter, normalizedKey);
                    }
                    dayCounter++;
                }
            }
        }
    }

    private void ParseAllNewsDatasets()
    {
        if (allNewsCsvAssets == null || allNewsCsvAssets.Length == 0) return;

        foreach (TextAsset newsCsv in allNewsCsvAssets)
        {
            if (newsCsv != null)
            {
                ParseSingleNewsCSV(newsCsv.text);
            }
        }

        allNewsList.Sort((a, b) => b.Date.CompareTo(a.Date));
    }

    private void ParseSingleNewsCSV(string csvContent)
    {
        List<string[]> rows = ParseCsvWithQuotes(csvContent);
        bool isHeader = true;

        foreach (var columns in rows)
        {
            if (isHeader)
            {
                isHeader = false;
                continue;
            }

            if (columns.Length < 4) continue;

            string rawDateStr = columns[0].Trim();
            string ticker = columns[1].Trim();
            string title = columns[2].Trim().Replace("[]", "").Trim();
            string description = columns[3].Trim();

            if (TryParseFlexibleDate(rawDateStr, out DateTime parsedDate))
            {
                string keyDate = parsedDate.ToString("yyyy-MM-dd");

                NewsItem item = new NewsItem
                {
                    Date = parsedDate,
                    Title = title,
                    Ticker = ticker,
                    Description = description
                };

                if (dateToDatasetDayMap.TryGetValue(keyDate, out int mappedDay))
                {
                    item.MappedDatasetDay = mappedDay;
                }
                else
                {
                    item.MappedDatasetDay = FindNextTradingDay(parsedDate);
                }

                if (item.MappedDatasetDay != -1)
                {
                    allNewsList.Add(item);
                }
            }
        }
    }

    private int FindNextTradingDay(DateTime newsDate)
    {
        for (int i = 0; i < 30; i++)
        {
            string candidate = newsDate.AddDays(i).ToString("yyyy-MM-dd");
            if (dateToDatasetDayMap.TryGetValue(candidate, out int dayIndex))
            {
                return dayIndex;
            }
        }
        return -1;
    }

    private void HandleDayChanged(int spoofedDay)
    {
        int activeDatasetDay = DaySimulationManager.Instance != null
            ? DaySimulationManager.Instance.CurrentDatasetDay
            : spoofedDay;

        if (headerDateText != null)
        {
            headerDateText.text = $"Day {Mathf.Max(1, spoofedDay)}";
        }

        string activeTicker = SelectedStockData.StockTicker;

        // Tampilkan berita sampai CurrentDatasetDay aktif untuk ticker terpilih maupun pengumuman indeks LQ45
        activeAvailableNews = allNewsList.FindAll(n =>
            n.MappedDatasetDay <= activeDatasetDay &&
            (string.IsNullOrEmpty(activeTicker) ||
             n.Ticker.Equals(activeTicker, StringComparison.OrdinalIgnoreCase) ||
             n.Ticker.Equals("INDEKS", StringComparison.OrdinalIgnoreCase) ||
             n.Ticker.Equals("LQ45", StringComparison.OrdinalIgnoreCase))
        );

        currentNewsPageIndex = 0;
        RefreshNewsUI();
    }

    public void RefreshNewsUI()
    {
        for (int i = 0; i < newsRows.Length; i++)
        {
            if (newsRows[i] != null) newsRows[i].Clear();
        }

        int startIndex = currentNewsPageIndex * newsRows.Length;
        int startDatasetDay = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.startDatasetDay : 1;

        for (int i = 0; i < newsRows.Length; i++)
        {
            int newsIndex = startIndex + i;
            if (newsIndex < activeAvailableNews.Count && newsRows[i] != null)
            {
                var news = activeAvailableNews[newsIndex];
                int relativeDay = Mathf.Max(1, news.MappedDatasetDay - startDatasetDay + 1);
                string formattedDayOnly = $"Day {relativeDay}";

                newsRows[i].SetNews(news.Title, news.Description, formattedDayOnly);
            }
        }
    }

    public void PreviousNewsPage()
    {
        if (currentNewsPageIndex > 0)
        {
            currentNewsPageIndex--;
            RefreshNewsUI();
        }
    }

    public void NextNewsPage()
    {
        if ((currentNewsPageIndex + 1) * newsRows.Length < activeAvailableNews.Count)
        {
            currentNewsPageIndex++;
            RefreshNewsUI();
        }
    }

    private bool TryParseFlexibleDate(string rawDate, out DateTime parsedDate)
    {
        string clean = rawDate.Trim();
        string[] formats = new string[]
        {
            "M/d/yyyy", "d/M/yyyy", "MM/dd/yyyy", "dd/MM/yyyy",
            "M/d/yyyy HH:mm:ss", "d/M/yyyy HH:mm:ss",
            "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "d MMM yyyy"
        };

        if (DateTime.TryParseExact(clean, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsedDate))
        {
            return true;
        }

        return DateTime.TryParse(clean, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsedDate);
    }

    private List<string[]> ParseCsvWithQuotes(string csvText)
    {
        List<string[]> rows = new List<string[]>();
        List<string> currentFields = new List<string>();
        string currentField = "";
        bool inQuotes = false;

        for (int i = 0; i < csvText.Length; i++)
        {
            char c = csvText[i];

            if (c == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (c == ',' && !inQuotes)
            {
                currentFields.Add(currentField);
                currentField = "";
            }
            else if ((c == '\n' || c == '\r') && !inQuotes)
            {
                if (c == '\r' && i + 1 < csvText.Length && csvText[i + 1] == '\n')
                {
                    i++;
                }
                currentFields.Add(currentField);
                if (currentFields.Count > 1 || !string.IsNullOrWhiteSpace(currentFields[0]))
                {
                    rows.Add(currentFields.ToArray());
                }
                currentFields = new List<string>();
                currentField = "";
            }
            else
            {
                currentField += c;
            }
        }

        if (!string.IsNullOrEmpty(currentField) || currentFields.Count > 0)
        {
            currentFields.Add(currentField);
            rows.Add(currentFields.ToArray());
        }

        return rows;
    }
}