using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

public class LoginSceneUI : MonoBehaviour
{
    [Header("Auth Panel (Login / Register)")]
    public GameObject authPanel;
    public TMP_InputField usernameInput;
    public TMP_InputField passwordInput;
    public Button loginButton;
    public Button registerButton;
    public TMP_Text statusMessageText;

    [Header("Save Slots Panel (After Login)")]
    public GameObject saveSlotsPanel;
    public TMP_Text loggedInUserText;
    public Button logoutButton;
    public Button newGameButton;
    public TMP_InputField newSaveNameInput;
    public Transform saveSlotsContainer;
    public GameObject saveSlotRowPrefab;

    [Header("Scene Navigation")]
    [Tooltip("Nama scene Main Menu tujuan setelah membuat atau memuat save.")]
    public string tradingSceneName = "Main Menu";

    [Tooltip("Centang jika ingin langsung pindah ke Main Menu setelah klik Buat Save Baru. Hapus centang jika ingin baris save barunya muncul dulu di daftar sebelum ditekan Load.")]
    public bool loadSceneImmediatelyOnNewSave = true;

    private int GetActiveMaxTradingDays()
    {
        return DaySimulationManager.Instance != null
            ? DaySimulationManager.Instance.maxTradingDays
            : 30;
    }

    private void Start()
    {
        if (loginButton != null)
        {
            loginButton.onClick.RemoveAllListeners();
            loginButton.onClick.AddListener(OnClickLogin);
        }

        if (registerButton != null)
        {
            registerButton.onClick.RemoveAllListeners();
            registerButton.onClick.AddListener(OnClickRegister);
        }

        if (logoutButton != null)
        {
            logoutButton.onClick.RemoveAllListeners();
            logoutButton.onClick.AddListener(OnClickLogout);
        }

        if (newGameButton != null)
        {
            newGameButton.onClick.RemoveAllListeners();
            newGameButton.onClick.AddListener(OnClickNewGame);
        }

        if (SaveSystemManager.Instance != null)
        {
            SaveSystemManager.Instance.OnSaveSystemMessage += HandleStatusMessage;
            SaveSystemManager.Instance.OnAccountChanged += HandleAccountChanged;
        }

        RefreshPanels();
    }

    private void OnDestroy()
    {
        if (SaveSystemManager.Instance != null)
        {
            SaveSystemManager.Instance.OnSaveSystemMessage -= HandleStatusMessage;
            SaveSystemManager.Instance.OnAccountChanged -= HandleAccountChanged;
        }
    }

    private void HandleStatusMessage(string msg)
    {
        if (statusMessageText != null)
        {
            statusMessageText.text = msg;
        }
    }

    private void HandleAccountChanged(string username)
    {
        RefreshPanels();
    }

    private void RefreshPanels()
    {
        bool isLoggedIn = SaveSystemManager.Instance != null &&
                          !string.IsNullOrEmpty(SaveSystemManager.Instance.CurrentLoggedInUser);

        if (authPanel != null) authPanel.SetActive(!isLoggedIn);
        if (saveSlotsPanel != null) saveSlotsPanel.SetActive(isLoggedIn);

        if (isLoggedIn)
        {
            if (loggedInUserText != null)
            {
                loggedInUserText.text = $"Account: {SaveSystemManager.Instance.CurrentLoggedInUser}";
            }

            if (newGameButton != null)
            {
                newGameButton.interactable = true;
            }

            if (newSaveNameInput != null)
            {
                newSaveNameInput.interactable = true;
                if (newSaveNameInput.placeholder is TMP_Text placeholderText)
                {
                    placeholderText.text = "Masukkan Nama Save Baru";
                }
            }

            RebuildSaveSlotsList();
        }
    }

    public void OnClickLogin()
    {
        if (SaveSystemManager.Instance == null) return;

        string user = usernameInput != null ? usernameInput.text : "";
        string pass = passwordInput != null ? passwordInput.text : "";

        if (SaveSystemManager.Instance.Login(user, pass))
        {
            if (passwordInput != null) passwordInput.text = "";
            RefreshPanels();
        }
    }

    public void OnClickRegister()
    {
        if (SaveSystemManager.Instance == null) return;

        string user = usernameInput != null ? usernameInput.text : "";
        string pass = passwordInput != null ? passwordInput.text : "";

        if (SaveSystemManager.Instance.RegisterAccount(user, pass))
        {
            if (passwordInput != null) passwordInput.text = "";
            RefreshPanels();
        }
    }

