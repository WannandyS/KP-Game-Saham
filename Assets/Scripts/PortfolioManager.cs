using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

public class PortfolioManager : MonoBehaviour
{
    public static PortfolioManager Instance { get; private set; }

    public const int SHARES_PER_LOT = 100;

    [Header("Wallet & Capital")]
    public float startingCash = 100000000f;
    public float currentCash { get; private set; }

    [Header("Trading Fees")]
    public float buyFeeRate = 0.002f;  // 0.2%
    public float sellFeeRate = 0.003f; // 0.3%

    [Serializable]
    public class Position
    {
        public string stockSymbol;
        public int totalShares;
        public float totalInvestedCost;

        public int TotalLots => totalShares / SHARES_PER_LOT;
        public float AverageBuyPrice => totalShares > 0 ? totalInvestedCost / totalShares : 0f;
    }

    [Serializable]
    public class TransactionRecord
    {
        public string date;
        public int dayIndex;
        public string stockSymbol;
        public bool isBuy;
        public int lots;
        public float pricePerShare;
        public float grossAmount; // Value at the time (lots * shares_per_lot * price)
        public float feeAmount;   // Fee included
        public float totalAmount; // Total out-of-pocket (Buy) or Net received (Sell)
        public float costBasisPerShare; // Track average buy price for sells
    }

    private readonly Dictionary<string, Position> holdings = new Dictionary<string, Position>();
    private readonly List<TransactionRecord> transactionHistory = new List<TransactionRecord>();

    public IReadOnlyList<TransactionRecord> TransactionHistory => transactionHistory;

