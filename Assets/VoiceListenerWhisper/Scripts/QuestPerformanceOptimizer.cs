using UnityEngine;

public class QuestPerformanceOptimizer : MonoBehaviour
{
    [Header("Quest Performance Settings")]
    [Tooltip("Master switch for Quest optimizations. Disable to use default Unity settings.")]
    public bool enableQuestOptimization = true;
    
    [Tooltip("Dynamically reduce quality when transcription is active. Improves FPS during speech processing.")]
    public bool reduceQualityDuringTranscription = true;
    
    [Tooltip("Target frame rate for Quest. 72fps for Quest 2, 90fps for Quest 3. Higher = smoother but more CPU/GPU load.")]
    [Range(60, 120)]
    public float targetFrameRate = 72f;
    
    [Tooltip("Enable for maximum performance at cost of visual quality. Use when FPS drops below 60.")]
    public bool aggressiveOptimization = false;
    
    [Header("Quality Settings")]
    [Tooltip("Anti-aliasing level. 0 = none (best performance), 2 = 2x MSAA, 4 = 4x MSAA. Higher = smoother edges but more GPU load.")]
    [Range(0, 4)]
    public int antiAliasing = 0;
    
    [Tooltip("Maximum distance for shadows. Lower = better performance, higher = more realistic shadows.")]
    [Range(5, 50)]
    public float shadowDistance = 10f;
    
    [Tooltip("Level of Detail bias. Lower = more detailed objects at distance (better performance), higher = less detail (worse performance).")]
    [Range(0.1f, 1.0f)]
    public float lodBias = 0.3f;
    
    [Tooltip("Texture quality. 0 = full resolution, 1 = half resolution, 2 = quarter resolution. Higher = lower quality but better performance.")]
    [Range(0, 3)]
    public int textureQuality = 1;
    
    [Tooltip("Enable soft particles. Disable for better performance.")]
    public bool softParticles = false;
    
    [Tooltip("Enable real-time reflection probes. Disable for better performance.")]
    public bool realtimeReflectionProbes = false;
    
    // Internal tracking
    private AutoDocListener autoDocListener;
    private bool originalSettingsApplied = false;
    private int originalAntiAliasing;
    private float originalShadowDistance;
    private float originalLodBias;
    private int originalTextureQuality;
    private bool originalSoftParticles;
    private bool originalRealtimeReflectionProbes;
    private bool enableDebugLogs = false; // Master switch for debug logs
    
    void Start()
    {
        if (enableQuestOptimization)
        {
            ApplyQuestOptimizations();
        }
        
        // Find AutoDocListener to monitor transcription state
        autoDocListener = FindObjectOfType<AutoDocListener>();
    }
    
    private bool transcriptionOptimizationsApplied = false;
    
    void Update()
    {
        if (reduceQualityDuringTranscription && autoDocListener != null)
        {
            // Check if transcription is active and reduce quality further
            bool hasActiveTranscriptions = autoDocListener.GetActiveTranscriptions() > 0;
            float currentFPS = autoDocListener.GetCurrentFPS();
            
            // Only apply/restore optimizations when state changes to avoid constant updates
            if (hasActiveTranscriptions && !transcriptionOptimizationsApplied)
            {
                ApplyTranscriptionOptimizations();
                transcriptionOptimizationsApplied = true;
                if (enableDebugLogs)
                {
                    Debug.Log($"[QuestPerformanceOptimizer] Transcription started - FPS: {currentFPS:F1}");
                }
            }
            else if (!hasActiveTranscriptions && transcriptionOptimizationsApplied)
            {
                RestoreQuestOptimizations();
                transcriptionOptimizationsApplied = false;
                if (enableDebugLogs)
                {
                    Debug.Log($"[QuestPerformanceOptimizer] Transcription stopped - FPS: {currentFPS:F1}");
                }
            }
        }
    }
    
