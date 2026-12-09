using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

public class TutorialTrack : MonoBehaviour
{
    [Serializable]
    public class TutorialStep
    {
        [Tooltip("GameObject popup tutorial untuk langkah ini.")]
        public GameObject popupObject;

        [Tooltip("Kosongkan jika pemain cukup klik di mana saja untuk lanjut. Isi dengan Button (misal RecapBtn) jika pemain harus menekan tombol tersebut untuk melanjutkan ke popup berikutnya.")]
        public Button requiredButtonToAdvance;
    }

    [Header("Tombol Replay Tutorial (Tanda Tanya)")]
    [Tooltip("Tarik TutorButton (tombol tanda tanya) ke sini agar pemain bisa memutar ulang tutorial dari awal kapan saja.")]
    public Button replayTutorialButton;

    [Header("Daftar Langkah Tutorial (Berurutan)")]
    public List<TutorialStep> tutorialSteps = new List<TutorialStep>();

    [Header("Efek Latar Belakang Gelap")]
    [Tooltip("Panel Image hitam transparan full-screen yang berada tepat di belakang TutorPopup.")]
    public GameObject darkBackdropOverlay;

    public bool autoStyleBackdrop = true;
    public Color backdropColor = new Color(0f, 0f, 0f, 0.65f);

    [Header("Penyimpanan Status Per Akun & Scene")]
    [Tooltip("Jika true, tutorial otomatis hanya muncul sekali saat pertama kali masuk scene (tidak muncul lagi saat buat save baru, kecuali tombol tanda tanya ditekan).")]
    public bool saveCompletionPerAccountAndScene = true;

    private int currentStepIndex = -1;
    private bool isTutorialRunning = false;
    private Button currentlyHookedButton;

    private void Awake()
    {
        if (replayTutorialButton != null)
        {
            replayTutorialButton.onClick.RemoveListener(ReplayTutorial);
            replayTutorialButton.onClick.AddListener(ReplayTutorial);
        }
    }

    private void Start()
    {
        HideAllPopups();
        if (darkBackdropOverlay != null)
        {
            darkBackdropOverlay.SetActive(false);
        }

        if (saveCompletionPerAccountAndScene && HasCompletedTutorialBefore())
        {
            return;
        }

        StartTutorial();
    }

    private void OnDestroy()
    {
        UnhookCurrentButton();

        if (replayTutorialButton != null)
        {
            replayTutorialButton.onClick.RemoveListener(ReplayTutorial);
        }
    }

    /// <summary>
    /// Memutar ulang seluruh rangkaian tutorial dari langkah pertama sampai terakhir.
    /// </summary>
    public void ReplayTutorial()
    {
        UnhookCurrentButton();
        HideAllPopups();
        StartTutorial();
    }

    public void StartTutorial()
    {
        if (tutorialSteps == null || tutorialSteps.Count == 0)
        {
            Debug.LogWarning("[TutorialTrack] Daftar tutorialSteps masih kosong!");
            return;
        }

        SetupBackdropAndClickHandlers();

        isTutorialRunning = true;
        currentStepIndex = 0;
        ShowStep(currentStepIndex);
    }

    public void AdvanceToNextStep()
    {
        if (!isTutorialRunning) return;

        UnhookCurrentButton();

        if (currentStepIndex >= 0 && currentStepIndex < tutorialSteps.Count)
        {
            GameObject currentPopup = tutorialSteps[currentStepIndex].popupObject;
            if (currentPopup != null)
            {
                currentPopup.SetActive(false);
            }
        }

        currentStepIndex++;

        if (currentStepIndex < tutorialSteps.Count)
        {
            ShowStep(currentStepIndex);
        }
        else
        {
            FinishTutorial();
        }
    }

    private void ShowStep(int index)
    {
        for (int i = 0; i < tutorialSteps.Count; i++)
        {
            if (tutorialSteps[i].popupObject != null)
            {
                tutorialSteps[i].popupObject.SetActive(i == index);
            }
        }

        TutorialStep activeStep = tutorialSteps[index];
        bool waitForSpecificButton = activeStep.requiredButtonToAdvance != null;

        if (darkBackdropOverlay != null)
        {
            darkBackdropOverlay.SetActive(true);
            Image bgImage = darkBackdropOverlay.GetComponent<Image>();
            if (bgImage != null)
            {
                bgImage.raycastTarget = !waitForSpecificButton;
            }
        }

        if (waitForSpecificButton)
        {
            currentlyHookedButton = activeStep.requiredButtonToAdvance;
            currentlyHookedButton.onClick.RemoveListener(HandleRequiredButtonClicked);
            currentlyHookedButton.onClick.AddListener(HandleRequiredButtonClicked);
        }
    }

