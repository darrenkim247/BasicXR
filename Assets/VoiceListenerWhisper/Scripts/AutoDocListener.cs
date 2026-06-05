using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System;
using System.Linq;
using TMPro;

public class AutoDocListener : MonoBehaviour
{
    [Header("Audio Settings")]
    [Tooltip("Sample rate for audio recording. 16000Hz is optimal for speech recognition. Higher = better quality but more processing.")]
    public int sampleRate = 16000;
    
    [Tooltip("Length of each audio chunk in seconds. Shorter = more responsive but more processing overhead. Longer = less overhead but slower response.")]
    [Range(1, 10)]
    public int chunkLengthSec = 5;
    
    [Tooltip("Threshold for detecting silence. Higher = more chunks ignored (better performance), lower = more chunks processed (better accuracy).")]
    [Range(0.01f, 0.2f)]
    public float silenceThreshold = 0.05f;
    
    [Header("Performance Settings")]
    [Tooltip("Maximum number of transcriptions running simultaneously. 1 = most stable, 2+ = faster but may cause stutters.")]
    [Range(1, 2)]
    public int maxConcurrentTranscriptions = 1;
    
    [Tooltip("Time budget per frame for transcription processing. Lower = smoother FPS, higher = faster transcription.")]
    [Range(0.001f, 0.016f)]
    public float frameTimeBudget = 0.002f; // Very aggressive for 50-60fps target
    

    
    [Tooltip("Master switch for transcription. Disable to stop all transcription processing.")]
    public bool enableTranscription = true;
    
    [Tooltip("Interval between transcription processing frames. Lower = more responsive but more CPU load, higher = less load but slower response.")]
    [Range(0.1f, 1.0f)]
    public float transcriptionFrameInterval = 1.5f; // 1.5 second intervals for better FPS stability
    
    [Tooltip("Maximum number of audio chunks to queue before dropping. Higher = more buffering but more memory usage.")]
    [Range(3, 10)]
    public int maxQueueSize = 5;
    
    [Header("UI")]
    [Tooltip("Text component to display transcription results and status.")]
    public TMP_Text FeedbackText;
    
    [Header("Logging")]
    [Tooltip("Enable file logging. Disable for better performance.")]
    public bool enableFileLogging = false;
    
    [Tooltip("Folder name for saving transcription logs.")]
    public string saveFolder = "AudioChunks";
    
    [Header("Whisper Engine")]
    [Tooltip("Reference to the WhisperEngine component that handles speech-to-text conversion.")]
    public WhisperEngine runWhisper;
    
    [Header("Wake Word Settings")]
    [Tooltip("Phrase to detect as wake word. Must match exactly (case-insensitive).")]
    public string wakeWord = "hey em ergo";
    
    [Tooltip("Enable wake word detection. Disable to process all speech without wake word filtering.")]
    public bool enableWakeWordDetection = true;
    
    [Tooltip("Confidence threshold for wake word detection (0-100). Higher = more accurate but may miss variations, lower = more sensitive but may have false positives.")]
    [Range(50f, 90f)]
    public float wakeWordConfidenceThreshold = 65f;
    
    [Tooltip("Current wake word detection status. Read-only.")]
    public bool wakeWordDetected = false;
    
    [Tooltip("Cooldown period after wake word detection before listening again. Prevents multiple triggers.")]
    [Range(1f, 10f)]
    public float wakeWordCooldown = 3f;
    
    // Internal state
    private float lastWakeWordTime = 0f;
    private AudioClip recordingClip;
    private int lastSamplePosition = 0;
    private bool isRecording = false;
    private int chunkCounter = 0;
    
    // Performance management
    private Queue<AudioChunk> chunkQueue = new Queue<AudioChunk>();
    private List<TranscriptionJob> activeTranscriptions = new List<TranscriptionJob>();
    
    // Object pooling for AudioClips
    private Queue<AudioClip> audioClipPool = new Queue<AudioClip>();
    private const int POOL_SIZE = 10;
    
    // Logging
    private string logFilePath;
    private int lastTranscribedIndex = -1;
    