    void ApplyQuestOptimizations()
    {
        // Set target frame rate
        Application.targetFrameRate = (int)targetFrameRate;
        QualitySettings.vSyncCount = 0; // Disable VSync for better frame timing control
        
        // Store original settings for restoration
        if (!originalSettingsApplied)
        {
            originalAntiAliasing = QualitySettings.antiAliasing;
            originalShadowDistance = QualitySettings.shadowDistance;
            originalLodBias = QualitySettings.lodBias;
            originalTextureQuality = QualitySettings.globalTextureMipmapLimit;
            originalSoftParticles = QualitySettings.softParticles;
            originalRealtimeReflectionProbes = QualitySettings.realtimeReflectionProbes;
            originalSettingsApplied = true;
        }
        
        // Apply Quest-specific optimizations
        QualitySettings.antiAliasing = antiAliasing;
        QualitySettings.shadowDistance = shadowDistance;
        QualitySettings.lodBias = lodBias;
        QualitySettings.globalTextureMipmapLimit = textureQuality;
        QualitySettings.softParticles = softParticles;
        QualitySettings.realtimeReflectionProbes = realtimeReflectionProbes;
        
        // Additional Quest optimizations
        QualitySettings.pixelLightCount = 1; // Limit pixel lights for better performance
        QualitySettings.shadowResolution = ShadowResolution.Low; // Low resolution shadows
        QualitySettings.shadowCascades = 0; // No shadow cascades
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable; // Disable anisotropic filtering
        
        // Apply aggressive optimizations if enabled
        if (aggressiveOptimization)
        {
            QualitySettings.shadowDistance = Mathf.Min(shadowDistance, 5f); // Very short shadow distance
            QualitySettings.lodBias = Mathf.Min(lodBias, 0.1f); // Very low LOD bias
            QualitySettings.globalTextureMipmapLimit = Mathf.Max(textureQuality, 2); // Lower texture quality
            QualitySettings.antiAliasing = 0; // No anti-aliasing
            QualitySettings.pixelLightCount = 0; // No pixel lights
        }
        
        if (enableDebugLogs)
        {
            Debug.Log($"[QuestPerformanceOptimizer] Applied Quest optimizations (Aggressive: {aggressiveOptimization})");
        }
    }
    
    void ApplyTranscriptionOptimizations()
    {
        // Force aggressive quality reduction during transcription to free up CPU for Whisper processing
        QualitySettings.antiAliasing = 0; // Disable anti-aliasing during transcription
        QualitySettings.shadowDistance = 3f; // Very short shadows during transcription
        QualitySettings.lodBias = 0.05f; // Very low LOD during transcription
        QualitySettings.globalTextureMipmapLimit = 3; // Lowest texture quality during transcription
        QualitySettings.pixelLightCount = 0; // Disable pixel lights during transcription
        QualitySettings.shadowResolution = ShadowResolution.Low; // Low shadow resolution
        QualitySettings.shadowCascades = 0; // No shadow cascades
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable; // Disable anisotropic filtering
        
        // Coordinate with AutoDocListener's performance monitoring
        if (enableDebugLogs)
        {
            if (autoDocListener != null)
            {
                float currentFPS = autoDocListener.GetCurrentFPS();
                Debug.Log($"[QuestPerformanceOptimizer] Applied aggressive transcription optimizations (FPS: {currentFPS:F1})");
            }
            else
            {
                Debug.Log("[QuestPerformanceOptimizer] Applied aggressive transcription optimizations");
            }
        }
    }
    
    void RestoreQuestOptimizations()
    {
        // Restore to Quest-optimized settings (not original) when transcription stops
        QualitySettings.antiAliasing = antiAliasing;
        QualitySettings.shadowDistance = shadowDistance;
        QualitySettings.lodBias = lodBias;
        QualitySettings.globalTextureMipmapLimit = textureQuality;
        QualitySettings.pixelLightCount = 1;
    }
    
    void OnDestroy()
    {
        // Restore original settings when component is destroyed
        if (originalSettingsApplied)
        {
            QualitySettings.antiAliasing = originalAntiAliasing;
            QualitySettings.shadowDistance = originalShadowDistance;
            QualitySettings.lodBias = originalLodBias;
            QualitySettings.globalTextureMipmapLimit = originalTextureQuality;
            QualitySettings.softParticles = originalSoftParticles;
            QualitySettings.realtimeReflectionProbes = originalRealtimeReflectionProbes;
        }
    }
}
