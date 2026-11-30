using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

public class LQ45IndexManager : MonoBehaviour
{
    public static LQ45IndexManager Instance { get; private set; }

    [Serializable]
    public class IndexChangeEvent
    {
        public DateTime effectiveDate;
        public int mappedDatasetDay;
        public string ticker;
        public bool isAddition; // true = Added to LQ45, false = Removed from LQ45
        public string title;
        public string description;
    }

    [Header("CSV References (Optional if placed in Assets/Resources)")]
    public TextAsset indexScheduleCsv;
    public TextAsset referencePriceCsv;

    private readonly Dictionary<string, int> dateToDatasetDay = new Dictionary<string, int>();
    private readonly Dictionary<int, DateTime> datasetDayToDate = new Dictionary<int, DateTime>();
    private readonly List<IndexChangeEvent> indexEvents = new List<IndexChangeEvent>();
    private readonly HashSet<string> trackedIndexTickers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> IgnoredUppercaseWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "YANG", "DARI", "PADA", "DAN", "ATAU", "UNTUK", "OLEH", "AKAN", "BISA", "JUGA",
        "HARI", "BULAN", "TAHUN", "BURSA", "RESMI", "SECARA", "DALAM", "TIDAK", "BAHW",
        "BAHWA", "SAHAM", "EMITEN", "INDEKS", "LQ45", "EVALUASI", "PENGUMUMAN", "PERIODE"
    };

    public event Action OnIndexConstituentsUpdated;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance == null)
        {
            LQ45IndexManager existing = FindAnyObjectByType<LQ45IndexManager>();
            if (existing == null)
            {
                GameObject go = new GameObject("LQ45IndexManager (Auto)");
                go.AddComponent<LQ45IndexManager>();
            }
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        AutoLoadCsvFromResourcesIfNeeded();
        InitializeIndexSchedule();
    }

    private void Start()
    {
        SubscribeToDaySimulation();
        LogCurrentCalendarDate(GetCurrentActiveDatasetDay());
        OnIndexConstituentsUpdated?.Invoke();
    }

    private void OnEnable()
    {
        SubscribeToDaySimulation();
    }

    private void OnDisable()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
        }
    }

    private void AutoLoadCsvFromResourcesIfNeeded()
    {
        TextAsset[] allAssets = null;

        if (indexScheduleCsv == null)
        {
            allAssets = Resources.LoadAll<TextAsset>("");
            foreach (TextAsset asset in allAssets)
            {
                if (asset != null && asset.name.IndexOf("INDEKS", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    indexScheduleCsv = asset;
                    break;
                }
            }
        }

        if (referencePriceCsv == null)
        {
            // Prefer BBCA or any valid stock price CSV (must have "Close" header and NOT be INDEKS)
            TextAsset candidate = Resources.Load<TextAsset>("BBCA");
            if (IsValidPriceCsv(candidate))
            {
                referencePriceCsv = candidate;
            }
            else
            {
                if (allAssets == null) allAssets = Resources.LoadAll<TextAsset>("");
                foreach (TextAsset asset in allAssets)
                {
                    if (IsValidPriceCsv(asset))
                    {
                        referencePriceCsv = asset;
                        break;
                    }
                }
            }
        }
    }

    private bool IsValidPriceCsv(TextAsset asset)
    {
        if (asset == null) return false;
        if (asset.name.IndexOf("INDEKS", StringComparison.OrdinalIgnoreCase) >= 0) return false;

        using (StringReader reader = new StringReader(asset.text))
        {
            string header = reader.ReadLine();
            if (string.IsNullOrEmpty(header)) return false;
            return header.IndexOf("Date", StringComparison.OrdinalIgnoreCase) >= 0 &&
                   header.IndexOf("Close", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    private void SubscribeToDaySimulation()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
            DaySimulationManager.Instance.OnDayChanged += HandleDayChanged;
        }
    }

    private void HandleDayChanged(int spoofedDay)
    {
        LogCurrentCalendarDate(GetCurrentActiveDatasetDay());
        OnIndexConstituentsUpdated?.Invoke();
    }

    private void LogCurrentCalendarDate(int datasetDay)
    {
        if (datasetDayToDate.TryGetValue(datasetDay, out DateTime dt))
        {
            Debug.Log($"[LQ45IndexManager] DatasetDay {datasetDay} = {dt:yyyy-MM-dd}");
        }
    }

    public string CleanTicker(string rawTicker)
    {
        if (string.IsNullOrWhiteSpace(rawTicker)) return "";
        string clean = rawTicker.Trim();
        clean = Regex.Replace(clean, @"(?i)(\.csv|_csv)$", "");
        clean = Regex.Replace(clean, @"\s+", "");
        return clean.ToUpperInvariant();
    }

    public void InitializeIndexSchedule()
    {
        AutoLoadCsvFromResourcesIfNeeded();

        dateToDatasetDay.Clear();
        datasetDayToDate.Clear();
        indexEvents.Clear();
        trackedIndexTickers.Clear();

        ParseReferenceDates();
        ParseIndexScheduleCsv();
    }

    private void ParseReferenceDates()
    {
        if (referencePriceCsv == null)
        {
            Debug.LogError("[LQ45IndexManager] No valid stock price CSV (e.g., BBCA.csv) found in Assets/Resources!");
            return;
        }

        List<DateTime> parsedDates = new List<DateTime>();

        using (StringReader reader = new StringReader(referencePriceCsv.text))
        {
            string line;
            bool isHeader = true;

            while ((line = reader.ReadLine()) != null)
            {
                if (isHeader)
                {
                    isHeader = false;
                    continue;
                }

                string[] cols = line.Split(',');
                if (cols.Length == 0) continue;

                string rawDate = cols[0].Trim().Trim('"');
                if (TryParseFlexibleDate(rawDate, out DateTime parsedDate))
                {
                    if (!parsedDates.Contains(parsedDate.Date))
                    {
                        parsedDates.Add(parsedDate.Date);
                    }
                }
            }
        }

        // Preserve exact row order of the CSV (1-based datasetDay)
        for (int i = 0; i < parsedDates.Count; i++)
        {
            int dayIndex = i + 1;
            DateTime dt = parsedDates[i];
            string key = dt.ToString("yyyy-MM-dd");
            dateToDatasetDay[key] = dayIndex;
            datasetDayToDate[dayIndex] = dt;
        }
    }

    private void ParseIndexScheduleCsv()
    {
        if (indexScheduleCsv == null)
        {
            Debug.LogError("[LQ45IndexManager] indexScheduleCsv not found! Copy 'NewsData.xlsx - INDEKS.csv' into Assets/Resources.");
            return;
        }

        List<string[]> rows = ParseCsvWithQuotes(indexScheduleCsv.text);
        bool isHeader = true;

        foreach (string[] cols in rows)
        {
            if (isHeader)
            {
                isHeader = false;
                continue;
            }

            if (cols.Length < 4) continue;

            string rawDate = cols[0].Trim();
            string colCompany = CleanTicker(cols[1]);
            string title = cols[2].Trim();
            string description = cols[3].Trim();

            if (!TryParseFlexibleDate(rawDate, out DateTime effectiveDate)) continue;
            int mappedDay = ResolveDatasetDay(effectiveDate);

            if (!string.IsNullOrEmpty(colCompany) && colCompany != "INDEKS" && colCompany != "LQ45")
            {
                bool isAdd = !description.ToLowerInvariant().Contains("keluar");
                RegisterEvent(effectiveDate, mappedDay, colCompany, isAdd, title, description);
                continue;
            }

            ExtractEventsFromSentence(effectiveDate, mappedDay, title, description);
        }

        indexEvents.Sort((a, b) => a.effectiveDate.CompareTo(b.effectiveDate));

        if (datasetDayToDate.Count > 0)
        {
            Debug.Log($"[LQ45IndexManager] Ready ({referencePriceCsv.name}): Day 1 = {datasetDayToDate[1]:yyyy-MM-dd}, Last Day {datasetDayToDate.Count} = {datasetDayToDate[datasetDayToDate.Count]:yyyy-MM-dd}. Events: {indexEvents.Count}, Tracked Tickers: {trackedIndexTickers.Count}");
        }
    }

    private void ExtractEventsFromSentence(DateTime effectiveDate, int mappedDay, string title, string description)
    {
        string lower = description.ToLowerInvariant();
        if (lower.Contains("tidak mengalami perubahan"))
        {
            return;
        }

        string removedPart = "";
        string addedPart = "";

        int idxMemasukkan = lower.IndexOf("memasukkan");
        int idxMasuk = lower.IndexOf(" masuk");
        int splitIdx = idxMemasukkan != -1 ? idxMemasukkan : idxMasuk;

        if (splitIdx != -1)
        {
            removedPart = description.Substring(0, splitIdx);
            addedPart = description.Substring(splitIdx);
        }
        else if (lower.Contains("keluar"))
        {
            removedPart = description;
        }
        else
        {
            addedPart = description;
        }

        foreach (string ticker in ExtractTickersFromText(removedPart))
        {
            RegisterEvent(effectiveDate, mappedDay, ticker, false, title, description);
        }

        foreach (string ticker in ExtractTickersFromText(addedPart))
        {
            RegisterEvent(effectiveDate, mappedDay, ticker, true, title, description);
        }
    }

    private List<string> ExtractTickersFromText(string textFragment)
    {
        List<string> foundTickers = new List<string>();
        if (string.IsNullOrWhiteSpace(textFragment)) return foundTickers;

        MatchCollection matches = Regex.Matches(textFragment, @"\b[A-Z]{4}\b");
        foreach (Match m in matches)
        {
            string candidate = m.Value.ToUpperInvariant();
            if (!IgnoredUppercaseWords.Contains(candidate) && !foundTickers.Contains(candidate))
            {
                foundTickers.Add(candidate);
            }
        }

        return foundTickers;
    }

    private void RegisterEvent(DateTime effectiveDate, int mappedDay, string ticker, bool isAddition, string title, string description)
    {
        trackedIndexTickers.Add(ticker);
        indexEvents.Add(new IndexChangeEvent
        {
            effectiveDate = effectiveDate,
            mappedDatasetDay = mappedDay,
            ticker = ticker,
            isAddition = isAddition,
            title = title,
            description = description
        });
    }

    private int ResolveDatasetDay(DateTime targetDate)
    {
        if (dateToDatasetDay.Count == 0) return -1;

        for (int offset = 0; offset <= 30; offset++)
        {
            string key = targetDate.AddDays(offset).ToString("yyyy-MM-dd");
            if (dateToDatasetDay.TryGetValue(key, out int dayIdx))
            {
                return dayIdx;
            }
        }
        return -1;
    }

    private int GetCurrentActiveDatasetDay()
    {
        if (DaySimulationManager.Instance != null)
        {
            return DaySimulationManager.Instance.CurrentDatasetDay;
        }
        DaySimulationManager found = FindAnyObjectByType<DaySimulationManager>();
        return found != null ? found.CurrentDatasetDay : 1;
    }

    public bool IsStockInLQ45(string rawTicker)
    {
        return IsStockInLQ45OnDatasetDay(rawTicker, GetCurrentActiveDatasetDay());
    }

    public bool IsStockInLQ45OnDatasetDay(string rawTicker, int datasetDay)
    {
        if (indexEvents.Count == 0)
        {
            InitializeIndexSchedule();
        }

        string ticker = CleanTicker(rawTicker);
        if (string.IsNullOrEmpty(ticker)) return false;

        if (!trackedIndexTickers.Contains(ticker))
        {
            return true;
        }

        List<IndexChangeEvent> tickerHistory = indexEvents.FindAll(e => e.ticker == ticker);
        if (tickerHistory.Count == 0) return true;

        // Initial state BEFORE the earliest scheduled change:
        // If first event is ADDITION (isAddition == true), stock was NOT in LQ45 before that date (false).
        // If first event is REMOVAL (isAddition == false), stock WAS in LQ45 before that date (true).
        bool isCurrentlyActive = !tickerHistory[0].isAddition;

        bool hasReferenceCalendar = datasetDayToDate.TryGetValue(datasetDay, out DateTime currentDate);

        foreach (var ev in tickerHistory)
        {
            bool eventReached;
            if (hasReferenceCalendar)
            {
                eventReached = currentDate.Date >= ev.effectiveDate.Date;
            }
            else if (ev.mappedDatasetDay > 0)
            {
                eventReached = datasetDay >= ev.mappedDatasetDay;
            }
            else
            {
                eventReached = false;
            }

            if (eventReached)
            {
                isCurrentlyActive = ev.isAddition;
            }
            else
            {
                break;
            }
        }

        return isCurrentlyActive;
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
        List<string> fields = new List<string>();
        string current = "";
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
                fields.Add(current);
                current = "";
            }
            else if ((c == '\n' || c == '\r') && !inQuotes)
            {
                if (c == '\r' && i + 1 < csvText.Length && csvText[i + 1] == '\n') i++;
                fields.Add(current);
                if (fields.Count > 1 || !string.IsNullOrWhiteSpace(fields[0]))
                {
                    rows.Add(fields.ToArray());
                }
                fields = new List<string>();
                current = "";
            }
            else
            {
                current += c;
            }
        }

        if (!string.IsNullOrEmpty(current) || fields.Count > 0)
        {
            fields.Add(current);
            rows.Add(fields.ToArray());
        }

        return rows;
    }
}