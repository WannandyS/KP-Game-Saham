using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

public class SaveSystemManager : MonoBehaviour
{
    public static SaveSystemManager Instance { get; private set; }

    [Serializable]
    public class AccountRecord
    {
        public string username;
        public string salt;
        public string passwordHash;
        public bool hasCompletedTutorial = false;
        public List<string> saveSlotIds = new List<string>();
    }

    [Serializable]
    public class AccountDatabase
    {
        public List<AccountRecord> accounts = new List<AccountRecord>();
    }

    [Serializable]
    public class SavedPositionData
    {
        public string stockSymbol;
        public int totalShares;
        public float totalInvestedCost;
    }

    [Serializable]
    public class SavedTransactionData
    {
        public string date;
        public int dayIndex;
        public string stockSymbol;
        public bool isBuy;
        public int lots;
        public float pricePerShare;
        public float grossAmount;
        public float feeAmount;
        public float totalAmount;
        public float costBasisPerShare;
    }

    [Serializable]
    public class PlayerSaveGameData
    {
        public string saveId;
        public string saveName;
        public string ownerUsername;
        public string savedAtUtc;

        // Day & Spoof state
        public int spoofedDay;
        public int startDatasetDay;
        public int maxTradingDays;

        // Portfolio & Wallet state
        public float startingCash;
        public float currentCash;
        public List<SavedPositionData> holdings = new List<SavedPositionData>();
        public List<SavedTransactionData> transactionHistory = new List<SavedTransactionData>();
    }

    public string CurrentLoggedInUser { get; private set; }
    public string ActiveSaveId { get; private set; }
    public string ActiveSaveName { get; private set; }

    public bool IsTutorialCompleted
    {
        get
        {
            if (string.IsNullOrEmpty(CurrentLoggedInUser)) return false;
            AccountRecord account = accountDb.accounts.Find(a => a.username == CurrentLoggedInUser);
            return account != null && account.hasCompletedTutorial;
        }
    }

    public event Action<string> OnAccountChanged;
    public event Action<string> OnSaveSystemMessage;
    public event Action OnTutorialCompleted;

    private string RootSaveFolder => Path.Combine(Application.persistentDataPath, "PlayerSaves");
    private string AccountsFilePath => Path.Combine(RootSaveFolder, "accounts.json");

