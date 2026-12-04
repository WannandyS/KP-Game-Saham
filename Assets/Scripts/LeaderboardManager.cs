using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public class LeaderboardManager : MonoBehaviour
{
    public static LeaderboardManager Instance { get; private set; }

    [Serializable]
    public class LeaderboardEntry
    {
        public string username;
        public string saveName;
        public float startingCash;
        public float finalNetWorth;
        public float totalProfit;
        public float returnPercentage;
        public int totalTransactions;
        public string completedAt;
    }

    [Serializable]
    private class LeaderboardDatabase
    {
        public List<LeaderboardEntry> entries = new List<LeaderboardEntry>();
    }

    private LeaderboardDatabase database = new LeaderboardDatabase();
    public LeaderboardEntry LastCompletedRun { get; private set; }

    private string FilePath => Path.Combine(Application.persistentDataPath, "global_leaderboard.json");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void AutoBootstrap()
    {
        if (Instance == null)
        {
            LeaderboardManager existing = FindAnyObjectByType<LeaderboardManager>();
            if (existing == null)
            {
                GameObject go = new GameObject("LeaderboardManager (Auto)");
                go.AddComponent<LeaderboardManager>();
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
        LoadLeaderboard();
    }

    public void SubmitRunResult(
        string username,
        string saveName,
        float startingCash,
        float finalNetWorth,
        int totalTransactions,
        bool keepOnlyBestPerUser = true)
    {
        if (string.IsNullOrWhiteSpace(username)) username = "Guest";

        float profit = finalNetWorth - startingCash;
        float roi = startingCash > 0f ? (profit / startingCash) * 100f : 0f;

        LeaderboardEntry newEntry = new LeaderboardEntry
        {
            username = username.Trim(),
            saveName = string.IsNullOrWhiteSpace(saveName) ? "Simulasi 50 Hari" : saveName,
            startingCash = startingCash,
            finalNetWorth = finalNetWorth,
            totalProfit = profit,
            returnPercentage = roi,
            totalTransactions = totalTransactions,
            completedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
        };

        LastCompletedRun = newEntry;

        if (keepOnlyBestPerUser)
        {
            LeaderboardEntry existing = database.entries.FirstOrDefault(e =>
                e.username.Equals(newEntry.username, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                // Timpa hanya jika skor baru lebih tinggi dari rekor sebelumnya milik pemain tersebut
                if (newEntry.finalNetWorth > existing.finalNetWorth)
                {
                    database.entries.Remove(existing);
                    database.entries.Add(newEntry);
                }
            }
            else
            {
                database.entries.Add(newEntry);
            }
        }
        else
        {
            database.entries.Add(newEntry);
        }

        SortEntries();
        SaveLeaderboard();
    }

    public List<LeaderboardEntry> GetTopEntries(int maxCount = 6)
    {
        SortEntries();
        return database.entries.Take(maxCount).ToList();
    }

    private void SortEntries()
    {
        database.entries = database.entries
            .OrderByDescending(e => e.finalNetWorth)
            .ThenByDescending(e => e.returnPercentage)
            .ToList();
    }

    private void SaveLeaderboard()
    {
        try
        {
            string json = JsonUtility.ToJson(database, true);
            File.WriteAllText(FilePath, json);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[LeaderboardManager] Gagal menyimpan leaderboard: {ex.Message}");
        }
    }

    private void LoadLeaderboard()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                string json = File.ReadAllText(FilePath);
                database = JsonUtility.FromJson<LeaderboardDatabase>(json) ?? new LeaderboardDatabase();
                SortEntries();
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[LeaderboardManager] Gagal memuat leaderboard: {ex.Message}");
            database = new LeaderboardDatabase();
        }
    }
}