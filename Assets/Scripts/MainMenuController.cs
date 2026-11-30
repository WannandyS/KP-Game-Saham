using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class MainMenuController : MonoBehaviour
{
    [Header("Main Menu Buttons")]
    public Button tutorialButton;    
    public Button simulationButton;  

    [Header("Scene Tujuan")]
    public string tutorialSceneName = "Dashboard"; 
    public string simulationSceneName = "GameMode";  

    private void Start()
    {
        if (tutorialButton != null)
        {
            tutorialButton.onClick.RemoveAllListeners();
            tutorialButton.onClick.AddListener(() => SceneManager.LoadScene(tutorialSceneName));
        }

        if (simulationButton != null)
        {
            simulationButton.onClick.RemoveAllListeners();
            simulationButton.onClick.AddListener(OnClickSimulation);
        }

        UpdateMenuAccess();
    }

    private void OnEnable()
    {
        if (SaveSystemManager.Instance != null)
        {
            SaveSystemManager.Instance.OnTutorialCompleted += UpdateMenuAccess;
        }
        UpdateMenuAccess();
    }

    private void OnDisable()
    {
        if (SaveSystemManager.Instance != null)
        {
            SaveSystemManager.Instance.OnTutorialCompleted -= UpdateMenuAccess;
        }
    }

    public void UpdateMenuAccess()
    {
        bool isTutorialDone = SaveSystemManager.Instance != null &&
                              SaveSystemManager.Instance.IsTutorialCompleted;

        if (simulationButton != null)
        {
            simulationButton.interactable = isTutorialDone;
        }
    }

    private void OnClickSimulation()
    {
        if (SaveSystemManager.Instance != null && !SaveSystemManager.Instance.IsTutorialCompleted)
        {
            Debug.LogWarning("[MainMenu] Selesaikan tutorial terlebih dahulu sebelum masuk ke Simulation.");
            return;
        }

        SceneManager.LoadScene(simulationSceneName);
    }
}