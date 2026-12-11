using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using TMPro;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class SearchableDropdown : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    [Header("UI References")]
    public Button mainButton;
    public TMP_Text mainButtonText;
    public GameObject dropdownPanel;
    public TMP_InputField searchInput;
    public Transform contentContainer;
    public GameObject itemPrefab;

    [Header("Chart & Panel Integration")]
    public CandlestickChart chartController;
    public VolumeChartCSV volumeChartController;
    public TradeController tradeController;
    public NewsManager newsManager;
    public List<TextAsset> csvDatasets = new List<TextAsset>();
    private List<GameObject> itemGameObjects = new List<GameObject>();

    private string currentSelectedTicker = "";

    void Start()
    {
        if (dropdownPanel != null)
        {
            dropdownPanel.SetActive(false);
        }

        if (mainButton != null)
        {
            mainButton.onClick.RemoveListener(ToggleDropdown);
            mainButton.onClick.AddListener(ToggleDropdown);
        }

        if (searchInput != null)
        {
            searchInput.onValueChanged.RemoveListener(FilterList);
            searchInput.onValueChanged.AddListener(FilterList);
        }

        if (chartController == null)
        {
            chartController = FindAnyObjectByType<CandlestickChart>();
        }

        if (volumeChartController == null)
        {
            volumeChartController = FindAnyObjectByType<VolumeChartCSV>();
        }

        if (tradeController == null)
        {
            tradeController = FindAnyObjectByType<TradeController>();
        }

        if (newsManager == null)
        {
            newsManager = FindAnyObjectByType<NewsManager>();
        }

        GenerateAllItems();
        RefreshIndexAvailability();
        SelectInitialValidStock();
    }

    private void OnEnable()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
            DaySimulationManager.Instance.OnDayChanged += HandleDayChanged;
        }

        LQ45IndexManager indexMgr = GetIndexManager();
        if (indexMgr != null)
        {
            indexMgr.OnIndexConstituentsUpdated -= HandleIndexUpdated;
            indexMgr.OnIndexConstituentsUpdated += HandleIndexUpdated;
        }

        RefreshIndexAvailability();
    }

    private void OnDisable()
    {
        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleDayChanged;
        }

        LQ45IndexManager indexMgr = GetIndexManager();
        if (indexMgr != null)
        {
            indexMgr.OnIndexConstituentsUpdated -= HandleIndexUpdated;
        }
    }

    private string NormalizeTicker(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName)) return "";
        string clean = Regex.Replace(rawName.Trim(), @"(?i)(\.csv|_csv)$", "");
        return clean.Replace(" ", "").ToUpperInvariant();
    }

    private LQ45IndexManager GetIndexManager()
    {
        return LQ45IndexManager.Instance != null
            ? LQ45IndexManager.Instance
            : FindAnyObjectByType<LQ45IndexManager>();
    }

    private void HandleIndexUpdated()
    {
        RefreshIndexAvailability();

        if (string.IsNullOrEmpty(currentSelectedTicker) || !IsTickerAvailable(currentSelectedTicker))
        {
            SelectInitialValidStock();
        }
    }

    private void HandleDayChanged(int newDay)
    {
        HandleIndexUpdated();
    }

    private void SelectInitialValidStock()
    {
        if (csvDatasets.Count == 0) return;

        TextAsset initialCsv = null;
        string requestedTicker = NormalizeTicker(SelectedStockData.StockTicker);

        if (!string.IsNullOrEmpty(requestedTicker) && IsTickerAvailable(requestedTicker))
        {
            initialCsv = csvDatasets.Find(x =>
                x != null && NormalizeTicker(x.name) == requestedTicker);
        }

        if (initialCsv == null)
        {
            initialCsv = csvDatasets.Find(x => x != null && IsTickerAvailable(NormalizeTicker(x.name)));
        }

        if (initialCsv != null)
        {
            OnItemSelected(initialCsv);
        }
    }

    private bool IsTickerAvailable(string ticker)
    {
        LQ45IndexManager mgr = GetIndexManager();
        if (mgr == null) return true;
        return mgr.IsStockInLQ45(NormalizeTicker(ticker));
    }

    public void RefreshIndexAvailability()
    {
        string query = searchInput != null ? searchInput.text : "";
        FilterList(query);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (searchInput != null) searchInput.SetTextWithoutNotify("");
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (dropdownPanel != null && !dropdownPanel.activeSelf)
        {
            RestoreText();
        }
    }

    private void RestoreText()
    {
        if (mainButtonText != null)
        {
            mainButtonText.text = currentSelectedTicker;
        }

        if (searchInput != null)
        {
            searchInput.SetTextWithoutNotify(currentSelectedTicker);
        }
    }

    public void ToggleDropdown()
    {
        if (dropdownPanel == null) return;

        bool isActive = !dropdownPanel.activeSelf;
        dropdownPanel.SetActive(isActive);

        if (isActive)
        {
            if (searchInput != null)
            {
                searchInput.SetTextWithoutNotify("");
                searchInput.Select();
            }
            FilterList("");
        }
        else
        {
            RestoreText();
        }
    }

    private void GenerateAllItems()
    {
        foreach (GameObject oldItem in itemGameObjects)
        {
            if (oldItem != null) Destroy(oldItem);
        }
        itemGameObjects.Clear();

        foreach (TextAsset csvFile in csvDatasets)
        {
            if (csvFile == null) continue;

            string displayTicker = NormalizeTicker(csvFile.name);
            GameObject newItem = Instantiate(itemPrefab, contentContainer);

            TMP_Text itemText = newItem.GetComponentInChildren<TMP_Text>();
            if (itemText != null) itemText.text = displayTicker;

            TextAsset capturedCsv = csvFile;
            newItem.GetComponent<Button>().onClick.AddListener(() => OnItemSelected(capturedCsv));

            itemGameObjects.Add(newItem);
        }
    }

    private void FilterList(string query)
    {
        query = query != null ? query.ToLower().Trim() : "";

        for (int i = 0; i < csvDatasets.Count; i++)
        {
            if (csvDatasets[i] == null || i >= itemGameObjects.Count) continue;

            string cleanTicker = NormalizeTicker(csvDatasets[i].name);
            if (!IsTickerAvailable(cleanTicker))
            {
                itemGameObjects[i].SetActive(false);
                continue;
            }

            string stockName = cleanTicker.ToLower();

            if (string.IsNullOrEmpty(query) || stockName.StartsWith(query))
            {
                itemGameObjects[i].SetActive(true);
            }
            else
            {
                itemGameObjects[i].SetActive(false);
            }
        }
    }

    private void OnItemSelected(TextAsset selectedCsv)
    {
        if (selectedCsv == null) return;

        string cleanTicker = NormalizeTicker(selectedCsv.name);
        currentSelectedTicker = cleanTicker;

        SelectedStockData.StockTicker = cleanTicker;
        SelectedStockData.PriceCsvAsset = selectedCsv;

        RestoreText();
        if (dropdownPanel != null) dropdownPanel.SetActive(false);

        if (chartController != null)
        {
            chartController.LoadNewDataset(selectedCsv);
        }

        if (volumeChartController != null)
        {
            volumeChartController.LoadNewDataset(selectedCsv);
        }

        if (tradeController == null)
        {
            tradeController = FindAnyObjectByType<TradeController>();
        }

        if (tradeController != null)
        {
            tradeController.OnStockSelected(cleanTicker);
        }

        if (newsManager == null)
        {
            newsManager = FindAnyObjectByType<NewsManager>();
        }

        if (newsManager != null)
        {
            newsManager.RefreshNewsForActiveStock();
        }
    }
}