    private AccountDatabase accountDb = new AccountDatabase();
    private bool isHookedToManagers = false;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        Directory.CreateDirectory(RootSaveFolder);
        LoadAccountsDatabase();
    }

    private void Start() => HookAutoSaveEvents();
    private void OnEnable() => HookAutoSaveEvents();

    private void OnDestroy()
    {
        if (Instance == this && DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleAutoSaveOnDayChanged;
        }
    }

    public void HookAutoSaveEvents()
    {
        if (isHookedToManagers) return;

        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.OnDayChanged -= HandleAutoSaveOnDayChanged;
            DaySimulationManager.Instance.OnDayChanged += HandleAutoSaveOnDayChanged;
            isHookedToManagers = true;
        }
    }

    private void HandleAutoSaveOnDayChanged(int newDay)
    {
        if (!string.IsNullOrEmpty(CurrentLoggedInUser) && !string.IsNullOrEmpty(ActiveSaveId))
        {
            SaveActiveGame();
        }
    }

    public void CompleteTutorial()
    {
        if (string.IsNullOrEmpty(CurrentLoggedInUser)) return;

        AccountRecord account = accountDb.accounts.Find(a => a.username == CurrentLoggedInUser);
        if (account != null && !account.hasCompletedTutorial)
        {
            account.hasCompletedTutorial = true;
            SaveAccountsDatabase();
            OnTutorialCompleted?.Invoke();
            Notify($"Tutorial selesai untuk '{CurrentLoggedInUser}'.");
        }
    }

    private string NormalizeUsername(string rawUsername)
    {
        return string.IsNullOrWhiteSpace(rawUsername) ? "" : rawUsername.Trim().ToLowerInvariant();
    }

    private string GetUserFolder(string normalizedUsername)
    {
        return Path.Combine(RootSaveFolder, normalizedUsername);
    }

    private string GetSaveFilePath(string normalizedUsername, string saveId)
    {
        return Path.Combine(GetUserFolder(normalizedUsername), $"{saveId}.json");
    }

    private void LoadAccountsDatabase()
    {
        if (!File.Exists(AccountsFilePath))
        {
            accountDb = new AccountDatabase();
            SaveAccountsDatabase();
            return;
        }

        string json = File.ReadAllText(AccountsFilePath);
        accountDb = JsonUtility.FromJson<AccountDatabase>(json) ?? new AccountDatabase();
    }

    private void SaveAccountsDatabase()
    {
        Directory.CreateDirectory(RootSaveFolder);
        string json = JsonUtility.ToJson(accountDb, true);
        File.WriteAllText(AccountsFilePath, json);
    }

    private string GenerateSalt()
    {
        byte[] saltBytes = new byte[16];
        using (var rng = RandomNumberGenerator.Create())
        {
            rng.GetBytes(saltBytes);
        }
        return Convert.ToBase64String(saltBytes);
    }

    private string HashPassword(string password, string salt)
    {
        using (var sha256 = SHA256.Create())
        {
            byte[] bytes = Encoding.UTF8.GetBytes($"{salt}:{password}");
            byte[] hash = sha256.ComputeHash(bytes);
            return Convert.ToBase64String(hash);
        }
    }

    public bool RegisterAccount(string username, string password)
    {
        string normUser = NormalizeUsername(username);
        if (string.IsNullOrEmpty(normUser) || string.IsNullOrEmpty(password))
        {
            Notify("Username and password cannot be empty.");
            return false;
        }

        if (accountDb.accounts.Exists(a => a.username == normUser))
        {
            Notify($"Account '{normUser}' already exists.");
            return false;
        }

        string salt = GenerateSalt();
        string hash = HashPassword(password, salt);

        var newAccount = new AccountRecord
        {
            username = normUser,
            salt = salt,
            passwordHash = hash,
            hasCompletedTutorial = false
        };

        accountDb.accounts.Add(newAccount);
        Directory.CreateDirectory(GetUserFolder(normUser));
        SaveAccountsDatabase();

        CurrentLoggedInUser = normUser;
        ActiveSaveId = null;
        ActiveSaveName = null;
        OnAccountChanged?.Invoke(CurrentLoggedInUser);
        Notify($"Registered and logged in as '{normUser}'.");
        return true;
    }

    public bool Login(string username, string password)
    {
        string normUser = NormalizeUsername(username);
        AccountRecord account = accountDb.accounts.Find(a => a.username == normUser);

        if (account == null)
        {
            Notify("Invalid username or password.");
            return false;
        }

        string computedHash = HashPassword(password, account.salt);
        if (!string.Equals(computedHash, account.passwordHash, StringComparison.Ordinal))
        {
            Notify("Invalid username or password.");
            return false;
        }

        CurrentLoggedInUser = account.username;
        ActiveSaveId = null;
        ActiveSaveName = null;
        OnAccountChanged?.Invoke(CurrentLoggedInUser);
        Notify($"Logged in as '{CurrentLoggedInUser}'.");
        return true;
    }

    public void Logout()
    {
        CurrentLoggedInUser = null;
        ActiveSaveId = null;
        ActiveSaveName = null;
        OnAccountChanged?.Invoke(null);
        Notify("Logged out.");
    }

    public List<PlayerSaveGameData> GetCurrentUserSaves()
    {
        List<PlayerSaveGameData> results = new List<PlayerSaveGameData>();
        if (string.IsNullOrEmpty(CurrentLoggedInUser)) return results;

        AccountRecord account = accountDb.accounts.Find(a => a.username == CurrentLoggedInUser);
        if (account == null) return results;

        if (account.saveSlotIds == null)
        {
            account.saveSlotIds = new List<string>();
        }

        string userFolder = GetUserFolder(CurrentLoggedInUser);
        if (!Directory.Exists(userFolder))
        {
            return results;
        }

        // Pindai semua file .json di folder user agar save lama maupun baru tetap terbaca
        Dictionary<string, PlayerSaveGameData> diskSavesById = new Dictionary<string, PlayerSaveGameData>(StringComparer.Ordinal);
        string[] jsonFiles = Directory.GetFiles(userFolder, "*.json");

        foreach (string filePath in jsonFiles)
        {
            try
            {
                string json = File.ReadAllText(filePath);
                var data = JsonUtility.FromJson<PlayerSaveGameData>(json);
                if (data == null) continue;

                if (string.IsNullOrWhiteSpace(data.saveId))
                {
                    data.saveId = Path.GetFileNameWithoutExtension(filePath);
                }

                bool isOwner = string.IsNullOrWhiteSpace(data.ownerUsername) ||
                               string.Equals(NormalizeUsername(data.ownerUsername), CurrentLoggedInUser, StringComparison.Ordinal);

                if (isOwner && !diskSavesById.ContainsKey(data.saveId))
                {
                    data.ownerUsername = CurrentLoggedInUser;
                    diskSavesById.Add(data.saveId, data);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveSystemManager] Gagal membaca save file '{filePath}': {ex.Message}");
            }
        }

        bool dbNeedsSync = false;

        // Hapus ID di accounts.json yang file fisiknya sudah tidak ada
        for (int i = account.saveSlotIds.Count - 1; i >= 0; i--)
        {
            string slotId = account.saveSlotIds[i];
            if (!diskSavesById.ContainsKey(slotId))
            {
                account.saveSlotIds.RemoveAt(i);
                dbNeedsSync = true;
            }
        }

        // 1. Masukkan berdasarkan urutan saveSlotIds yang sudah tercatat
        foreach (string slotId in account.saveSlotIds)
        {
            if (diskSavesById.TryGetValue(slotId, out var saveData))
            {
                results.Add(saveData);
            }
        }

        // 2. Masukkan file save di disk yang belum tercatat di saveSlotIds
        var untrackedSaves = diskSavesById.Values
            .Where(s => !account.saveSlotIds.Contains(s.saveId))
            .OrderBy(s => s.savedAtUtc, StringComparer.Ordinal)
            .ToList();

        foreach (var extraSave in untrackedSaves)
        {
            account.saveSlotIds.Add(extraSave.saveId);
            results.Add(extraSave);
            dbNeedsSync = true;
        }

        if (dbNeedsSync)
        {
            SaveAccountsDatabase();
        }

        return results;
    }

    public bool SaveActiveGame()
    {
        if (string.IsNullOrEmpty(ActiveSaveId))
        {
            return SaveGame(ActiveSaveName, null);
        }
        return SaveGame(ActiveSaveName, ActiveSaveId);
    }

    public bool SaveGame(string saveName, string existingSaveId = null)
    {
        if (string.IsNullOrEmpty(CurrentLoggedInUser))
        {
            Notify("You must log in before saving.");
            return false;
        }

        if (PortfolioManager.Instance == null || DaySimulationManager.Instance == null)
        {
            Notify("Missing PortfolioManager or DaySimulationManager.");
            return false;
        }

        AccountRecord account = accountDb.accounts.Find(a => a.username == CurrentLoggedInUser);
        if (account == null) return false;

        // Sinkronkan save lama dari disk terlebih dahulu agar tidak tertimpa
        GetCurrentUserSaves();

        bool isCreatingNewSlot = string.IsNullOrWhiteSpace(existingSaveId);

        string saveId = isCreatingNewSlot
            ? $"save_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N").Substring(0, 6)}"
            : existingSaveId;

        string finalSaveName = string.IsNullOrWhiteSpace(saveName)
            ? $"Save ({DateTime.Now:MMM dd HH:mm})"
            : saveName.Trim();

        var saveData = new PlayerSaveGameData
        {
            saveId = saveId,
            saveName = finalSaveName,
            ownerUsername = CurrentLoggedInUser,
            savedAtUtc = DateTime.UtcNow.ToString("o"),
            spoofedDay = DaySimulationManager.Instance.currentDay,
            startDatasetDay = DaySimulationManager.Instance.startDatasetDay,
            maxTradingDays = DaySimulationManager.Instance.maxTradingDays,
            startingCash = PortfolioManager.Instance.startingCash,
            currentCash = PortfolioManager.Instance.currentCash
        };

        foreach (var kvp in PortfolioManager.Instance.GetAllHoldings())
        {
            var pos = kvp.Value;
            saveData.holdings.Add(new SavedPositionData
            {
                stockSymbol = pos.stockSymbol,
                totalShares = pos.totalShares,
                totalInvestedCost = pos.totalInvestedCost
            });
        }

        foreach (var tx in PortfolioManager.Instance.GetTransactionHistory())
        {
            saveData.transactionHistory.Add(new SavedTransactionData
            {
                date = tx.date,
                dayIndex = tx.dayIndex,
                stockSymbol = tx.stockSymbol,
                isBuy = tx.isBuy,
                lots = tx.lots,
                pricePerShare = tx.pricePerShare,
                grossAmount = tx.grossAmount,
                feeAmount = tx.feeAmount,
                totalAmount = tx.totalAmount,
                costBasisPerShare = tx.costBasisPerShare
            });
        }

        Directory.CreateDirectory(GetUserFolder(CurrentLoggedInUser));
        File.WriteAllText(GetSaveFilePath(CurrentLoggedInUser, saveId), JsonUtility.ToJson(saveData, true));

        if (account.saveSlotIds == null)
        {
            account.saveSlotIds = new List<string>();
        }

        if (!account.saveSlotIds.Contains(saveId))
        {
            account.saveSlotIds.Add(saveId);
            SaveAccountsDatabase();
        }

        ActiveSaveId = saveId;
        ActiveSaveName = finalSaveName;
        HookAutoSaveEvents();

        Notify($"Saved '{saveData.saveName}' (Day {saveData.spoofedDay}, Cash: {saveData.currentCash:N0}) for '{CurrentLoggedInUser}'.");
        return true;
    }

    public bool LoadGame(string saveId)
    {
        if (string.IsNullOrEmpty(CurrentLoggedInUser))
        {
            Notify("Access denied: please log in first.");
            return false;
        }

        string path = GetSaveFilePath(CurrentLoggedInUser, saveId);
        if (!File.Exists(path))
        {
            Notify("Save file not found for this account.");
            return false;
        }

        string json = File.ReadAllText(path);
        var saveData = JsonUtility.FromJson<PlayerSaveGameData>(json);

        if (saveData == null || saveData.ownerUsername != CurrentLoggedInUser)
        {
            Notify("Access denied: save belongs to another account.");
            return false;
        }

        if (PortfolioManager.Instance != null)
        {
            PortfolioManager.Instance.RestoreState(
                saveData.startingCash,
                saveData.currentCash,
                saveData.holdings,
                saveData.transactionHistory
            );
        }

        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.maxTradingDays = saveData.maxTradingDays > 0 ? saveData.maxTradingDays : 50;
            DaySimulationManager.Instance.LoadDayState(saveData.spoofedDay, saveData.startDatasetDay);
        }

        ActiveSaveId = saveData.saveId;
        ActiveSaveName = saveData.saveName;
        HookAutoSaveEvents();

        Notify($"Loaded '{saveData.saveName}' (Day {saveData.spoofedDay}/{saveData.maxTradingDays}, Cash: {saveData.currentCash:N0}).");
        return true;
    }

    private void Notify(string message)
    {
        Debug.Log($"[SaveSystemManager] {message}");
        OnSaveSystemMessage?.Invoke(message);
    }
}