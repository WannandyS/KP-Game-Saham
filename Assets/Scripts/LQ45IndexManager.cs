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
        public bool isAddition; // true = Masuk LQ45, false = Keluar LQ45
        public string title;
        public string description;
    }

    public class EvaluationSummary
    {
        public DateTime effectiveDate;
        public int effectiveDatasetDay;
        public int daysRemaining; // 5 = H-5 sebelum evaluasi, 0 = Hari H evaluasi
        public List<string> removedTickers = new List<string>();
        public List<string> addedTickers = new List<string>();
    }

    [Header("CSV References (Optional if placed in Assets/Resources)")]
    public TextAsset indexScheduleCsv;
    public TextAsset referencePriceCsv;

    private readonly Dictionary<string, int> dateToDatasetDay = new Dictionary<string, int>();
    private readonly Dictionary<int, DateTime> datasetDayToDate = new Dictionary<int, DateTime>();
    private readonly List<IndexChangeEvent> indexEvents = new List<IndexChangeEvent>();
    private readonly HashSet<string> trackedIndexTickers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public event Action OnIndexConstituentsUpdated;
    public event Action<string, int, float> OnStockAutoLiquidatedFromIndex;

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
        int currentDatasetDay = GetCurrentActiveDatasetDay();
        LogCurrentCalendarDate(currentDatasetDay);
        ForceSellRemovedStocksOnEvaluationDay(currentDatasetDay);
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
        if (referencePriceCsv == null)
        {
            TextAsset candidate = Resources.Load<TextAsset>("BBCA");
            if (IsValidPriceCsv(candidate))
            {
                referencePriceCsv = candidate;
            }
            else
            {
                TextAsset[] allAssets = Resources.LoadAll<TextAsset>("");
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
        int currentDatasetDay = GetCurrentActiveDatasetDay();
        LogCurrentCalendarDate(currentDatasetDay);

        // Jual paksa seluruh saham yang dimiliki jika hari ini adalah hari evaluasi dan saham tersebut keluar dari indeks LQ45
        ForceSellRemovedStocksOnEvaluationDay(currentDatasetDay);

        OnIndexConstituentsUpdated?.Invoke();
    }

    /// <summary>
    /// Mengecek apakah hari ini terjadi evaluasi masuk/keluar indeks (daysRemaining == 0),
    /// lalu otomatis menjual seluruh kepemilikan saham yang keluar dari indeks.
    /// </summary>
    public void ForceSellRemovedStocksOnEvaluationDay(int currentDatasetDay)
    {
        if (PortfolioManager.Instance == null) return;

        if (TryGetEvaluationReminder(currentDatasetDay, out EvaluationSummary summary) && summary.daysRemaining == 0)
        {
            int spoofedDay = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.currentDay : currentDatasetDay;
            string evalDateStr = datasetDayToDate.TryGetValue(currentDatasetDay, out DateTime dt)
                ? $"{dt:yyyy-MM-dd} (Keluar Indeks)"
                : $"Day {spoofedDay} (Keluar Indeks)";

            foreach (string rawTicker in summary.removedTickers)
            {
                string ticker = CleanTicker(rawTicker);
                if (string.IsNullOrEmpty(ticker)) continue;

                int ownedLots = PortfolioManager.Instance.GetOwnedLots(ticker);
                if (ownedLots <= 0) continue;

                float sellPrice = PortfolioManager.Instance.GetClosePriceOnDatasetDay(ticker, currentDatasetDay);
                if (sellPrice <= 0f)
                {
                    var holdings = PortfolioManager.Instance.GetAllHoldings();
                    if (holdings.TryGetValue(ticker, out var pos) && pos.AverageBuyPrice > 0f)
                    {
                        sellPrice = pos.AverageBuyPrice;
                    }
                }

                if (sellPrice > 0f)
                {
                    bool sold = PortfolioManager.Instance.ExecuteSell(ticker, evalDateStr, spoofedDay, ownedLots, sellPrice);
                    if (sold)
                    {
                        Debug.Log($"[LQ45IndexManager] Auto-Sell {ownedLots} lot {ticker} @ Rp {sellPrice:N0} karena keluar dari indeks LQ45 pada {evalDateStr}.");
                        OnStockAutoLiquidatedFromIndex?.Invoke(ticker, ownedLots, sellPrice);
                    }
                }
            }
        }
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
        clean = Regex.Replace(clean, @"(?i)(\.jk|\.csv|_csv)$", "");
        clean = Regex.Replace(clean, @"\s+", "");
        Match m = Regex.Match(clean.ToUpperInvariant(), @"^[A-Z]{4}");
        return m.Success ? m.Value : clean.ToUpperInvariant();
    }

    public void InitializeIndexSchedule()
    {
        AutoLoadCsvFromResourcesIfNeeded();

        dateToDatasetDay.Clear();
        datasetDayToDate.Clear();
        indexEvents.Clear();
        trackedIndexTickers.Clear();

        ParseReferenceDates();
        RegisterBuiltInSchedule();
    }

    private void RegisterBuiltInSchedule()
    {
        // 1/22/2025: Keluar BUKA, INTP, MTEL | Masuk CTRA, JPFA, MAPA
        DateTime jan22 = new DateTime(2025, 1, 22);
        int jan22Day = ResolveDatasetDay(jan22);
        string jan22Desc = "Bursa Secara resmi mengeluarkan BUKA, INTP, dan MTEL dari perhitungan indeks dan memasukkan CTRA, JPFA dan MAPA sebagai penggantinya";
        foreach (string t in new[] { "BUKA", "INTP", "MTEL" })
            RegisterEvent(jan22, jan22Day, t, false, "Evaluasi Indeks", jan22Desc);
        foreach (string t in new[] { "CTRA", "JPFA", "MAPA" })
            RegisterEvent(jan22, jan22Day, t, true, "Evaluasi Indeks", jan22Desc);

        // 7/25/2025: Keluar ESSA, SIDO | Masuk AADI, SCMA
        DateTime jul25 = new DateTime(2025, 7, 25);
        int jul25Day = ResolveDatasetDay(jul25);
        string jul25Desc = "Bursa mengumumkan evaluasi indeks dan indeks mengalami perubahan dimana ESSA dan SIDO keluar dari perhitungan indeks dan AADI dan SCMA masuk ke perhitungan indeks";
        foreach (string t in new[] { "ESSA", "SIDO" })
            RegisterEvent(jul25, jul25Day, t, false, "Evaluasi Indeks", jul25Desc);
        foreach (string t in new[] { "AADI", "SCMA" })
            RegisterEvent(jul25, jul25Day, t, true, "Evaluasi Indeks", jul25Desc);

        // 10/27/2025: Keluar ARTO, BRIS, JSMR, MAPA, SMRA | Masuk BUMI, DSSA, EMTK, HEAL, NCKL
        DateTime oct27 = new DateTime(2025, 10, 27);
        int oct27Day = ResolveDatasetDay(oct27);
        string oct27Desc = "Bursa Secara resmi mengeluarkan ARTO, BRIS, JSMR, MAPA dan SMRA dari perhitungan indeks dan memasukkan BUMI, DSSA, EMTK, HEAL dan NCKL";
        foreach (string t in new[] { "ARTO", "BRIS", "JSMR", "MAPA", "SMRA" })
            RegisterEvent(oct27, oct27Day, t, false, "Evaluasi Indeks", oct27Desc);
        foreach (string t in new[] { "BUMI", "DSSA", "EMTK", "HEAL", "NCKL" })
            RegisterEvent(oct27, oct27Day, t, true, "Evaluasi Indeks", oct27Desc);

        indexEvents.Sort((a, b) => a.effectiveDate.CompareTo(b.effectiveDate));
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

        for (int i = 0; i < parsedDates.Count; i++)
        {
            int dayIndex = i + 1;
            DateTime dt = parsedDates[i];
            string key = dt.ToString("yyyy-MM-dd");
            dateToDatasetDay[key] = dayIndex;
            datasetDayToDate[dayIndex] = dt;
        }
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

    /// <summary>
    /// Mengecek apakah hari simulasi saat ini bertepatan dengan H-5 (daysRemaining == 5) atau Hari H (daysRemaining == 0) evaluasi indeks LQ45.
    /// </summary>
    public bool TryGetEvaluationReminder(int currentDatasetDay, out EvaluationSummary summary)
    {
        summary = null;
        if (indexEvents.Count == 0)
        {
            InitializeIndexSchedule();
        }

        List<DateTime> uniqueEvalDates = new List<DateTime>();
        foreach (var ev in indexEvents)
        {
            if (!uniqueEvalDates.Contains(ev.effectiveDate.Date))
            {
                uniqueEvalDates.Add(ev.effectiveDate.Date);
            }
        }

        foreach (DateTime evalDate in uniqueEvalDates)
        {
            int targetDatasetDay = ResolveDatasetDay(evalDate);
            if (targetDatasetDay <= 0) continue;

            int diffDays = targetDatasetDay - currentDatasetDay;

            if (diffDays == 5 || diffDays == 0)
            {
                summary = new EvaluationSummary
                {
                    effectiveDate = evalDate,
                    effectiveDatasetDay = targetDatasetDay,
                    daysRemaining = diffDays
                };

                foreach (var ev in indexEvents)
                {
                    if (ev.effectiveDate.Date != evalDate.Date) continue;

                    if (ev.isAddition)
                    {
                        if (!summary.addedTickers.Contains(ev.ticker))
                            summary.addedTickers.Add(ev.ticker);
                    }
                    else
                    {
                        if (!summary.removedTickers.Contains(ev.ticker))
                            summary.removedTickers.Add(ev.ticker);
                    }
                }

                return summary.removedTickers.Count > 0 || summary.addedTickers.Count > 0;
            }
        }

        return false;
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
}