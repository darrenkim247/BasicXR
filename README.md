# XR — On-Device Voice Command System for Meta Quest

A Unity XR application that runs OpenAI's Whisper speech-to-text model entirely **on-device** (no internet required) to enable natural wake-word detection and voice commands on the Meta Quest headset.

## Overview

This project integrates Whisper's ONNX models with Unity's Inference Engine to continuously listen for a configurable wake word ("Hey Immergo" by default), then transcribe and fuzzy-match the follow-up spoken command against a predefined command set — all without leaving the device.

## Features

- **On-device STT** — Whisper runs locally via Unity Inference Engine (CPU or GPU backend)
- **Wake word detection** — Continuously monitors audio for a configurable phrase using FuzzySharp similarity matching
- **Voice command matching** — Maps transcribed speech to app commands with configurable confidence thresholds
- **Audio chunk pooling** — Object-pooled `AudioClip` buffers minimize GC pressure on Quest
- **Frame-budgeted inference** — Inference is spread across frames to maintain 50–72 fps targets
- **Dynamic quality scaling** — `QuestPerformanceOptimizer` automatically reduces render quality during active transcription and restores it afterward
- **Silence detection** — Skips processing silent audio chunks to reduce CPU load

## Project Structure

```
Assets/
└── VoiceListenerWhisper/
    └── Scripts/
        ├── WhisperEngine.cs          # Core Whisper ONNX inference (encoder + dual-decoder pipeline)
        ├── AutoDocListener.cs        # Mic polling, chunk queuing, wake word & command dispatch
        ├── QuestPerformanceOptimizer.cs  # Dynamic render quality management
        ├── WavUtility.cs             # WAV file read/write helpers
        └── WakeWordTest.cs           # Standalone wake word test harness
Assets/
└── Packages/
    ├── FuzzySharp.2.0.2/            # Fuzzy string matching for wake word + command recognition
    └── Newtonsoft.Json.13.0.3/      # JSON deserialization for Whisper vocab
```

## How It Works

### Audio Pipeline

1. `AutoDocListener` starts the microphone in loopback mode (60s buffer at 16 kHz).
2. Every `chunkLengthSec` seconds of audio is extracted into a chunk.
3. Silent chunks (RMS below `silenceThreshold`) are discarded immediately.
4. Non-silent chunks are queued (max `maxQueueSize`) and handed to `WhisperEngine`.

### Whisper Inference

`WhisperEngine` runs four ONNX models loaded via Unity Inference Engine:
- **Log-mel spectrogram** — converts raw PCM to 80-band mel features
- **Audio encoder** — produces latent audio features (runs once per chunk)
- **Decoder pass 1** (`audioDecoder1`) — full-context decode with all prior tokens
- **Decoder pass 2** (`audioDecoder2`) — single-step decode using cached KV pairs

Inference is **frame-budgeted**: `ProcessInferenceStep()` is called at most once every `INFERENCE_INTERVAL` seconds (default 0.6s ≈ 1.7 steps/sec) so the render thread stays unblocked.

### Wake Word & Command Matching

After transcription, `AutoDocListener` uses **FuzzySharp** (`Fuzz.Ratio`) to compare the result against the configured wake word. If the similarity score exceeds `wakeWordConfidenceThreshold` (default 65/100), `OnWakeWordDetected()` fires. A configurable `wakeWordCooldown` prevents re-triggering.

### Performance Management

`QuestPerformanceOptimizer` monitors `AutoDocListener.GetActiveTranscriptions()` each frame. When transcription is active it applies aggressive quality presets (shadows off, LOD bias 0.05, texture quality quarter-res); when idle it restores the Quest-optimized baseline.

## Dependencies

| Package | Version | Purpose |
|---|---|---|
| Unity XR Interaction Toolkit | 3.0.8 | XR input & locomotion |
| Unity AR Foundation | — | AR subsystems |
| Unity XR Composition Layers | — | XR layer support |
| Unity Inference Engine | — | On-device ONNX inference |
| FuzzySharp | 2.0.2 | Fuzzy string matching |
| Newtonsoft.Json | 13.0.3 | Whisper vocab JSON parsing |
| TextMesh Pro | — | UI text rendering |

## Setup

### Requirements

- Unity 2022.3 LTS or newer
- Meta Quest 2 / Quest 3 (or Quest Link for PC testing)
- Android Build Support module installed

### Whisper Model Assets

The ONNX model files are not included in this repository due to size. Obtain the Whisper `tiny` or `base` ONNX split (encoder, decoder1, decoder2, log-mel spectrogram) and assign them in the Inspector on the `WhisperEngine` component:

- `Audio Decoder 1` → `audioDecoder1.onnx`
- `Audio Decoder 2` → `audioDecoder2.onnx`
- `Audio Encoder`   → `audioEncoder.onnx`
- `Log Mel Spectro` → `logMelSpectro.onnx`
- `Vocab Asset`     → `vocab.json`

### Scene Setup

1. Add a GameObject with `WhisperEngine` and assign all model assets.
2. Add a GameObject with `AutoDocListener` and link the `WhisperEngine` reference.
3. Optionally add `QuestPerformanceOptimizer` to the same or a separate GameObject.
4. Assign a `TMP_Text` component to `AutoDocListener.FeedbackText` for live transcription display.

## Configuration Reference

### AutoDocListener

| Field | Default | Description |
|---|---|---|
| `sampleRate` | 16000 | Microphone sample rate (Hz) |
| `chunkLengthSec` | 5 | Audio chunk duration (1–10s) |
| `silenceThreshold` | 0.05 | Amplitude below which a chunk is silent |
| `maxConcurrentTranscriptions` | 1 | Max parallel Whisper jobs |
| `enableWakeWordDetection` | true | Toggle wake word gating |
| `wakeWord` | "hey em ergo" | Phrase to listen for |
| `wakeWordConfidenceThreshold` | 65 | FuzzySharp score (0–100) required |
| `wakeWordCooldown` | 3s | Re-trigger lockout period |
| `maxQueueSize` | 5 | Chunk queue depth before dropping |
| `enableFileLogging` | false | Write transcription log to persistent storage |

### QuestPerformanceOptimizer

| Field | Default | Description |
|---|---|---|
| `targetFrameRate` | 72 | App target FPS |
| `reduceQualityDuringTranscription` | true | Auto-reduce quality when Whisper is running |
| `aggressiveOptimization` | false | Max performance at cost of visuals |
| `antiAliasing` | 0 | MSAA level (0 = off) |
| `shadowDistance` | 10 | Shadow draw distance (meters) |

## License

See individual package licenses in `Assets/Packages/`. Project source code is unlicensed — all rights reserved unless otherwise stated.
