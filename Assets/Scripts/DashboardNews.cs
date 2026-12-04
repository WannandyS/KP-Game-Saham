using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using TMPro;

public class DashboardNews : MonoBehaviour
{
    [Serializable]
    public class HighlightSlotUI
    {
        public GameObject slotRoot;
        public TMP_Text titleText;       // Text Judul
        public TMP_Text descriptionText; // Text Deskripsi
        public TMP_Text dayOrDateText;   // Text Hari (misal: Day 3)
        public TMP_Text metaText;        // Opsional: Text Emiten & Tanggal (misal: BBCA • 02 Jan 2025)
    }

    [Header("Datasets (Samakan persis dengan EduChronoNewsUI di Pusat Berita)")]
    [Tooltip("CSV harga referensi untuk memetakan tanggal ke DatasetDay (misal: BBCA.csv atau AADI.csv).")]
    public TextAsset priceCsvAsset;

    [Tooltip("Daftar CSV berita kronologis (Date,Company,Title,News) yang sama urutannya dengan Pusat Berita.")]
    public List<TextAsset> newsCsvAssets = new List<TextAsset>();

    [Header("3 Slot PanelHighlightBerita di Home (Dashboard)")]
    public HighlightSlotUI[] highlightSlots = new HighlightSlotUI[3];

    private class ChronoNewsEntry
    {
        public DateTime date;
        public string company;
        public string title;
        public string description;
        public int datasetDay;
        public int spoofedDay;
        public int sourceOrder;
    }

    private readonly Dictionary<string, int> dateToDatasetDay = new Dictionary<string, int>();
    private readonly List<ChronoNewsEntry> allParsedNews = new List<ChronoNewsEntry>();

    private int cachedStartDatasetDay = -1;
    private bool isSubscribedToDayManager = false;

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
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
        }
        isSubscribedToDayManager = false;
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

    public void ReloadAllData()
    {
        dateToDatasetDay.Clear();
        allParsedNews.Clear();

        if (priceCsvAsset == null)
        {
            Debug.LogWarning("[DashboardNews] Price Csv Asset belum diisi di Inspector! Pastikan sama dengan EduChronoNewsUI.");
        }

        if (newsCsvAssets == null || newsCsvAssets.Count == 0)
        {
            Debug.LogWarning("[DashboardNews] News Csv Assets belum diisi di Inspector! Pastikan sama dengan EduChronoNewsUI.");
        }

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

        // Urutan kronologis 100% identik dengan EduChronoNewsUI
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

        // Kumpulkan semua berita yang sudah muncul sampai hari aktif saat ini
        List<ChronoNewsEntry> unlockedNews = new List<ChronoNewsEntry>();
        foreach (var entry in allParsedNews)
        {
            if (entry.spoofedDay <= activeSpoofedDay)
            {
                unlockedNews.Add(entry);
            }
        }

        int slotCount = highlightSlots != null ? highlightSlots.Length : 0;

        for (int i = 0; i < slotCount; i++)
        {
            HighlightSlotUI slot = highlightSlots[i];
            if (slot == null) continue;

            // Ambil 3 berita PALING BARU dari ujung belakang list (index terakhir = berita terbaru)
            int latestIndex = unlockedNews.Count - 1 - i;
            bool hasItem = latestIndex >= 0;

            if (slot.slotRoot != null)
                slot.slotRoot.SetActive(hasItem);

            if (!hasItem) continue;

            ChronoNewsEntry item = unlockedNews[latestIndex];

            if (slot.titleText != null)
                slot.titleText.text = item.title;

            if (slot.descriptionText != null)
                slot.descriptionText.text = item.description;

            if (slot.dayOrDateText != null)
                slot.dayOrDateText.text = $"Day {item.spoofedDay}";

            if (slot.metaText != null)
                slot.metaText.text = $"{item.company} • {item.date:dd MMM yyyy}";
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