    // Performance monitoring
    private int frameCount = 0;
    private float fpsUpdateInterval = 1.0f; // Reduced logging frequency
    private float fpsTimer = 0f;
    private float currentFPS = 0f;
    private float lastFPS = 0f;
    private bool isTranscriptionActive = false;
    private int consecutiveFailures = 0;
    private float lastSuccessfulTranscription = 0f;
    private bool enableDebugLogs = false; // Master switch for debug logs
    
    // UI optimization
    private string pendingUIText = "";
    private bool uiUpdatePending = false;
    private float lastUIUpdateTime = 0f;
    private const float UI_UPDATE_INTERVAL = 0.5f; // Update UI every 500ms instead of every frame
    


    [System.Serializable]
    public class AudioChunk
    {
        public float[] samples;
        public int index;
        public float timestamp;
        public bool isSilent;
    }

    [System.Serializable]
    public class TranscriptionJob
    {
        public AudioChunk chunk;
        public AudioClip clip;
        public float startTime;
        public float timeout;
        public bool isComplete;
        public string result;
        public bool success;
    }

    void Start()
    {
        InitializeSystem();
        StartMicrophoneMonitor();
        StartCoroutine(PerformanceMonitor());
        

        
        // Start frame-budgeted transcription processing
        StartCoroutine(FrameBudgetedTranscription());
        
        // Start continuous queue processing
        StartCoroutine(ContinuousQueueProcessor());
        
        // Start UI update processing
        StartCoroutine(UIUpdateProcessor());
        

    }
    


    void InitializeSystem()
    {
        // Setup logging (only if enabled)
        if (enableFileLogging)
        {
        string fullPath = Path.Combine(Application.persistentDataPath, saveFolder);
        Directory.CreateDirectory(fullPath);
        logFilePath = Path.Combine(fullPath, "transcription_log.txt");
        File.WriteAllText(logFilePath, "Transcription Log\n------------------\n");
        }
        
        // Initialize object pool
        InitializeAudioClipPool();
        
        // Memory optimization for Quest
        System.GC.Collect();
        System.GC.WaitForPendingFinalizers();
        System.GC.Collect();
        
        Debug.Log("[AutoDocListener] System initialized for Quest optimization");
    }

    void InitializeAudioClipPool()
    {
        int chunkSize = sampleRate * chunkLengthSec;
        for (int i = 0; i < POOL_SIZE; i++)
        {
            var clip = AudioClip.Create($"pooled_chunk_{i}", chunkSize, 1, sampleRate, false);
            audioClipPool.Enqueue(clip);
        }
    }

    AudioClip GetPooledAudioClip()
    {
        // Clean up any null clips in the pool first
        while (audioClipPool.Count > 0 && audioClipPool.Peek() == null)
        {
            audioClipPool.Dequeue();
        }
        
        if (audioClipPool.Count > 0)
        {
            var clip = audioClipPool.Dequeue();
            if (clip != null)
            {
                return clip;
            }
        }
        
        // Create new if pool is empty or all clips are null
        int chunkSize = sampleRate * chunkLengthSec;
        return AudioClip.Create($"new_chunk_{Time.time}", chunkSize, 1, sampleRate, false);
    }

    void ReturnAudioClipToPool(AudioClip clip)
    {
        // Validate clip before returning to pool
        if (clip == null)
        {
            Debug.LogWarning("[AutoDocListener] Attempted to return null AudioClip to pool");
            return;
        }
        
        // Check if clip is still valid (not destroyed)
        if (clip.name == null)
        {
            Debug.LogWarning("[AutoDocListener] Attempted to return destroyed AudioClip to pool");
            return;
        }
        
        if (audioClipPool.Count < POOL_SIZE)
        {
            audioClipPool.Enqueue(clip);
        }
        else
        {
            // Destroy if pool is full
            if (clip != null)
            {
                DestroyImmediate(clip);
            }
        }
    }

    void StartMicrophoneMonitor()
    {
        if (Microphone.IsRecording(null))
            Microphone.End(null);

        recordingClip = Microphone.Start(null, true, 60, sampleRate);
        isRecording = true;
        lastSamplePosition = 0;
        chunkCounter = 0;

        Debug.Log($"[AutoDocListener] Microphone monitoring started - Device: {(Microphone.devices.Length > 0 ? Microphone.devices[0] : "None")}, Sample Rate: {sampleRate}, Chunk Length: {chunkLengthSec}s");
        StartCoroutine(PollAudioChunks());
    }

