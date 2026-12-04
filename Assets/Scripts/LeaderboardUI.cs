using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

public class LeaderboardUI : MonoBehaviour
{
    [Header("Panel Kiri - Ringkasan Performa")]
    public TMP_Text totalAsetAkhirValueText;
    public TMP_Text totalKeuntunganValueText;
    public TMP_Text modalAwalValueText;

    [Tooltip("Isi 3 baris label & nilai tambahan di bawah Modal Awal (misal: Return %, Total Transaksi, Peringkat)")]
    public TMP_Text extraLabel1Text;
    public TMP_Text extraValue1Text;
    public TMP_Text extraLabel2Text;
    public TMP_Text extraValue2Text;
    public TMP_Text extraLabel3Text;
    public TMP_Text extraValue3Text;

    [Header("Panel Kanan - Top 6 Leaderboard")]
    [Tooltip("6 teks nama pemain berurutan dari peringkat 1 sampai 6")]
    public TMP_Text[] rankNameTexts = new TMP_Text[6];
    [Tooltip("6 teks skor (Total Aset Akhir) berurutan dari peringkat 1 sampai 6")]
    public TMP_Text[] rankScoreTexts = new TMP_Text[6];

    [Header("Navigation Buttons")]
    public Button playAgainButton;
    public Button mainMenuButton;
    public string loginSceneName = "Login";
    public string mainMenuSceneName = "Main Menu";

    private void Start()
    {
        if (playAgainButton != null)
        {
            playAgainButton.onClick.RemoveAllListeners();
            playAgainButton.onClick.AddListener(OnClickPlayAgain);
        }

        if (mainMenuButton != null)
        {
            mainMenuButton.onClick.RemoveAllListeners();
            mainMenuButton.onClick.AddListener(OnClickMainMenu);
        }

        PopulatePerformanceSummary();
        PopulateLeaderboardTable();
    }

    private void PopulatePerformanceSummary()
    {
        LeaderboardManager.LeaderboardEntry run = LeaderboardManager.Instance != null
            ? LeaderboardManager.Instance.LastCompletedRun
            : null;

        if (run == null)
        {
            // Fallback jika scene dibuka langsung saat testing
            float startCash = PortfolioManager.Instance != null ? PortfolioManager.Instance.startingCash : 100000000f;
            float netWorth = PortfolioManager.Instance != null ? PortfolioManager.Instance.GetTotalNetWorth() : startCash;
            int txCount = PortfolioManager.Instance != null ? PortfolioManager.Instance.TransactionHistory.Count : 0;

            run = new LeaderboardManager.LeaderboardEntry
            {
                username = SaveSystemManager.Instance != null ? SaveSystemManager.Instance.CurrentLoggedInUser : "Player",
                startingCash = startCash,
                finalNetWorth = netWorth,
                totalProfit = netWorth - startCash,
                returnPercentage = startCash > 0f ? ((netWorth - startCash) / startCash) * 100f : 0f,
                totalTransactions = txCount
            };
        }

        if (totalAsetAkhirValueText != null)
            totalAsetAkhirValueText.text = $"Rp {run.finalNetWorth:N0}";

        if (totalKeuntunganValueText != null)
        {
            string sign = run.totalProfit >= 0 ? "+" : "";
            string color = run.totalProfit >= 0 ? "#4ADE80" : "#F87171";
            totalKeuntunganValueText.text = $"<color={color}>{sign}Rp {run.totalProfit:N0}</color>";
        }

        if (modalAwalValueText != null)
            modalAwalValueText.text = $"Rp {run.startingCash:N0}";

        // 3 Metrik Tambahan di bawah Modal Awal
        if (extraLabel1Text != null) extraLabel1Text.text = "Persentase Return";
        if (extraValue1Text != null)
        {
            string sign = run.returnPercentage >= 0 ? "+" : "";
            string color = run.returnPercentage >= 0 ? "#4ADE80" : "#F87171";
            extraValue1Text.text = $"<color={color}>{sign}{run.returnPercentage:N2}%</color>";
        }

        if (extraLabel2Text != null) extraLabel2Text.text = "Total Transaksi";
        if (extraValue2Text != null) extraValue2Text.text = $"{run.totalTransactions}x";

        if (extraLabel3Text != null) extraLabel3Text.text = "Predikat Investor";
        if (extraValue3Text != null) extraValue3Text.text = GetInvestorRankTitle(run.returnPercentage);
    }

    private string GetInvestorRankTitle(float roi)
    {
        if (roi >= 25f) return "Market Master";
        if (roi >= 10f) return "Pro Trader";
        if (roi > 0f) return "Profitable Investor";
        if (roi == 0f) return "Break Even";
        return "Need Evaluation";
    }

    private void PopulateLeaderboardTable()
    {
        List<LeaderboardManager.LeaderboardEntry> topList = LeaderboardManager.Instance != null
            ? LeaderboardManager.Instance.GetTopEntries(6)
            : new List<LeaderboardManager.LeaderboardEntry>();

        string currentUser = SaveSystemManager.Instance != null ? SaveSystemManager.Instance.CurrentLoggedInUser : "";

        for (int i = 0; i < 6; i++)
        {
            if (i < topList.Count)
            {
                var entry = topList[i];
                bool isCurrentUser = !string.IsNullOrEmpty(currentUser) &&
                                     entry.username.Equals(currentUser, System.StringComparison.OrdinalIgnoreCase);

                if (rankNameTexts[i] != null)
                {
                    rankNameTexts[i].text = isCurrentUser
                        ? $"<color=#FACC15>{i + 1}. {entry.username} (Anda)</color>"
                        : $"{i + 1}. {entry.username}";
                }

                if (rankScoreTexts[i] != null)
                {
                    rankScoreTexts[i].text = isCurrentUser
                        ? $"<color=#FACC15>Rp {entry.finalNetWorth:N0}</color>"
                        : $"Rp {entry.finalNetWorth:N0}";
                }
            }
            else
            {
                if (rankNameTexts[i] != null) rankNameTexts[i].text = $"{i + 1}. -";
                if (rankScoreTexts[i] != null) rankScoreTexts[i].text = "-";
            }
        }
    }

    public void OnClickPlayAgain()
    {
        // Kembali ke Login / Save Selection untuk memulai sesi simulasi 50 hari baru
        SceneManager.LoadScene(loginSceneName);
    }

    public void OnClickMainMenu()
    {
        SceneManager.LoadScene(mainMenuSceneName);
    }
}