    private void HandleRequiredButtonClicked()
    {
        AdvanceToNextStep();
    }

    private void UnhookCurrentButton()
    {
        if (currentlyHookedButton != null)
        {
            currentlyHookedButton.onClick.RemoveListener(HandleRequiredButtonClicked);
            currentlyHookedButton = null;
        }
    }

    private void FinishTutorial()
    {
        UnhookCurrentButton();
        isTutorialRunning = false;
        currentStepIndex = -1;

        HideAllPopups();

        if (darkBackdropOverlay != null)
        {
            darkBackdropOverlay.SetActive(false);
        }

        MarkTutorialAsCompleted();
    }

    private void HideAllPopups()
    {
        if (tutorialSteps == null) return;

        foreach (TutorialStep step in tutorialSteps)
        {
            if (step != null && step.popupObject != null)
            {
                step.popupObject.SetActive(false);
            }
        }
    }

    private void SetupBackdropAndClickHandlers()
    {
        if (darkBackdropOverlay != null)
        {
            Image bgImage = darkBackdropOverlay.GetComponent<Image>();
            if (bgImage == null)
            {
                bgImage = darkBackdropOverlay.AddComponent<Image>();
            }

            bgImage.raycastTarget = true;
            if (autoStyleBackdrop)
            {
                bgImage.color = backdropColor;
            }

            AttachClickForwarder(darkBackdropOverlay, isBackdrop: true);
        }

        for (int i = 0; i < tutorialSteps.Count; i++)
        {
            TutorialStep step = tutorialSteps[i];
            if (step != null && step.popupObject != null)
            {
                AttachClickForwarder(step.popupObject, isBackdrop: false);
            }
        }
    }

    private void AttachClickForwarder(GameObject target, bool isBackdrop)
    {
        TutorialClickAdvance clicker = target.GetComponent<TutorialClickAdvance>();
        if (clicker == null)
        {
            clicker = target.AddComponent<TutorialClickAdvance>();
        }
        clicker.Initialize(this, isBackdrop);
    }

    public bool CanAdvanceByGenericClick()
    {
        if (!isTutorialRunning || currentStepIndex < 0 || currentStepIndex >= tutorialSteps.Count)
            return false;

        return tutorialSteps[currentStepIndex].requiredButtonToAdvance == null;
    }

    private string GetCompletionPrefsKey()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        string user = (SaveSystemManager.Instance != null && !string.IsNullOrEmpty(SaveSystemManager.Instance.CurrentLoggedInUser))
            ? SaveSystemManager.Instance.CurrentLoggedInUser.Trim().ToLowerInvariant()
            : "guest";

        return $"TutorialDone_{user}_{sceneName}";
    }

    private bool HasCompletedTutorialBefore()
    {
        return PlayerPrefs.GetInt(GetCompletionPrefsKey(), 0) == 1;
    }

    private void MarkTutorialAsCompleted()
    {
        PlayerPrefs.SetInt(GetCompletionPrefsKey(), 1);
        PlayerPrefs.Save();
    }

    [ContextMenu("Reset Tutorial Status Scene Ini (Untuk Testing)")]
    public void ResetTutorialForTesting()
    {
        PlayerPrefs.DeleteKey(GetCompletionPrefsKey());
        PlayerPrefs.Save();
        Debug.Log($"[TutorialTrack] Status tutorial untuk '{GetCompletionPrefsKey()}' berhasil di-reset.");
    }
}

public class TutorialClickAdvance : MonoBehaviour, IPointerClickHandler
{
    private TutorialTrack ownerTrack;
    private bool isBackdropLayer;

    public void Initialize(TutorialTrack track, bool isBackdrop)
    {
        ownerTrack = track;
        isBackdropLayer = isBackdrop;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (ownerTrack != null && ownerTrack.CanAdvanceByGenericClick())
        {
            ownerTrack.AdvanceToNextStep();
        }
    }
}