    public event Action OnPortfolioUpdated;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        currentCash = startingCash;
    }

    public string CleanTicker(string input)
    {
        if (string.IsNullOrEmpty(input)) return "";
        string clean = input.Trim();
        clean = Regex.Replace(clean, @"(?i)(\.csv|_csv)$", "");
        clean = Regex.Replace(clean, @"\s+", "");
        return clean.ToUpper();
    }

    public bool ExecuteBuy(string stockSymbol, string date, int dayIndex, int lotsToBuy, float pricePerShare)
    {
        if (lotsToBuy <= 0 || pricePerShare <= 0f) return false;

        int totalShares = lotsToBuy * SHARES_PER_LOT;
        float grossCost = totalShares * pricePerShare;
        float fee = grossCost * buyFeeRate;
        float totalCostWithFee = grossCost + fee;

        if (currentCash < totalCostWithFee)
        {
            Debug.LogWarning("PortfolioManager: Saldo tidak mencukupi untuk membeli.");
            return false;
        }

        string cleanName = CleanTicker(stockSymbol);
        currentCash -= totalCostWithFee;

        if (!holdings.ContainsKey(cleanName))
        {
            holdings[cleanName] = new Position { stockSymbol = cleanName, totalShares = 0, totalInvestedCost = 0f };
        }

        Position pos = holdings[cleanName];
        pos.totalShares += totalShares;
        pos.totalInvestedCost += grossCost;

        transactionHistory.Add(new TransactionRecord
        {
            date = date,
            dayIndex = dayIndex,
            stockSymbol = cleanName,
            isBuy = true,
            lots = lotsToBuy,
            pricePerShare = pricePerShare,
            grossAmount = grossCost,
            feeAmount = fee,
            totalAmount = totalCostWithFee
        });

        OnPortfolioUpdated?.Invoke();

        // Otomatis simpan perubahan modal & saham ke slot save aktif
        if (SaveSystemManager.Instance != null && !string.IsNullOrEmpty(SaveSystemManager.Instance.ActiveSaveId))
        {
            SaveSystemManager.Instance.SaveActiveGame();
        }

        return true;
    }

    public void RestoreState(
        float restoredStartingCash,
        float restoredCurrentCash,
        List<SaveSystemManager.SavedPositionData> savedHoldings,
        List<SaveSystemManager.SavedTransactionData> savedTransactions)
    {
        startingCash = restoredStartingCash;
        currentCash = restoredCurrentCash;

        holdings.Clear();
        if (savedHoldings != null)
        {
            foreach (var item in savedHoldings)
            {
                string cleanName = CleanTicker(item.stockSymbol);
                if (string.IsNullOrEmpty(cleanName) || item.totalShares <= 0) continue;

                holdings[cleanName] = new Position
                {
                    stockSymbol = cleanName,
                    totalShares = item.totalShares,
                    totalInvestedCost = item.totalInvestedCost
                };
            }
        }

        transactionHistory.Clear();
        if (savedTransactions != null)
        {
            foreach (var tx in savedTransactions)
            {
                transactionHistory.Add(new TransactionRecord
                {
                    date = tx.date,
                    dayIndex = tx.dayIndex,
                    stockSymbol = CleanTicker(tx.stockSymbol),
                    isBuy = tx.isBuy,
                    lots = tx.lots,
                    pricePerShare = tx.pricePerShare,
                    grossAmount = tx.grossAmount,
                    feeAmount = tx.feeAmount,
                    totalAmount = tx.totalAmount,
                    costBasisPerShare = tx.costBasisPerShare
                });
            }
        }

        OnPortfolioUpdated?.Invoke();
    }

    public bool ExecuteSell(string stockSymbol, string date, int dayIndex, int lotsToSell, float pricePerShare)
    {
        if (lotsToSell <= 0 || pricePerShare <= 0f) return false;

        string cleanName = CleanTicker(stockSymbol);
        int sharesToSell = lotsToSell * SHARES_PER_LOT;

        if (!holdings.ContainsKey(cleanName) || holdings[cleanName].totalShares < sharesToSell)
        {
            Debug.LogWarning($"PortfolioManager: Lembar saham '{cleanName}' tidak mencukupi untuk dijual.");
            return false;
        }

        Position pos = holdings[cleanName];

        float costBasisPerShare = pos.AverageBuyPrice; // Captures the exact portfolio average buy price right now!
        float grossRevenue = sharesToSell * pricePerShare;
        float fee = grossRevenue * sellFeeRate;
        float netRevenue = grossRevenue - fee;

        pos.totalShares -= sharesToSell;
        pos.totalInvestedCost -= (sharesToSell * costBasisPerShare);
        currentCash += netRevenue;

        if (pos.totalShares <= 0)
        {
            holdings.Remove(cleanName);
        }

        transactionHistory.Add(new TransactionRecord
        {
            date = date,
            dayIndex = dayIndex,
            stockSymbol = cleanName,
            isBuy = false,
            lots = lotsToSell,
            pricePerShare = pricePerShare,
            grossAmount = grossRevenue,
            feeAmount = fee,
            totalAmount = netRevenue,
            costBasisPerShare = costBasisPerShare
        });

        OnPortfolioUpdated?.Invoke();

        // Otomatis simpan perubahan modal & saham ke slot save aktif
        if (SaveSystemManager.Instance != null && !string.IsNullOrEmpty(SaveSystemManager.Instance.ActiveSaveId))
        {
            SaveSystemManager.Instance.SaveActiveGame();
        }

        return true;
    }

    /// <summary>
    /// Menghitung Total Aset Akhir (Net Worth) = Cash Tersisa + Nilai Pasar Saham yang Masih Dipegang.
    /// </summary>
    public float GetTotalNetWorth()
    {
        int activeDatasetDay = DaySimulationManager.Instance != null
            ? DaySimulationManager.Instance.CurrentDatasetDay
            : 1;

        float totalEquityValue = 0f;

        foreach (var kvp in holdings)
        {
            Position pos = kvp.Value;
            if (pos.totalShares <= 0) continue;

            float marketPrice = GetClosePriceOnDatasetDay(pos.stockSymbol, activeDatasetDay);
            if (marketPrice <= 0f)
            {
                marketPrice = pos.AverageBuyPrice;
            }

            totalEquityValue += pos.totalShares * marketPrice;
        }

        return currentCash + totalEquityValue;
    }

    public float GetClosePriceOnDatasetDay(string ticker, int datasetDay)
    {
        string cleanTicker = CleanTicker(ticker);
        TextAsset csv = Resources.Load<TextAsset>(cleanTicker);
        if (csv == null)
        {
            csv = Resources.Load<TextAsset>($"{cleanTicker}_csv");
        }
        if (csv == null) return 0f;

        string[] lines = csv.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length <= 1) return 0f;

        string[] headers = lines[0].Split(',');
        int closeIndex = -1;
        for (int i = 0; i < headers.Length; i++)
        {
            if (headers[i].Trim().Trim('"').Equals("Close", StringComparison.OrdinalIgnoreCase))
            {
                closeIndex = i;
                break;
            }
        }

        if (closeIndex == -1) return 0f;

        int rowIndex = Mathf.Clamp(datasetDay, 1, lines.Length - 1);
        string[] cols = lines[rowIndex].Split(',');
        if (cols.Length > closeIndex &&
            float.TryParse(cols[closeIndex].Trim().Trim('"'), NumberStyles.Float, CultureInfo.InvariantCulture, out float closePrice))
        {
            return closePrice;
        }

        return 0f;
    }

    public void AddCash(float amount)
    {
        if (amount <= 0f) return;

        currentCash += amount;
        OnPortfolioUpdated?.Invoke();

        // Otomatis simpan perubahan modal ke slot save aktif
        if (SaveSystemManager.Instance != null && !string.IsNullOrEmpty(SaveSystemManager.Instance.ActiveSaveId))
        {
            SaveSystemManager.Instance.SaveActiveGame();
        }
    }

    public Dictionary<string, Position> GetAllHoldings() => holdings;
    public List<TransactionRecord> GetTransactionHistory() => transactionHistory;

    public int GetOwnedShares(string stockSymbol)
    {
        string cleanName = CleanTicker(stockSymbol);
        if (holdings.ContainsKey(cleanName))
        {
            return holdings[cleanName].totalShares;
        }
        return 0;
    }

    public int GetOwnedLots(string stockSymbol)
    {
        return GetOwnedShares(stockSymbol) / SHARES_PER_LOT;
    }
}