    IEnumerator PollAudioChunks()
    {
        int chunkSize = sampleRate * chunkLengthSec;
        float frameTimer = 0f;

        while (isRecording)
        {
            frameTimer += Time.deltaTime;
            
            // Check for new audio data every frame
            int currentPosition = Microphone.GetPosition(null);
            int samplesToRead = currentPosition - lastSamplePosition;
            if (samplesToRead < 0) samplesToRead += recordingClip.samples;

            if (samplesToRead >= chunkSize)
            {
                // Process chunk
                ProcessAudioChunk(chunkSize);
                frameTimer = 0f; // Reset timer after processing
            }

            yield return null;
        }
    }

    void ProcessAudioChunk(int chunkSize)
    {
        float[] samples = new float[chunkSize];
        recordingClip.GetData(samples, lastSamplePosition);

        // Calculate audio levels for debugging (optimized for performance)
        float maxLevel = 0f;
        float sum = 0f;
        bool isSilent = true;
        
        // Manual loop instead of LINQ for better performance
        for (int i = 0; i < samples.Length; i++)
        {
            float absValue = Mathf.Abs(samples[i]);
            if (absValue > maxLevel) maxLevel = absValue;
            sum += absValue;
            if (absValue >= silenceThreshold) isSilent = false;
        }
        
        float avgLevel = sum / samples.Length;
        
        // Only log every 50th chunk to reduce overhead (was every 10th)
        if (enableDebugLogs && chunkCounter % 50 == 0)
        {
            Debug.Log($"[AutoDocListener] Chunk #{chunkCounter}: max={maxLevel:F6}, avg={avgLevel:F6}, silent={isSilent}");
        }
        
        // Only process non-silent chunks to reduce load
        bool shouldProcess = !isSilent;
        
        if (shouldProcess)
        {
            // Check if queue is getting too large
            if (chunkQueue.Count >= maxQueueSize)
            {
                Debug.LogWarning($"[AutoDocListener] Queue full ({chunkQueue.Count}), dropping chunk #{chunkCounter}");
                chunkCounter++;
                lastSamplePosition = (lastSamplePosition + chunkSize) % recordingClip.samples;
                return;
            }
            
            var chunk = new AudioChunk
            {
                samples = samples,
                index = chunkCounter,
                timestamp = Time.time,
                isSilent = isSilent
            };

            chunkQueue.Enqueue(chunk);
            
            if (enableDebugLogs)
            {
                Debug.Log($"[AutoDocListener] Chunk #{chunkCounter} queued for transcription (silent: {isSilent}, queue: {chunkQueue.Count})");
            }
        }

        chunkCounter++;
        lastSamplePosition = (lastSamplePosition + chunkSize) % recordingClip.samples;
    }

    void ProcessTranscriptionQueue()
    {
        // Process one chunk at a time to avoid overwhelming the system
        if (chunkQueue.Count > 0 && activeTranscriptions.Count < maxConcurrentTranscriptions)
        {
            var chunk = chunkQueue.Dequeue();
            
            // Create transcription job
            var clip = GetPooledAudioClip();
            clip.SetData(chunk.samples, 0);
            
            var job = new TranscriptionJob
            {
                chunk = chunk,
                clip = clip,
                startTime = Time.time,
                timeout = 15f, // 15 second timeout for Quest (increased for stability)
                isComplete = false,
                result = "",
                success = false
            };
            
            activeTranscriptions.Add(job);
            
            // Start transcription on main thread
            StartCoroutine(ProcessTranscriptionJob(job));
            
            if (enableDebugLogs)
            {
                Debug.Log($"[AutoDocListener] Started transcription for queued chunk {chunk.index + 1} (Queue: {chunkQueue.Count}, Active: {activeTranscriptions.Count})");
            }
        }
    }

