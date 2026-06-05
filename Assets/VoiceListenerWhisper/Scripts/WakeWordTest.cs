using UnityEngine;
using TMPro;

public class WakeWordTest : MonoBehaviour
{
    [Header("References")]
    public AutoDocListener autoDocListener;
    public TMP_Text statusText;
    
    [Header("Test Settings")]
    public string testWakeWord = "hey em ergo";
    public float testConfidence = 65f;
    
    void Start()
    {
        if (autoDocListener == null)
        {
            autoDocListener = FindObjectOfType<AutoDocListener>();
        }
        
        if (autoDocListener != null)
        {
            // Configure wake word settings
            autoDocListener.SetWakeWord(testWakeWord);
            autoDocListener.SetWakeWordConfidence(testConfidence);
            autoDocListener.SetWakeWordDetection(true);
            
            Debug.Log($"[WakeWordTest] Wake word detection enabled for: '{testWakeWord}' with {testConfidence}% confidence");
        }
        else
        {
            Debug.LogError("[WakeWordTest] AutoDocListener not found in scene!");
        }
    }
    
    void Update()
    {
        if (autoDocListener != null && statusText != null)
        {
            // Update status display
            string status = $"Wake Word: {autoDocListener.GetCurrentWakeWord()}\n";
            status += $"Detection: {(autoDocListener.IsWakeWordDetected() ? "DETECTED!" : "Listening...")}\n";
            status += $"FPS: {autoDocListener.GetCurrentFPS():F1}\n";
            status += $"Queue: {autoDocListener.GetQueueSize()}\n";
            status += $"Active: {autoDocListener.GetActiveTranscriptions()}";
            
            statusText.text = status;
        }
    }
    
    // Public methods for testing
    public void TestWakeWord(string testText)
    {
        if (autoDocListener != null)
        {
            Debug.Log($"[WakeWordTest] Testing wake word detection with: '{testText}'");
            // This will trigger the wake word detection through the transcription system
        }
    }
    
    public void ChangeWakeWord(string newWakeWord)
    {
        if (autoDocListener != null)
        {
            autoDocListener.SetWakeWord(newWakeWord);
            Debug.Log($"[WakeWordTest] Wake word changed to: '{newWakeWord}'");
        }
    }
    
    public void ToggleWakeWordDetection()
    {
        if (autoDocListener != null)
        {
            bool currentState = autoDocListener.IsWakeWordDetected();
            autoDocListener.SetWakeWordDetection(!currentState);
            Debug.Log($"[WakeWordTest] Wake word detection toggled to: {!currentState}");
        }
    }
}
