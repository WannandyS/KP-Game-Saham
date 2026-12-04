using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class EduChronoNewsUI : MonoBehaviour
{
    [Serializable]
    public class ChronoNewsEntry
    {
        public DateTime date;
        public string company;
        public string title;
        public string description;
        public int datasetDay;
        public int spoofedDay;
        public int sourceOrder;
    }

    [Serializable]
    public class NewsPanelSlot
    {
        [Tooltip("Root panel/template GameObject for this news slot.")]
        public GameObject panelRoot;

        [Tooltip("Optional label showing the spoofed day this news appeared (e.g., 'Day 1').")]
        public TMP_Text spoofedDayText;

        [Tooltip("Optional label showing ticker/company and/or date (e.g., 'INCO • 02 Jan 2025').")]
        public TMP_Text metaText;

        [Tooltip("Title TMP_Text (attach GlossaryDiscoverableText for auto-linking & discovery).")]
        public TMP_Text titleText;

        [Tooltip("Description TMP_Text (attach GlossaryDiscoverableText for auto-linking & discovery).")]
        public TMP_Text descriptionText;
    }

    [Header("Datasets")]
    [Tooltip("Price CSV used to map dates to dataset trading days (e.g., AADI.csv or indeks.csv).")]
    public TextAsset priceCsvAsset;

    [Tooltip("Formatted chronological news CSVs (Date,Company,Title,News).")]
    public List<TextAsset> newsCsvAssets = new List<TextAsset>();

    [Header("Header & Pagination UI")]
    public TMP_Text headerSpoofedDayText;
    public TMP_Text pageIndicatorText;
    public Button previousPageButton;
    public Button nextPageButton;

    [Header("4 News Panel Templates Per Page")]
    public NewsPanelSlot[] newsPanels = new NewsPanelSlot[4];

    private const int ITEMS_PER_PAGE = 4;

    private readonly Dictionary<string, int> dateToDatasetDay = new Dictionary<string, int>();
    private readonly List<ChronoNewsEntry> allParsedNews = new List<ChronoNewsEntry>();
    private readonly List<ChronoNewsEntry> availableNewsForCurrentDay = new List<ChronoNewsEntry>();

    private int currentPageIndex = 0;
    private int cachedStartDatasetDay = -1;
    private bool isSubscribedToDayManager = false;

    private void Awake()
    {
        if (previousPageButton != null)
        {
            previousPageButton.onClick.RemoveListener(PreviousPage);
            previousPageButton.onClick.AddListener(PreviousPage);
        }

        if (nextPageButton != null)
        {
            nextPageButton.onClick.RemoveListener(NextPage);
            nextPageButton.onClick.AddListener(NextPage);
        }
    }

    private void OnEnable()
    {
        TrySubscribeAndSync();
    }

    private void Start()
    {
        TrySubscribeAndSync();
    }

    private void Update()
    {
        if (!isSubscribedToDayManager && DaySimulationManager.Instance != null)
        {
            TrySubscribeAndSync();
        }
    }

    private void OnDisable()
    {
        UnsubscribeFromDayManager();
    }

    private void TrySubscribeAndSync()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
            DaySimulationManager.Instance.OnDayChanged += HandleDayChanged;
            isSubscribedToDayManager = true;

            int currentStartDay = Mathf.Max(1, DaySimulationManager.Instance.startDatasetDay);
            if (allParsedNews.Count == 0 || cachedStartDatasetDay != currentStartDay)
            {
                ReloadAllData();
            }

            HandleDayChanged(DaySimulationManager.Instance.currentDay);
        }
        else
        {
            if (allParsedNews.Count == 0)
            {
                ReloadAllData();
            }
            HandleDayChanged(1);
        }
    }

    private void UnsubscribeFromDayManager()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
        }
        isSubscribedToDayManager = false;
    }

    public void ReloadAllData()
    {
        dateToDatasetDay.Clear();
        allParsedNews.Clear();

        BuildDateToDatasetDayMap();
        ParseNewsFiles();
    }

    private void BuildDateToDatasetDayMap()
    {
        if (priceCsvAsset == null || string.IsNullOrWhiteSpace(priceCsvAsset.text)) return;

        using (var reader = new StringReader(priceCsvAsset.text))
        {
            string line;
            bool isFirstLine = true;
            int dayCounter = 1;

            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (isFirstLine)
                {
                    isFirstLine = false;
                    string firstCol = CleanCell(line.Split(',')[0]);
                    if (firstCol.Equals("Date", StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                string[] cols = line.Split(',');
                if (cols.Length > 0)
                {
                    string cleanDate = CleanCell(cols[0]);
                    if (DateTime.TryParse(cleanDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
                    {
                        string isoKey = dt.ToString("yyyy-MM-dd");
                        if (!dateToDatasetDay.ContainsKey(isoKey))
                        {
                            dateToDatasetDay.Add(isoKey, dayCounter);
                        }
                    }
                    dayCounter++;
                }
            }
        }
    }

    private void ParseNewsFiles()
    {
        if (newsCsvAssets == null) return;

        int startDatasetDay = DaySimulationManager.Instance != null
            ? Mathf.Max(1, DaySimulationManager.Instance.startDatasetDay)
            : 1;

        cachedStartDatasetDay = startDatasetDay;
        int orderCounter = 0;

        foreach (TextAsset csv in newsCsvAssets)
        {
            if (csv == null || string.IsNullOrWhiteSpace(csv.text)) continue;

            List<string[]> rows = ParseCsvRows(csv.text);
            for (int i = 0; i < rows.Count; i++)
            {
                string[] cols = rows[i];
                if (cols.Length < 4) continue;

                string col0 = CleanCell(cols[0]);
                if (i == 0 && col0.Equals("Date", StringComparison.OrdinalIgnoreCase)) continue;

                if (!TryParseNewsDate(col0, out DateTime parsedDate)) continue;

                int mappedDatasetDay = ResolveDatasetDay(parsedDate);
                if (mappedDatasetDay <= 0) continue;

                if (mappedDatasetDay < startDatasetDay) continue;

                int spoofedDay = (mappedDatasetDay - startDatasetDay) + 1;

                allParsedNews.Add(new ChronoNewsEntry
                {
                    date = parsedDate,
                    company = CleanCell(cols[1]),
                    title = CleanCell(cols[2]).Replace("[]", "").Trim(),
                    description = CleanCell(cols[3]),
                    datasetDay = mappedDatasetDay,
                    spoofedDay = spoofedDay,
                    sourceOrder = orderCounter++
                });
            }
        }

        // Chronological order: earliest spoofed day first, deterministic tie-breaker
        allParsedNews.Sort((a, b) =>
        {
            int dayCmp = a.spoofedDay.CompareTo(b.spoofedDay);
            if (dayCmp != 0) return dayCmp;

            int dateCmp = a.date.CompareTo(b.date);
            if (dateCmp != 0) return dateCmp;

            return a.sourceOrder.CompareTo(b.sourceOrder);
        });
    }

    private int ResolveDatasetDay(DateTime newsDate)
    {
        if (dateToDatasetDay.Count == 0) return -1;

        for (int offset = 0; offset <= 30; offset++)
        {
            string key = newsDate.AddDays(offset).ToString("yyyy-MM-dd");
            if (dateToDatasetDay.TryGetValue(key, out int dayIdx))
            {
                return dayIdx;
            }
        }

        return -1;
    }

    private void HandleDayChanged(int spoofedDay)
    {
        if (DaySimulationManager.Instance != null)
        {
            int currentStartDay = Mathf.Max(1, DaySimulationManager.Instance.startDatasetDay);
            if (cachedStartDatasetDay != currentStartDay)
            {
                ReloadAllData();
            }
        }

        int activeSpoofedDay = Mathf.Max(1, spoofedDay);
        int maxDays = DaySimulationManager.Instance != null ? DaySimulationManager.Instance.maxTradingDays : 50;

        if (headerSpoofedDayText != null)
        {
            headerSpoofedDayText.text = $"Day {activeSpoofedDay} / {maxDays}";
        }

        availableNewsForCurrentDay.Clear();
        foreach (var entry in allParsedNews)
        {
            if (entry.spoofedDay <= activeSpoofedDay)
            {
                availableNewsForCurrentDay.Add(entry);
            }
        }

        int totalPages = GetTotalPages();
        currentPageIndex = totalPages > 0 ? totalPages - 1 : 0;

        DisplayCurrentPage();
    }

    private int GetTotalPages()
    {
        if (availableNewsForCurrentDay.Count == 0) return 0;
        return Mathf.CeilToInt(availableNewsForCurrentDay.Count / (float)ITEMS_PER_PAGE);
    }

    public void PreviousPage()
    {
        if (currentPageIndex > 0)
        {
            currentPageIndex--;
            DisplayCurrentPage();
        }
    }

    public void NextPage()
    {
        int totalPages = GetTotalPages();
        if (currentPageIndex + 1 < totalPages)
        {
            currentPageIndex++;
            DisplayCurrentPage();
        }
    }

    private void DisplayCurrentPage()
    {
        int totalPages = GetTotalPages();
        currentPageIndex = totalPages > 0 ? Mathf.Clamp(currentPageIndex, 0, totalPages - 1) : 0;

        if (previousPageButton != null)
            previousPageButton.interactable = totalPages > 0 && currentPageIndex > 0;

        if (nextPageButton != null)
            nextPageButton.interactable = totalPages > 0 && currentPageIndex < totalPages - 1;

        if (pageIndicatorText != null)
            pageIndicatorText.text = totalPages > 0 ? $"Page {currentPageIndex + 1} / {totalPages}" : "Page 0 / 0";

        int slotCount = newsPanels != null ? newsPanels.Length : 0;
        int startIndex = currentPageIndex * ITEMS_PER_PAGE;

        for (int i = 0; i < slotCount; i++)
        {
            NewsPanelSlot slot = newsPanels[i];
            if (slot == null) continue;

            int itemIndex = startIndex + i;
            bool hasItem = i < ITEMS_PER_PAGE && itemIndex < availableNewsForCurrentDay.Count;

            if (slot.panelRoot != null)
                slot.panelRoot.SetActive(hasItem);

            if (!hasItem) continue;

            ChronoNewsEntry item = availableNewsForCurrentDay[itemIndex];

            if (slot.spoofedDayText != null)
                slot.spoofedDayText.text = $"Day {item.spoofedDay}";

            if (slot.metaText != null)
                slot.metaText.text = $"{item.company} • {item.date:dd MMM yyyy}";

            if (slot.titleText != null)
            {
                slot.titleText.text = item.title;
                TriggerGlossaryFormatting(slot.titleText);
            }

            if (slot.descriptionText != null)
            {
                slot.descriptionText.text = item.description;
                TriggerGlossaryFormatting(slot.descriptionText);
            }
        }
    }

    private void TriggerGlossaryFormatting(TMP_Text target)
    {
        if (target == null) return;
        GlossaryDiscoverableText discoverable = target.GetComponent<GlossaryDiscoverableText>();
        if (discoverable != null)
        {
            discoverable.FormatCurrentText();
        }
    }

    private static string CleanCell(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        return Regex.Replace(raw.Trim().Trim('"'), @"\s+", " ").Trim();
    }

    private static bool TryParseNewsDate(string rawDate, out DateTime parsed)
    {
        string[] formats =
        {
            "M/d/yyyy", "d/M/yyyy", "MM/dd/yyyy", "dd/MM/yyyy",
            "d MMM yyyy HH:mm:ss", "d MMM yyyy", "yyyy-MM-dd"
        };

        return DateTime.TryParseExact(
            rawDate,
            formats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out parsed
        ) || DateTime.TryParse(rawDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed);
    }

    private static List<string[]> ParseCsvRows(string csvText)
    {
        var rows = new List<string[]>();
        var currentRow = new List<string>();
        var field = new System.Text.StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < csvText.Length; i++)
        {
            char c = csvText[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < csvText.Length && csvText[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                currentRow.Add(field.ToString());
                field.Clear();
            }
            else if ((c == '\r' || c == '\n') && !inQuotes)
            {
                if (c == '\r' && i + 1 < csvText.Length && csvText[i + 1] == '\n') i++;
                currentRow.Add(field.ToString());
                field.Clear();
                if (currentRow.Count > 1 || !string.IsNullOrWhiteSpace(currentRow[0]))
                {
                    rows.Add(currentRow.ToArray());
                }
                currentRow.Clear();
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(field.ToString());
            rows.Add(currentRow.ToArray());
        }

        return rows;
    }
}