    IEnumerator ProcessTranscriptionJob(TranscriptionJob job)
    {
        if (enableDebugLogs)
        {
            Debug.Log($"[AutoDocListener] Starting transcription for chunk {job.chunk.index + 1}");
        }
        
        // Mark transcription as active for performance monitoring
        isTranscriptionActive = true;
        
        // Validate clip before using
        if (job.clip == null)
        {
            Debug.LogError($"[AutoDocListener] AudioClip is null for chunk {job.chunk.index + 1}");
            job.result = "";
            job.success = false;
            job.isComplete = true;
            isTranscriptionActive = false;
            consecutiveFailures++;
            activeTranscriptions.Remove(job);
            yield break;
        }
        
                    // Wait for WhisperEngine to be available (only one job can use it at a time)
            while (runWhisper.transcribe && activeTranscriptions.Count > 1)
            {
                if (enableDebugLogs)
                {
                    Debug.Log($"[AutoDocListener] Waiting for WhisperEngine to be available for chunk {job.chunk.index + 1}");
                }
                yield return new WaitForSeconds(0.1f);
            }
        
        // Reset whisper state only if we're the only active job
        if (activeTranscriptions.Count == 1)
        {
            runWhisper.ResetState();
            runWhisper.setOutPutString("");
        }
        
        // Start transcription (this runs on main thread)
        runWhisper.Initialize(job.clip);

            float timer = 0f;

        // Simplified processing - let the frame-budgeted system handle inference
        while (runWhisper.transcribe && timer < job.timeout)
            {
                timer += Time.deltaTime;
            
            // Validate clip is still valid
            if (job.clip == null)
            {
                Debug.LogError($"[AutoDocListener] AudioClip was destroyed during transcription for chunk {job.chunk.index + 1}");
                break;
            }
            
            // Check for completion
            if (!runWhisper.transcribe)
            {
                job.result = runWhisper.getOutPutString();
                job.success = !string.IsNullOrEmpty(job.result);
                Debug.Log($"[AutoDocListener] Transcription completed for chunk {job.chunk.index + 1}: {job.result}");
                break;
            }
            
                yield return null;
            }

        // Handle timeout
        if (timer >= job.timeout)
        {
            job.result = "";
            job.success = false;
            Debug.LogWarning($"[AutoDocListener] Transcription timeout for chunk {job.chunk.index + 1}");
        }
        
        // Complete the job
        job.isComplete = true;
        
        // Mark transcription as inactive
        isTranscriptionActive = false;
        
        // Process result
        ProcessTranscriptionResult(job);
        
        // Track success/failure for recovery
        if (job.success)
        {
            consecutiveFailures = 0;
            lastSuccessfulTranscription = Time.time;
        }
        else
        {
            consecutiveFailures++;
            Debug.LogWarning($"[AutoDocListener] Consecutive failures: {consecutiveFailures}");
            
            // If too many consecutive failures, reset the system
            if (consecutiveFailures >= 5)
            {
                Debug.LogError($"[AutoDocListener] Too many consecutive failures ({consecutiveFailures}), resetting system");
                ResetTranscriptionSystem();
            }
        }
        
        // Safely return clip to pool
        if (job.clip != null)
        {
            ReturnAudioClipToPool(job.clip);
        }
        
        // Remove from active list
        activeTranscriptions.Remove(job);
    }

    void ProcessTranscriptionResult(TranscriptionJob job)
    {
        if (job.chunk.index <= lastTranscribedIndex) return;

            string entry;
        if (job.success)
        {
            float processingTime = Time.time - job.startTime;
            entry = $"[{TimeStamp()}] Chunk {job.chunk.index + 1} [{processingTime:F1}s]: {job.result}\n";
            Debug.Log($"[AutoDocListener] Chunk {job.chunk.index + 1}: {job.result}");

            // Check for wake word if enabled
            if (enableWakeWordDetection && !string.IsNullOrEmpty(job.result))
            {
                CheckForWakeWord(job.result);
            }
            }
            else
            {
            entry = $"[{TimeStamp()}] Chunk {job.chunk.index + 1}: [Failed/Timeout]\n";
            Debug.LogWarning($"[AutoDocListener] Chunk {job.chunk.index + 1} failed");
        }

        // Write to file on background thread (only if enabled)
        if (enableFileLogging)
        {
            System.Threading.Tasks.Task.Run(() => File.AppendAllText(logFilePath, entry));
        }
        
        lastTranscribedIndex = job.chunk.index;
        
        // Queue UI update instead of updating immediately
        if (FeedbackText != null)
        {
            string displayText = $"Last: {job.result}";
            if (wakeWordDetected)
            {
                displayText += " [WAKE WORD DETECTED!]";
            }
            pendingUIText = displayText;
            uiUpdatePending = true;
        }
    }

