using System.Collections.Generic;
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
        dropdownPanel.SetActive(false);

        if (mainButton != null)
        {
            mainButton.onClick.AddListener(ToggleDropdown);
        }

        if (searchInput != null)
        {
            searchInput.onValueChanged.AddListener(FilterList);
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

        if (!string.IsNullOrEmpty(SelectedStockData.StockTicker) && IsTickerAvailable(SelectedStockData.StockTicker))
        {
            initialCsv = csvDatasets.Find(x => x != null && x.name.Equals(SelectedStockData.StockTicker, System.StringComparison.OrdinalIgnoreCase));
        }

        if (initialCsv == null)
        {
            initialCsv = csvDatasets.Find(x => x != null && IsTickerAvailable(x.name));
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
        return mgr.IsStockInLQ45(ticker);
    }

    public void RefreshIndexAvailability()
    {
        string query = searchInput != null ? searchInput.text : "";
        FilterList(query);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (searchInput != null) searchInput.text = "";
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!dropdownPanel.activeSelf)
        {
            RestoreText();
        }
    }

    private void RestoreText()
    {
        if (searchInput != null) searchInput.text = currentSelectedTicker;
    }

    public void ToggleDropdown()
    {
        bool isActive = !dropdownPanel.activeSelf;
        dropdownPanel.SetActive(isActive);

        if (isActive)
        {
            if (searchInput != null)
            {
                searchInput.text = "";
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
        foreach (TextAsset csvFile in csvDatasets)
        {
            if (csvFile == null) continue;

            GameObject newItem = Instantiate(itemPrefab, contentContainer);

            TMP_Text itemText = newItem.GetComponentInChildren<TMP_Text>();
            if (itemText != null) itemText.text = csvFile.name;

            newItem.GetComponent<Button>().onClick.AddListener(() => OnItemSelected(csvFile));

            itemGameObjects.Add(newItem);
        }
    }

    private void FilterList(string query)
    {
        query = query != null ? query.ToLower().Trim() : "";

        for (int i = 0; i < csvDatasets.Count; i++)
        {
            if (csvDatasets[i] == null || i >= itemGameObjects.Count) continue;

            if (!IsTickerAvailable(csvDatasets[i].name))
            {
                itemGameObjects[i].SetActive(false);
                continue;
            }

            string stockName = csvDatasets[i].name.ToLower();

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

        currentSelectedTicker = selectedCsv.name;

        SelectedStockData.StockTicker = selectedCsv.name;
        SelectedStockData.PriceCsvAsset = selectedCsv;

        RestoreText();
        dropdownPanel.SetActive(false);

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
            tradeController.OnStockSelected(selectedCsv.name);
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