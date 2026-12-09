using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

public class TutorialTrack : MonoBehaviour
{
    [Header("Daftar Popup Tutorial (Urut dari Pertama sampai Terakhir)")]
    [Tooltip("Masukkan TutorPopup sampai TutorPopup (8) secara berurutan.")]
    public List<GameObject> tutorialPopups = new List<GameObject>();

    [Header("Efek Latar Belakang Gelap")]
    [Tooltip("Panel Image hitam transparan full-screen yang berada tepat di belakang TutorPopup.")]
    public GameObject darkBackdropOverlay;

    [Tooltip("Jika true, otomatis membuat/mengatur warna gelap pada Dark Backdrop Overlay.")]
    public bool autoStyleBackdrop = true;
    public Color backdropColor = new Color(0f, 0f, 0f, 0.65f);

    [Header("Pengaturan Penyimpanan Status")]
    [Tooltip("Jika true, status selesai tersimpan permanen di akun & PlayerPrefs (tidak muncul lagi saat buat save baru).")]
    public bool saveCompletionPerAccount = true;

    private int currentStepIndex = -1;
    private bool isTutorialRunning = false;

    private void Start()
    {
        // Pastikan semua popup dan backdrop mati dulu di awal frame
        HideAllPopups();
        if (darkBackdropOverlay != null)
        {
            darkBackdropOverlay.SetActive(false);
        }

        // Cek apakah pemain sudah pernah menyelesaikan tutorial ini sebelumnya
        if (saveCompletionPerAccount && HasCompletedTutorialBefore())
        {
            return;
        }

        StartTutorial();
    }

    public void StartTutorial()
    {
        if (tutorialPopups == null || tutorialPopups.Count == 0)
        {
            Debug.LogWarning("[TutorialTrack] Daftar tutorialPopups masih kosong!");
            return;
        }

        SetupBackdropAndClickHandlers();

        if (darkBackdropOverlay != null)
        {
            darkBackdropOverlay.SetActive(true);
        }

        isTutorialRunning = true;
        currentStepIndex = 0;
        ShowStep(currentStepIndex);
    }

    public void AdvanceToNextStep()
    {
        if (!isTutorialRunning) return;

        // Matikan popup yang sedang tampil saat ini
        if (currentStepIndex >= 0 && currentStepIndex < tutorialPopups.Count && tutorialPopups[currentStepIndex] != null)
        {
            tutorialPopups[currentStepIndex].SetActive(false);
        }

        currentStepIndex++;

        // Jika masih ada popup berikutnya, tampilkan
        if (currentStepIndex < tutorialPopups.Count)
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
        for (int i = 0; i < tutorialPopups.Count; i++)
        {
            if (tutorialPopups[i] != null)
            {
                tutorialPopups[i].SetActive(i == index);
            }
        }
    }

    private void FinishTutorial()
    {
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
        if (tutorialPopups == null) return;

        foreach (GameObject popup in tutorialPopups)
        {
            if (popup != null)
            {
                popup.SetActive(false);
            }
        }
    }

    private void SetupBackdropAndClickHandlers()
    {
        // Pasang detektor klik pada latar belakang gelap (menangkap klik di luar popup sekaligus memblokir tombol di bawahnya)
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

            AttachClickForwarder(darkBackdropOverlay);
        }

        // Pasang juga detektor klik pada setiap popup agar klik di dalam kotak popup tetap lanjut ke step berikutnya
        foreach (GameObject popup in tutorialPopups)
        {
            if (popup != null)
            {
                AttachClickForwarder(popup);
            }
        }
    }

    private void AttachClickForwarder(GameObject target)
    {
        TutorialClickAdvance clicker = target.GetComponent<TutorialClickAdvance>();
        if (clicker == null)
        {
            clicker = target.AddComponent<TutorialClickAdvance>();
        }
        clicker.Initialize(this);
    }

    private string GetFallbackPrefsKey()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        string user = (SaveSystemManager.Instance != null && !string.IsNullOrEmpty(SaveSystemManager.Instance.CurrentLoggedInUser))
            ? SaveSystemManager.Instance.CurrentLoggedInUser
            : "guest";

        return $"TutorialDone_{sceneName}_{user}";
    }

    private bool HasCompletedTutorialBefore()
    {
        // 1. Cek dari database akun di SaveSystemManager (berlaku lintas semua save file milik akun tersebut)
        if (SaveSystemManager.Instance != null && SaveSystemManager.Instance.IsTutorialCompleted)
        {
            return true;
        }

        // 2. Fallback PlayerPrefs (jika scene dijalankan langsung tanpa lewat login)
        return PlayerPrefs.GetInt(GetFallbackPrefsKey(), 0) == 1;
    }

    private void MarkTutorialAsCompleted()
    {
        if (SaveSystemManager.Instance != null && !string.IsNullOrEmpty(SaveSystemManager.Instance.CurrentLoggedInUser))
        {
            SaveSystemManager.Instance.CompleteTutorial();
        }

        PlayerPrefs.SetInt(GetFallbackPrefsKey(), 1);
        PlayerPrefs.Save();
    }

    [ContextMenu("Reset Tutorial Status (Untuk Testing)")]
    public void ResetTutorialForTesting()
    {
        PlayerPrefs.DeleteKey(GetFallbackPrefsKey());
        PlayerPrefs.Save();
        Debug.Log("[TutorialTrack] Status tutorial di-reset untuk testing.");
    }
}

/// <summary>
/// Komponen pembantu otomatis untuk mendeteksi klik mouse/sentuhan di mana saja pada layer tutorial.
/// </summary>
public class TutorialClickAdvance : MonoBehaviour, IPointerClickHandler
{
    private TutorialTrack ownerTrack;

    public void Initialize(TutorialTrack track)
    {
        ownerTrack = track;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (ownerTrack != null)
        {
            ownerTrack.AdvanceToNextStep();
        }
    }
}