    IEnumerator PerformanceMonitor()
    {
        while (true)
        {
            frameCount++;
            fpsTimer += Time.deltaTime;
            
            if (fpsTimer >= fpsUpdateInterval)
            {
                currentFPS = frameCount / fpsTimer;
                frameCount = 0;
                fpsTimer = 0f;
                
                // Log performance metrics (only if debug logs enabled)
                lastFPS = currentFPS;
                float timeSinceLastSuccess = Time.time - lastSuccessfulTranscription;
                if (enableDebugLogs)
                {
                    Debug.Log($"[AutoDocListener] FPS: {currentFPS:F1}, Queue: {chunkQueue.Count}, Active: {activeTranscriptions.Count}, Transcription: {isTranscriptionActive}, Failures: {consecutiveFailures}, TimeSinceLastSuccess: {timeSinceLastSuccess:F1}s");
                }
                
                // FPS-optimized: Warn and adjust if FPS drops significantly during transcription
                if (isTranscriptionActive && currentFPS < 50f)
                {
                    Debug.LogWarning($"[AutoDocListener] FPS dropped to {currentFPS:F1} during transcription - performance optimization needed");
                    
                    // More aggressively increase transcription interval to maintain smooth FPS
                    if (transcriptionFrameInterval < 2.0f)
                    {
                        transcriptionFrameInterval = Mathf.Min(transcriptionFrameInterval * 1.2f, 2.0f);
                        Debug.Log($"[AutoDocListener] Increased transcription interval to {transcriptionFrameInterval:F2}s to maintain smooth FPS");
                        
                        // Notify QuestPerformanceOptimizer that we're struggling
                        var optimizer = FindObjectOfType<QuestPerformanceOptimizer>();
                        if (optimizer != null)
                        {
                            Debug.Log("[AutoDocListener] Notifying QuestPerformanceOptimizer of performance issues");
                        }
                    }
                }
                else if (isTranscriptionActive && currentFPS > 65f && transcriptionFrameInterval > 1.5f)
                {
                    // Gradually reduce interval if performance is excellent
                    transcriptionFrameInterval = Mathf.Max(transcriptionFrameInterval * 0.99f, 1.5f);
                }
            }
            
            yield return new WaitForSeconds(fpsUpdateInterval);
        }
    }

