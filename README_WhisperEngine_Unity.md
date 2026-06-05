# WhisperEngine Unity Integration

## Overview

This project integrates an ONNX Whisper speech-to-text model locally into Unity for real-time transcription. The system is specifically optimized for Meta Quest 2/3 devices, providing on-device speech recognition without requiring internet connectivity or external APIs.

### Key Components

- **WhisperEngine**: ONNX-based Whisper model inference engine
- **AutoDocListener**: Audio capture, chunking, and transcription management
- **QuestPerformanceOptimizer**: Unity quality settings optimization for Quest devices

### Architecture

```
Microphone → AudioChunk (5s) → AudioClip → WhisperEngine → Text Output
     ↓              ↓              ↓            ↓
AutoDocListener → Object Pool → ONNX Model → Transcription
```

## AutoDocListener Variables

### Audio Settings

| Variable | Default | Range | Effect on Performance |
|----------|---------|-------|----------------------|
| `sampleRate` | 16000 | 8000-48000 | **Higher = Better quality, more CPU** |
| `chunkLengthSec` | 5 | 1-10 | **Shorter = More responsive, more processing overhead** |
| `silenceThreshold` | 0.05 | 0.01-0.2 | **Higher = More chunks ignored (better FPS), lower accuracy** |

### Performance Settings

| Variable | Default | Range | Effect on Performance |
|----------|---------|-------|----------------------|
| `maxConcurrentTranscriptions` | 1 | 1-2 | **Higher = Faster but may cause stutters** |
| `frameTimeBudget` | 0.002 | 0.001-0.016 | **Lower = Smoother FPS, higher = faster transcription** |
| `transcriptionFrameInterval` | 1.5 | 0.1-1.0 | **Lower = More responsive, higher CPU load** |
| `maxQueueSize` | 5 | 3-10 | **Higher = More buffering, more memory usage** |

### Wake Word Settings

| Variable | Default | Range | Effect on Performance |
|----------|---------|-------|----------------------|
| `wakeWord` | "hey em ergo" | String | **No performance impact** |
| `enableWakeWordDetection` | true | Boolean | **Disabled = Less CPU (no fuzzy matching)** |
| `wakeWordConfidenceThreshold` | 65 | 50-90 | **Higher = More accurate, may miss variations** |
| `wakeWordCooldown` | 3 | 1-10 | **No performance impact** |

### Logging Settings

| Variable | Default | Effect on Performance |
|----------|---------|----------------------|
| `enableFileLogging` | false | **Enabled = +5-15% CPU (file I/O overhead)** |
| `enableTranscription` | true | **Disabled = No transcription processing** |

## WhisperEngine Variables

### Model Assets (Inspector)

| Variable | Effect on Performance |
|----------|----------------------|
| `audioDecoder1` | **Required ONNX model** |
| `audioDecoder2` | **Required ONNX model** |
| `audioEncoder` | **Required ONNX model** |
| `logMelSpectro` | **Required ONNX model** |
| `vocabAsset` | **Required JSON vocabulary** |

### Performance Constants

| Variable | Default | Effect on Performance |
|----------|---------|----------------------|
| `INFERENCE_INTERVAL` | 0.6s | **Lower = More responsive, higher CPU load** |
| `maxTokens` | 100 | **Higher = Longer transcriptions, more memory** |
| `maxSamples` | 30s | **Higher = Longer audio support, more memory** |

### Debug Settings

| Variable | Default | Effect on Performance |
|----------|---------|----------------------|
| `enableDebugLogs` | false | **Enabled = +2-5% CPU (string formatting overhead)** |

## QuestPerformanceOptimizer Variables

### Quest Performance Settings

| Variable | Default | Range | Effect on Performance |
|----------|---------|-------|----------------------|
| `enableQuestOptimization` | true | Boolean | **Disabled = Uses default Unity settings** |
| `reduceQualityDuringTranscription` | true | Boolean | **Enabled = Dynamic quality reduction during transcription** |
| `targetFrameRate` | 72 | 60-120 | **Higher = Smoother but more CPU/GPU load** |
| `aggressiveOptimization` | false | Boolean | **Enabled = Maximum performance, lowest visual quality** |

### Quality Settings