    public void OnClickLogout()
    {
        if (SaveSystemManager.Instance != null)
        {
            SaveSystemManager.Instance.Logout();
        }
        RefreshPanels();
    }

    public void OnClickNewGame()
    {
        if (SaveSystemManager.Instance == null || string.IsNullOrEmpty(SaveSystemManager.Instance.CurrentLoggedInUser))
            return;

        if (PortfolioManager.Instance != null)
        {
            PortfolioManager.Instance.RestoreState(
                PortfolioManager.Instance.startingCash,
                PortfolioManager.Instance.startingCash,
                new List<SaveSystemManager.SavedPositionData>(),
                new List<SaveSystemManager.SavedTransactionData>()
            );
        }

        if (DaySimulationManager.Instance != null)
        {
            DaySimulationManager.Instance.StartNewRandomRun();
        }

        string saveLabel = (newSaveNameInput != null && !string.IsNullOrWhiteSpace(newSaveNameInput.text))
            ? newSaveNameInput.text.Trim()
            : null;

        bool isSaved = SaveSystemManager.Instance.SaveGame(saveLabel, null);
        if (!isSaved)
        {
            Debug.LogWarning("[LoginSceneUI] Gagal membuat save baru.");
            return;
        }

        if (newSaveNameInput != null)
        {
            newSaveNameInput.text = "";
        }

        RebuildSaveSlotsList();

        if (loadSceneImmediatelyOnNewSave)
        {
            LoadTradingScene();
        }
    }

    public void RebuildSaveSlotsList()
    {
        if (saveSlotsContainer == null || saveSlotRowPrefab == null || SaveSystemManager.Instance == null)
            return;

        foreach (Transform child in saveSlotsContainer)
        {
            Destroy(child.gameObject);
        }

        int activeMaxDays = GetActiveMaxTradingDays();
        List<SaveSystemManager.PlayerSaveGameData> saves = SaveSystemManager.Instance.GetCurrentUserSaves();

        foreach (var save in saves)
        {
            // Migrasi otomatis save lama (50 hari) ke batas hari aktif (30 hari)
            save.maxTradingDays = activeMaxDays;
            int clampedDay = Mathf.Clamp(save.spoofedDay, 1, activeMaxDays);

            GameObject row = Instantiate(saveSlotRowPrefab, saveSlotsContainer);
            row.SetActive(true);

            Button loadBtn = row.GetComponentInChildren<Button>(true);
            TMP_Text[] allTexts = row.GetComponentsInChildren<TMP_Text>(true);
            List<TMP_Text> columnTexts = new List<TMP_Text>();

            foreach (var txt in allTexts)
            {
                if (loadBtn != null && txt.transform.IsChildOf(loadBtn.transform))
                    continue;
                columnTexts.Add(txt);
            }

            if (columnTexts.Count >= 3)
            {
                columnTexts[0].text = save.saveName;
                columnTexts[1].text = $"Day {clampedDay}/{activeMaxDays}";
                columnTexts[2].text = $"Rp {save.currentCash:N0}";
            }
            else if (columnTexts.Count > 0)
            {
                columnTexts[0].text = $"{save.saveName} — Day {clampedDay}/{activeMaxDays} | Cash: {save.currentCash:N0}";
            }

            if (loadBtn != null)
            {
                string capturedSaveId = save.saveId;
                loadBtn.onClick.RemoveAllListeners();
                loadBtn.onClick.AddListener(() =>
                {
                    if (SaveSystemManager.Instance.LoadGame(capturedSaveId))
                    {
                        if (DaySimulationManager.Instance != null)
                        {
                            DaySimulationManager.Instance.maxTradingDays = activeMaxDays;
                            DaySimulationManager.Instance.currentDay = Mathf.Clamp(DaySimulationManager.Instance.currentDay, 1, activeMaxDays);
                            DaySimulationManager.Instance.RefreshCurrentDay();
                        }
                        SaveSystemManager.Instance.SaveActiveGame();
                        LoadTradingScene();
                    }
                });
            }
        }

        if (saveSlotsContainer is RectTransform rect)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
        }
    }

    private void LoadTradingScene()
    {
        if (!string.IsNullOrWhiteSpace(tradingSceneName))
        {
            SceneManager.LoadScene(tradingSceneName);
        }
    }
}