    void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus)
        {
            PauseRecording();
        }
        else
        {
            ResumeRecording();
        }
    }

    void PauseRecording()
    {
        isRecording = false;
        Microphone.End(null);
        Debug.Log("[AutoDocListener] Recording paused");
    }

    void ResumeRecording()
    {
        StartMicrophoneMonitor();
        Debug.Log("[AutoDocListener] Recording resumed");
    }

    void OnApplicationQuit()
    {
        Cleanup();
    }

    void OnDestroy()
    {
        Cleanup();
    }

    void Cleanup()
    {
        isRecording = false;
        
        if (Microphone.IsRecording(null))
            Microphone.End(null);
            
        runWhisper?.CancelTranscription();
        
        // Clear object pool
        while (audioClipPool.Count > 0)
        {
            var clip = audioClipPool.Dequeue();
            if (clip != null && clip.name != null)
            {
                DestroyImmediate(clip);
            }
        }
        
        Debug.Log("[AutoDocListener] Cleanup completed");
    }

    // Public API
    public void SetTranscriptionEnabled(bool enabled)
    {
        enableTranscription = enabled;
        Debug.Log($"[AutoDocListener] Transcription {(enabled ? "enabled" : "disabled")}");
    }

    public void SetChunkLength(int seconds)
    {
        chunkLengthSec = Mathf.Clamp(seconds, 1, 10);
        Debug.Log($"[AutoDocListener] Chunk length set to {chunkLengthSec}s");
    }
    
    // Wake Word API Methods
    public void SetWakeWord(string newWakeWord)
    {
        wakeWord = newWakeWord;
        Debug.Log($"[AutoDocListener] Wake word set to: '{wakeWord}'");
    }
    
    public void SetWakeWordDetection(bool enabled)
    {
        enableWakeWordDetection = enabled;
        Debug.Log($"[AutoDocListener] Wake word detection {(enabled ? "enabled" : "disabled")}");
    }
    
    public void SetWakeWordConfidence(float confidence)
    {
        wakeWordConfidenceThreshold = Mathf.Clamp(confidence, 0f, 100f);
        Debug.Log($"[AutoDocListener] Wake word confidence threshold set to: {wakeWordConfidenceThreshold}%");
    }
    
    public bool IsWakeWordDetected() => wakeWordDetected;
    public string GetCurrentWakeWord() => wakeWord;

    public float GetCurrentFPS() => currentFPS;
    public int GetQueueSize() => chunkQueue.Count;
    public int GetActiveTranscriptions() => activeTranscriptions.Count;
    
    // Debug control
    public void SetDebugLogsEnabled(bool enabled)
    {
        enableDebugLogs = enabled;
        Debug.Log($"[AutoDocListener] Debug logs {(enabled ? "enabled" : "disabled")}");
    }
    
    // UI control
    public void SetUIUpdatesEnabled(bool enabled)
    {
        if (FeedbackText != null)
        {
            FeedbackText.enabled = enabled;
            if (!enabled)
            {
                FeedbackText.text = "";
                uiUpdatePending = false;
            }
        }
        Debug.Log($"[AutoDocListener] UI updates {(enabled ? "enabled" : "disabled")}");
    }
    
    // Logging control
    public void SetFileLoggingEnabled(bool enabled)
    {
        enableFileLogging = enabled;
        Debug.Log($"[AutoDocListener] File logging {(enabled ? "enabled" : "disabled")}");
    }
    


    string TimeStamp() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    
    // Reset transcription system when too many failures occur
    void ResetTranscriptionSystem()
    {
        Debug.Log("[AutoDocListener] Resetting transcription system...");
        
        // Cancel all active transcriptions
        runWhisper?.CancelTranscription();
        
        // Clear queues
        chunkQueue.Clear();
        activeTranscriptions.Clear();
        
        // Reset counters
        consecutiveFailures = 0;
        
        // Reset whisper engine
        runWhisper?.ResetState();
        
        Debug.Log("[AutoDocListener] Transcription system reset complete");
    }
    
    // Continuous queue processor - runs independently to process queued chunks
    IEnumerator ContinuousQueueProcessor()
    {
        while (true)
        {
            // Process queue if we have chunks and room for more transcriptions
            if (chunkQueue.Count > 0 && activeTranscriptions.Count < maxConcurrentTranscriptions && enableTranscription)
            {
                ProcessTranscriptionQueue();
            }
            else if (chunkQueue.Count > 0 && activeTranscriptions.Count >= maxConcurrentTranscriptions)
            {
                // Log when queue is waiting due to max concurrent limit
                Debug.Log($"[AutoDocListener] Queue waiting: {chunkQueue.Count} chunks queued, {activeTranscriptions.Count} active transcriptions (max: {maxConcurrentTranscriptions})");
            }
            
            // Check every 0.5 seconds for new chunks to process
            yield return new WaitForSeconds(0.5f);
        }
    }
    
    // Frame-budgeted transcription processing
    IEnumerator FrameBudgetedTranscription()
    {
        float frameTimer = 0f;
        float currentInterval = transcriptionFrameInterval;
        
        while (true)
        {
            frameTimer += Time.deltaTime;
            
            // Process transcription only during specific frames
            if (frameTimer >= currentInterval && activeTranscriptions.Count > 0)
            {
                // Process one inference step for the most recent active transcription
                var currentJob = activeTranscriptions[activeTranscriptions.Count - 1];
                if (currentJob != null && currentJob.clip != null && runWhisper != null && runWhisper.transcribe)
                {
                    // Process one inference step with frame budget protection
                    float frameStartTime = Time.realtimeSinceStartup;
                    bool inferenceProcessed = runWhisper.ProcessInferenceStep();
                    
                    if (inferenceProcessed)
                    {
                        // Check if transcription completed
                        if (!runWhisper.transcribe)
                        {
                            currentJob.result = runWhisper.getOutPutString();
                            currentJob.success = !string.IsNullOrEmpty(currentJob.result);
                            currentJob.isComplete = true;
                            
                            // Process result and cleanup
                            ProcessTranscriptionResult(currentJob);
                            ReturnAudioClipToPool(currentJob.clip);
                            activeTranscriptions.RemoveAt(activeTranscriptions.Count - 1);
                            
                            Debug.Log($"[AutoDocListener] Transcription completed for chunk {currentJob.chunk.index + 1}: {currentJob.result}");
                        }
                    }
                }
                
                // Clean up any null jobs
                for (int i = activeTranscriptions.Count - 1; i >= 0; i--)
                {
                    var job = activeTranscriptions[i];
                    if (job != null && job.clip == null)
                    {
                        Debug.LogWarning($"[AutoDocListener] Removing job with null clip for chunk {job.chunk.index + 1}");
                        activeTranscriptions.RemoveAt(i);
                    }
                }
                
                frameTimer = 0f; // Reset frame timer
            }
            
            yield return null;
        }
    }
    
    void CheckForWakeWord(string transcribedText)
    {
        // Check if we're still in cooldown period
        if (Time.time - lastWakeWordTime < wakeWordCooldown)
        {
            return;
        }
        
        // Use the existing MatchWakeWord function
        if (MatchWakeWord(transcribedText, wakeWord, wakeWordConfidenceThreshold))
        {
            wakeWordDetected = true;
            lastWakeWordTime = Time.time;
            
            Debug.Log($"[AutoDocListener] WAKE WORD DETECTED: '{wakeWord}' in text: '{transcribedText}'");
            
            // Trigger wake word event - you can add your custom logic here
            OnWakeWordDetected();
            
            // Reset the flag after a short delay
            StartCoroutine(ResetWakeWordFlag());
        }
    }
    
    void OnWakeWordDetected()
    {
        // Add your custom wake word response logic here
        // For example:
        // - Play a sound
        // - Show a visual indicator
        // - Trigger specific actions
        // - Start a different listening mode
        
        Debug.Log($"[AutoDocListener] Wake word '{wakeWord}' detected! Add your custom response logic here.");
        
        // Example: Queue UI update to show wake word was detected
        if (FeedbackText != null)
        {
            pendingUIText = $"Wake Word Detected: {wakeWord}";
            uiUpdatePending = true;
        }
    }
    
    IEnumerator ResetWakeWordFlag()
    {
        yield return new WaitForSeconds(2f); // Keep flag active for 2 seconds
        wakeWordDetected = false;
    }
    

    
    // Dedicated UI update processor to avoid frame drops
    IEnumerator UIUpdateProcessor()
    {
        while (true)
        {
            // Only update UI if there's pending text and enough time has passed
            if (uiUpdatePending && Time.time - lastUIUpdateTime >= UI_UPDATE_INTERVAL)
            {
                if (FeedbackText != null && !string.IsNullOrEmpty(pendingUIText))
                {
                    FeedbackText.text = pendingUIText;
                    lastUIUpdateTime = Time.time;
                    
                    if (enableDebugLogs)
                    {
                        Debug.Log($"[AutoDocListener] UI updated: {pendingUIText}");
                    }
                }
                uiUpdatePending = false;
            }
            
            // Wait for next update cycle
            yield return new WaitForSeconds(UI_UPDATE_INTERVAL);
        }
    }


    static bool MatchWakeWord(string userText, string wakeWord, float confidenceThreshold = 65f)
    {
        if (string.IsNullOrWhiteSpace(userText))
            return false;

        string bestMatch = null;
        int highestScore = 0;

        int score = FuzzySharp.Fuzz.Ratio(userText.ToLower(), wakeWord.ToLower());
        if (score > highestScore)
        {
            highestScore = score;
            bestMatch = wakeWord;
        }

        Debug.Log($"The best match is: {bestMatch} with a Highest Score of: {highestScore} (threshold: {confidenceThreshold})");

        if (highestScore >= confidenceThreshold) // FuzzySharp returns 0-100, so this is configurable similarity
            return true;
        else
            return false;
    }
}