| Variable | Default | Range | Effect on Performance |
|----------|---------|-------|----------------------|
| `antiAliasing` | 0 | 0-4 | **Higher = Smoother edges, more GPU load** |
| `shadowDistance` | 10 | 5-50 | **Lower = Better performance, less realistic shadows** |
| `lodBias` | 0.3 | 0.1-1.0 | **Lower = More detail at distance, better performance** |
| `textureQuality` | 1 | 0-3 | **Higher = Lower quality, better performance** |
| `softParticles` | false | Boolean | **Enabled = More realistic particles, more GPU load** |
| `realtimeReflectionProbes` | false | Boolean | **Enabled = Real-time reflections, more GPU load** |

## Performance Impact Summary

### High CPU Usage Variables
1. **`transcriptionFrameInterval`** - Most critical for FPS
2. **`INFERENCE_INTERVAL`** - Controls Whisper processing frequency
3. **`frameTimeBudget`** - Limits CPU time per frame
4. **`enableFileLogging`** - File I/O overhead
5. **`enableDebugLogs`** - String formatting overhead

### High Memory Usage Variables
1. **`maxQueueSize`** - Audio chunk buffering
2. **`maxTokens`** - Whisper output buffer
3. **`maxSamples`** - Audio sample buffer
4. **`chunkLengthSec`** - Audio clip size

### FPS Optimization Priority
1. **Increase `transcriptionFrameInterval`** (1.5s → 2.0s)
2. **Increase `INFERENCE_INTERVAL`** (0.6s → 0.8s)
3. **Decrease `frameTimeBudget`** (0.002s → 0.001s)
4. **Increase `silenceThreshold`** (0.05 → 0.08)
5. **Disable `enableFileLogging`**
6. **Disable `enableDebugLogs`**

### Quest-Specific Optimizations
1. **Enable `aggressiveOptimization`** for maximum performance
2. **Set `antiAliasing = 0`** for best FPS
3. **Set `shadowDistance = 5`** for minimal shadow overhead
4. **Set `textureQuality = 2`** for lower texture memory usage

## Recommended Settings for Quest 2/3

### For 60+ FPS:
```csharp
// AutoDocListener
transcriptionFrameInterval = 1.5f
frameTimeBudget = 0.002f
silenceThreshold = 0.08f
enableFileLogging = false
enableDebugLogs = false

// WhisperEngine
INFERENCE_INTERVAL = 0.6f

// QuestPerformanceOptimizer
aggressiveOptimization = true
antiAliasing = 0
shadowDistance = 5
textureQuality = 2
```

### For Maximum Performance (45-50 FPS):
```csharp
// AutoDocListener
transcriptionFrameInterval = 2.0f
frameTimeBudget = 0.001f
silenceThreshold = 0.1f

// WhisperEngine
INFERENCE_INTERVAL = 0.8f
```

## How To Setup

### Prerequisites

1. **Unity Version**: 2022.3 LTS or newer
2. **Platform**: Meta Quest 2/3 (Android build target)
3. **Required Packages**:
   - Unity XR Interaction Toolkit
   - Unity InferenceEngine (OpenVINO)
   - TextMesh Pro
   - Newtonsoft.Json (via NuGet)

### Step 1: Import ONNX Models

1. **Download Whisper ONNX Models**:
   - `audioDecoder1.onnx`
   - `audioDecoder2.onnx` 
   - `audioEncoder.onnx`
   - `logMelSpectro.onnx`
   - `vocab.json` (vocabulary file)

2. **Place in Unity Project**:
   ```
   Assets/VoiceListenerWhisper/Models/
   ├── audioDecoder1.onnx
   ├── audioDecoder2.onnx
   ├── audioEncoder.onnx
   ├── logMelSpectro.onnx
   └── vocab.json
   ```

### Step 2: Create GameObject Setup

1. **Create Main GameObject**:
   ```
   GameObject "VoiceListenerSystem"
   ├── AutoDocListener (Script)
   ├── WhisperEngine (Script)
   └── QuestPerformanceOptimizer (Script)
   ```

2. **Create UI GameObject**:
   ```
   GameObject "TranscriptionUI"
   └── Text (TMP) "FeedbackText"
   ```

### Step 3: Configure WhisperEngine

