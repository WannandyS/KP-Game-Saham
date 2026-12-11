using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.SceneManagement;

public class StockRowUI : MonoBehaviour
{
    [Header("UI Text References")]
    public TMP_Text symbolText;
    public TMP_Text priceText;
    public TMP_Text changeText;
    public TMP_Text volumeText;
    public TMP_Text marketCapText;
    public TMP_Text valueText;

    [Header("UI Button References")]
    public Button seeDetailButton;
    public Button seeGraphButton;

    [Header("Scene Navigation")]
    public string detailSceneName = "GameMode (Detail Perusahaan)";
    public string graphSceneName = "GameMode";

    [Header("Data References")]
    private StockRowData currentData;
    private TextAsset currentPriceCsv;
    private string companyFullName;

    /// <summary>
    /// Dipanggil oleh controller untuk mengisi UI baris saham
    /// </summary>
    public void SetupRow(StockRowData data, TextAsset priceCsv, string companyName = "")
    {
        currentData = data;
        currentPriceCsv = priceCsv;

        if (data == null)
        {
            Debug.LogError("[StockRowUI] Data saham null/kosong!");
            return;
        }

        if (string.IsNullOrEmpty(companyName))
        {
            companyFullName = SelectedStockData.GetCompanyName(data.stockSymbol);
        }
        else
        {
            companyFullName = companyName;
        }

        if (symbolText != null)
        {
            symbolText.text = data.stockSymbol;
        }
        else
        {
            Debug.LogWarning($"[StockRowUI] Slot 'Symbol Text' di Prefab {gameObject.name} belum di-assign di Inspector!");
        }

        if (priceText != null) priceText.text = data.price.ToString("#,##0");

        if (changeText != null)
        {
            string sign = data.changePercent > 0 ? "+" : "";
            changeText.text = $"{sign}{data.changePercent:F2}%";
            changeText.color = data.changePercent >= 0 ? Color.green : Color.red;
        }

        if (volumeText != null) volumeText.text = FormatLargeNumber(data.volume);
        if (marketCapText != null) marketCapText.text = FormatLargeNumber(data.marketCap);
        if (valueText != null) valueText.text = FormatLargeNumber(data.value);

        if (seeDetailButton != null)
        {
            seeDetailButton.onClick.RemoveAllListeners();
            seeDetailButton.onClick.AddListener(OnOpenDetail);
        }

        if (seeGraphButton != null)
        {
            seeGraphButton.onClick.RemoveAllListeners();
            seeGraphButton.onClick.AddListener(OnOpenGraph);
        }
    }

    private void OnOpenDetail()
    {
        SaveSelectedData(openOnGraph: false);
        SceneManager.LoadScene(detailSceneName);
    }

    private void OnOpenGraph()
    {
        SaveSelectedData(openOnGraph: true);
        SceneManager.LoadScene(graphSceneName);
    }

    private void SaveSelectedData(bool openOnGraph)
    {
        if (currentData == null) return;

        string cleanTicker = currentData.stockSymbol.Trim().ToUpper();
        SelectedStockData.StockTicker = cleanTicker;
        SelectedStockData.CompanyName = !string.IsNullOrEmpty(companyFullName)
            ? companyFullName
            : SelectedStockData.GetCompanyName(cleanTicker);

        TextAsset csvToUse = currentPriceCsv != null
            ? currentPriceCsv
            : Resources.Load<TextAsset>(cleanTicker);

        SelectedStockData.PriceCsvAsset = csvToUse;
        SelectedStockData.OpenOnGraphTab = openOnGraph;
    }

    private string FormatLargeNumber(float num)
    {
        if (num >= 1_000_000_000_000f) return (num / 1_000_000_000_000f).ToString("0.##") + " T";
        if (num >= 1_000_000_000f) return (num / 1_000_000_000f).ToString("0.##") + " M";
        if (num >= 1_000_000f) return (num / 1_000_000f).ToString("0.##") + " Jt";
        if (num >= 1_000f) return (num / 1_000f).ToString("0.##") + " K";

        return num.ToString("#,##0");
    }
}