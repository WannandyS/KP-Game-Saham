using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class QuizNotificationView : MonoBehaviour
{
    [Header("Notification UI References")]
    [Tooltip("Main notification message text (not the button labels)")]
    public TMP_Text messageText;

    [Tooltip("Button that opens the Quiz scene")]
    public Button openQuizButton;

    [Tooltip("Button that dismisses/closes this notification")]
    public Button closeButton;
}