1. **Assign Model Assets**:
   - Drag `audioDecoder1.onnx` to `Audio Decoder 1`
   - Drag `audioDecoder2.onnx` to `Audio Decoder 2`
   - Drag `audioEncoder.onnx` to `Audio Encoder`
   - Drag `logMelSpectro.onnx` to `Log Mel Spectro`
   - Drag `vocab.json` to `Vocab Asset`

2. **Verify Settings**:
   - `INFERENCE_INTERVAL = 0.6f`
   - `maxTokens = 100`
   - `maxSamples = 30 * 16000`

### Step 4: Configure AutoDocListener

1. **Audio Settings**:
   - `Sample Rate = 16000`
   - `Chunk Length Sec = 5` (or 8 for better performance)
   - `Silence Threshold = 0.05`

2. **Performance Settings**:
   - `Max Concurrent Transcriptions = 1`
   - `Frame Time Budget = 0.002`
   - `Transcription Frame Interval = 1.5`
   - `Max Queue Size = 5`

3. **Connect Components**:
   - Drag WhisperEngine GameObject to `Run Whisper`
   - Drag FeedbackText to `Feedback Text`

4. **Wake Word Settings**:
   - `Wake Word = "hey em ergo"`
   - `Enable Wake Word Detection = true`
   - `Wake Word Confidence Threshold = 65`

### Step 5: Configure QuestPerformanceOptimizer

1. **Quest Performance Settings**:
   - `Enable Quest Optimization = true`
   - `Reduce Quality During Transcription = true`
   - `Target Frame Rate = 72`
   - `Aggressive Optimization = false`

2. **Quality Settings**:
   - `Anti Aliasing = 0`
   - `Shadow Distance = 10`
   - `LOD Bias = 0.3`
   - `Texture Quality = 1`

### Step 6: Build Settings

1. **Player Settings**:
   ```
   Other Settings:
   - Scripting Backend: IL2CPP
   - Target Architectures: ARM64
   - Graphics APIs: OpenGLES3
   
   XR Settings:
   - Virtual Reality Supported: true
   - Oculus: true
   ```

2. **Quality Settings**:
   ```
   Quality Level 0 (Low):
   - Anti Aliasing: Disabled
   - Texture Quality: Half Res
   - Shadow Resolution: Low
   ```

### Step 7: Testing

1. **In Unity Editor**:
   - Press Play
   - Check console for initialization logs
   - Speak into microphone
   - Verify transcription appears in UI

2. **On Quest Device**:
   - Build and install APK
   - Grant microphone permissions
   - Test wake word: "hey em ergo"
   - Monitor FPS during transcription

### Troubleshooting

#### Common Issues:

1. **"WhisperEngine Not Initialized"**:
   - Check all ONNX models are assigned
   - Verify vocab.json is properly formatted

2. **"AudioClip is null"**:
   - Ensure microphone permissions are granted
   - Check sample rate matches (16000Hz)

3. **Low FPS During Transcription**:
   - Increase `transcriptionFrameInterval` to 2.0f
   - Enable `aggressiveOptimization` in QuestPerformanceOptimizer
   - Disable `enableFileLogging`

4. **No Transcription Output**:
   - Check `enableTranscription = true`
   - Verify `silenceThreshold` isn't too high
   - Ensure audio input is above silence threshold

#### Performance Optimization:

1. **For 60+ FPS**:
   ```csharp
   chunkLengthSec = 8
   transcriptionFrameInterval = 1.5f
   aggressiveOptimization = true
   ```

2. **For Maximum Performance**:
   ```csharp
   chunkLengthSec = 10
   transcriptionFrameInterval = 2.0f
   silenceThreshold = 0.1f
   ```

### File Structure

```
Assets/
├── VoiceListenerWhisper/
│   ├── Models/
│   │   ├── audioDecoder1.onnx
│   │   ├── audioDecoder2.onnx
│   │   ├── audioEncoder.onnx
│   │   ├── logMelSpectro.onnx
│   │   └── vocab.json
│   ├── Scripts/
│   │   ├── AutoDocListener.cs
│   │   ├── WhisperEngine.cs
│   │   └── QuestPerformanceOptimizer.cs
│   └── Prefabs/
│       └── VoiceListenerSystem.prefab
└── Scenes/
    └── MainScene.unity
```
