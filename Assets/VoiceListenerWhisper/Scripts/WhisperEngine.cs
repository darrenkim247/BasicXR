using System.Collections.Generic;
using UnityEngine;
using Unity.InferenceEngine;
using System.Text;
using Unity.Collections;
using Newtonsoft.Json;
using System.Diagnostics;
using System;
using System.Threading;

public class WhisperEngine : MonoBehaviour
{
    // ONNX model workers
    Worker decoder1, decoder2, encoder, spectrogram;
    Worker argmax;

    // Token management constants
    const int maxTokens = 100; // Maximum tokens to generate before stopping
    const int END_OF_TEXT = 50257; // Token that signals end of transcription
    const int START_OF_TRANSCRIPT = 50258; // Token that starts transcription
    const int ENGLISH = 50259; // Language token for English
    const int GERMAN = 50261; // Language token for German
    const int FRENCH = 50265; // Language token for French
    const int TRANSCRIBE = 50359; // Task token for transcription
    const int TRANSLATE = 50358; // Task token for translation
    const int NO_TIME_STAMPS = 50363; // Token to disable timestamps
    const int START_TIME = 50364; // Token to enable timestamps

    // Audio processing
    int numSamples; // Number of audio samples processed
    string[] tokens; // Vocabulary tokens loaded from JSON
    int tokenCount = 0; // Current number of tokens generated
    NativeArray<int> outputTokens = default; // Array to store generated tokens

    // Character encoding for Unicode handling
    int[] whiteSpaceCharacters = new int[256];

    // Tensor storage
    Tensor<float> encodedAudio = null; // Encoded audio features

    // State management
    public bool transcribe = false; // Master switch for transcription
    string outputString = ""; // Final transcribed text
    private bool isProcessing = false; // Prevents multiple simultaneous initializations

    // Audio constraints
    const int maxSamples = 30 * 16000; // Maximum 30 seconds at 16kHz

    // ONNX model assets (assign in Inspector)
    public ModelAsset audioDecoder1, audioDecoder2;
    public ModelAsset audioEncoder;
    public ModelAsset logMelSpectro;

    // Internal buffers for tokens and tensors
    Tensor<int> tokensTensor = null; // Tensor for current tokens
    Tensor<int> lastTokenTensor = null; // Tensor for last generated token
    Tensor<float> audioInput = null; // Tensor for input audio
    NativeArray<int> lastToken = default; // Array for last token

    // Cancellation support
    private CancellationTokenSource cancelTokenSource = null;
    
    // Performance optimization
    private bool isInitialized = false; // Initialization status
    private readonly object lockObject = new object(); // Thread safety
    private float lastInferenceTime = 0f; // Last inference step time
    private const float INFERENCE_INTERVAL = 0.6f; // ~1.7fps for 50-60fps target
    private bool enableDebugLogs = false; // Master switch for debug logs

    public void ResetState()
    {
        lock (lockObject)
        {
            DisposeBuffers();

            tokenCount = 3;
            transcribe = false;
            outputString = "";
            isProcessing = false; // Reset processing flag

            outputTokens = new NativeArray<int>(maxTokens, Allocator.Persistent);
            outputTokens[0] = START_OF_TRANSCRIPT;
            outputTokens[1] = ENGLISH;
            outputTokens[2] = TRANSCRIBE;
        }
    }

    public void Awake()
    {
        SetupWhiteSpaceShifts();
        GetTokens();

        // Try CPU backend first for Quest stability (prevents stutters)
        if (TryInitializeWithCPU())
        {
            UnityEngine.Debug.Log("[WhisperEngine] Initialized successfully with CPU backend for Quest stability");
        }
        else
        {
            // Fallback to GPU if CPU fails
            TryInitializeWithGPU();
        }
    }
    
    private bool TryInitializeWithCPU()
    {
        try
        {
            // Initialize with CPU backend for Quest stability
            decoder1 = new Worker(ModelLoader.Load(audioDecoder1), BackendType.CPU);
            decoder2 = new Worker(ModelLoader.Load(audioDecoder2), BackendType.CPU);

            FunctionalGraph graph = new FunctionalGraph();
            var input = graph.AddInput(DataType.Float, new DynamicTensorShape(1, 1, 51865));
            var amax = Functional.ArgMax(input, -1, false);
            var selectTokenModel = graph.Compile(amax);
            argmax = new Worker(selectTokenModel, BackendType.CPU);

            encoder = new Worker(ModelLoader.Load(audioEncoder), BackendType.CPU);
            spectrogram = new Worker(ModelLoader.Load(logMelSpectro), BackendType.CPU);

            outputTokens = new NativeArray<int>(maxTokens, Allocator.Persistent);

            outputTokens[0] = START_OF_TRANSCRIPT;
            outputTokens[1] = ENGLISH;
            outputTokens[2] = TRANSCRIBE;
            tokenCount = 3;
            
            isInitialized = true;
            UnityEngine.Debug.Log("[WhisperEngine] Initialized with CPU backend");
            return true;
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning($"[WhisperEngine] CPU initialization failed: {e.Message}, falling back to GPU");
            return false;
        }
    }
    
    private bool TryInitializeWithGPU()
    {
        try
        {
            // Initialize with GPU backend as fallback
            decoder1 = new Worker(ModelLoader.Load(audioDecoder1), BackendType.GPUCompute);
            decoder2 = new Worker(ModelLoader.Load(audioDecoder2), BackendType.GPUCompute);

            FunctionalGraph graph = new FunctionalGraph();
            var input = graph.AddInput(DataType.Float, new DynamicTensorShape(1, 1, 51865));
            var amax = Functional.ArgMax(input, -1, false);
            var selectTokenModel = graph.Compile(amax);
            argmax = new Worker(selectTokenModel, BackendType.GPUCompute);

            encoder = new Worker(ModelLoader.Load(audioEncoder), BackendType.GPUCompute);
            spectrogram = new Worker(ModelLoader.Load(logMelSpectro), BackendType.GPUCompute);

            outputTokens = new NativeArray<int>(maxTokens, Allocator.Persistent);

            outputTokens[0] = START_OF_TRANSCRIPT;
            outputTokens[1] = ENGLISH;
            outputTokens[2] = TRANSCRIBE;
            tokenCount = 3;
            
            isInitialized = true;
            UnityEngine.Debug.Log("[WhisperEngine] Initialized with GPU fallback");
            return true;
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogError($"[WhisperEngine] GPU initialization also failed: {e.Message}");
            return false;
        }
    }
    
    Awaitable m_Awaitable;

    public void CancelTranscription()
    {
        lock (lockObject)
        {
            transcribe = false;
            if (cancelTokenSource != null && !cancelTokenSource.IsCancellationRequested)
            {
                cancelTokenSource.Cancel();
                cancelTokenSource.Dispose();
                cancelTokenSource = null;
            }
            DisposeBuffers();
        }
    }

    // Main transcription method - runs on main thread
    public void Initialize(AudioClip audioClip)
    {
        if (!isInitialized)
        {
            UnityEngine.Debug.LogError("[WhisperEngine] Not initialized");
            return;
        }

        if (audioClip == null)
        {
            UnityEngine.Debug.LogError("[WhisperEngine] AudioClip is null");
            transcribe = false;
            return;
        }

        lock (lockObject)
        {
            // Prevent multiple simultaneous initializations
            if (isProcessing)
            {
                UnityEngine.Debug.LogWarning("[WhisperEngine] Already processing, skipping initialization");
                return;
            }
            
            isProcessing = true;
            DisposeBuffers();
            LoadAudio(audioClip);
            EncodeAudio();
            transcribe = true;

            cancelTokenSource = new CancellationTokenSource();
            var token = cancelTokenSource.Token;

            // Setup tokens and tensors
            if (outputTokens.IsCreated) outputTokens.Dispose();
            outputTokens = new NativeArray<int>(maxTokens, Allocator.Persistent);
            outputTokens[0] = START_OF_TRANSCRIPT;
            outputTokens[1] = ENGLISH;
            outputTokens[2] = TRANSCRIBE;
            tokenCount = 3;

            // Create tensor with maximum size to avoid reshaping issues
            tokensTensor = new Tensor<int>(new TensorShape(1, maxTokens));
            ComputeTensorData.Pin(tokensTensor);
            tokensTensor.dataOnBackend.Upload<int>(outputTokens, maxTokens);

            if (lastToken.IsCreated) lastToken.Dispose();
            lastToken = new NativeArray<int>(1, Allocator.Persistent); 
            lastToken[0] = NO_TIME_STAMPS;
            lastTokenTensor = new Tensor<int>(new TensorShape(1, 1), new[] { NO_TIME_STAMPS });
            
            lastInferenceTime = 0f;
        }
    }
    


    // Frame-budgeted inference step - called from Update or coroutine
    public bool ProcessInferenceStep()
    {
        if (!transcribe || !isInitialized) return false;
        
        // CPU-optimized frame rate protection
        if (Time.time - lastInferenceTime < INFERENCE_INTERVAL) // ~30fps for CPU stability
        {
            return false; // Not ready for next inference step
        }
        
        lastInferenceTime = Time.time;
        
        try
        {
            if (transcribe && tokenCount < (outputTokens.Length - 1) && 
                (cancelTokenSource == null || !cancelTokenSource.Token.IsCancellationRequested))
            {
                // Process one inference step
                ProcessInferenceStepInternal();
                return true;
            }
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning($"[WhisperEngine] Inference error: {e.Message}");
            transcribe = false;
        }
        
        return false;
    }
    
    private void ProcessInferenceStepInternal()
    {
        // This is the actual inference step - runs on main thread
        // Create a temporary tensor with the current token count for decoder1
        using (var currentTokensTensor = new Tensor<int>(new TensorShape(1, tokenCount)))
        {
            currentTokensTensor.dataOnBackend.Upload<int>(outputTokens, tokenCount);
            
            decoder1.SetInput("input_ids", currentTokensTensor);
            decoder1.SetInput("encoder_hidden_states", encodedAudio);
            decoder1.Schedule();

        }
        
        // All decoder1 PeekOutputs must be disposed after use
        using (var pkv0_dec_key = decoder1.PeekOutput("present.0.decoder.key") as Tensor<float>)
        using (var pkv0_dec_val = decoder1.PeekOutput("present.0.decoder.value") as Tensor<float>)
        using (var pkv1_dec_key = decoder1.PeekOutput("present.1.decoder.key") as Tensor<float>)
        using (var pkv1_dec_val = decoder1.PeekOutput("present.1.decoder.value") as Tensor<float>)
        using (var pkv2_dec_key = decoder1.PeekOutput("present.2.decoder.key") as Tensor<float>)
        using (var pkv2_dec_val = decoder1.PeekOutput("present.2.decoder.value") as Tensor<float>)
        using (var pkv3_dec_key = decoder1.PeekOutput("present.3.decoder.key") as Tensor<float>)
        using (var pkv3_dec_val = decoder1.PeekOutput("present.3.decoder.value") as Tensor<float>)
        using (var pkv0_enc_key = decoder1.PeekOutput("present.0.encoder.key") as Tensor<float>)
        using (var pkv0_enc_val = decoder1.PeekOutput("present.0.encoder.value") as Tensor<float>)
        using (var pkv1_enc_key = decoder1.PeekOutput("present.1.encoder.key") as Tensor<float>)
        using (var pkv1_enc_val = decoder1.PeekOutput("present.1.encoder.value") as Tensor<float>)
        using (var pkv2_enc_key = decoder1.PeekOutput("present.2.encoder.key") as Tensor<float>)
        using (var pkv2_enc_val = decoder1.PeekOutput("present.2.encoder.value") as Tensor<float>)
        using (var pkv3_enc_key = decoder1.PeekOutput("present.3.encoder.key") as Tensor<float>)
        using (var pkv3_enc_val = decoder1.PeekOutput("present.3.encoder.value") as Tensor<float>)
        {
            decoder2.SetInput("input_ids", lastTokenTensor);
            decoder2.SetInput("past_key_values.0.decoder.key", pkv0_dec_key);
            decoder2.SetInput("past_key_values.0.decoder.value", pkv0_dec_val);
            decoder2.SetInput("past_key_values.1.decoder.key", pkv1_dec_key);
            decoder2.SetInput("past_key_values.1.decoder.value", pkv1_dec_val);
            decoder2.SetInput("past_key_values.2.decoder.key", pkv2_dec_key);
            decoder2.SetInput("past_key_values.2.decoder.value", pkv2_dec_val);
            decoder2.SetInput("past_key_values.3.decoder.key", pkv3_dec_key);
            decoder2.SetInput("past_key_values.3.decoder.value", pkv3_dec_val);

            decoder2.SetInput("past_key_values.0.encoder.key", pkv0_enc_key);
            decoder2.SetInput("past_key_values.0.encoder.value", pkv0_enc_val);
            decoder2.SetInput("past_key_values.1.encoder.key", pkv1_enc_key);
            decoder2.SetInput("past_key_values.1.encoder.value", pkv1_enc_val);
            decoder2.SetInput("past_key_values.2.encoder.key", pkv2_enc_key);
            decoder2.SetInput("past_key_values.2.encoder.value", pkv2_enc_val);
            decoder2.SetInput("past_key_values.3.encoder.key", pkv3_enc_key);
            decoder2.SetInput("past_key_values.3.encoder.value", pkv3_enc_val);

            decoder2.Schedule();

            using (var logits = decoder2.PeekOutput("logits") as Tensor<float>)
            {
                argmax.Schedule(logits);
                using var t_Token = argmax.PeekOutput().ReadbackAndClone() as Tensor<int>;
                int index = t_Token[0];

                outputTokens[tokenCount] = lastToken[0];
                lastToken[0] = index;
                tokenCount++;
                
                // Update the tensor data without reshaping (tensor is already maxTokens size)
                if (tokenCount <= maxTokens)
                {
                    tokensTensor.dataOnBackend.Upload<int>(outputTokens, maxTokens);
                }
                else
                {
                    // If we've exceeded maxTokens, stop transcription
                    UnityEngine.Debug.LogWarning($"[WhisperEngine] Reached max tokens ({maxTokens}), stopping transcription");
                    transcribe = false;
                }
                
                lastTokenTensor.dataOnBackend.Upload<int>(lastToken, 1);

                if (index == END_OF_TEXT)
                {
                    transcribe = false;
                    if (enableDebugLogs)
                    {
                        UnityEngine.Debug.Log($"[WhisperEngine] Transcription completed. Final result: {outputString}");
                    }
                }
                else if (index < tokens.Length)
                {
                    string tokenText = GetUnicodeText(tokens[index]);
                    outputString += tokenText;
                    // Only log every 10th token to reduce overhead (was every 5th)
                    if (enableDebugLogs && tokenCount % 10 == 0)
                    {
                        UnityEngine.Debug.Log($"[WhisperEngine] Token {tokenCount}: {tokenText}");
                    }
                }
            }
        }
    }

    // Legacy async method for backward compatibility (but now just calls the sync version)
    public async void InitializeAsync(AudioClip audioClip)
    {
        Initialize(audioClip);
        await System.Threading.Tasks.Task.CompletedTask;
    }

    void LoadAudio(AudioClip audioClip)
    {
        if (audioClip == null)
        {
            UnityEngine.Debug.LogError("[WhisperEngine] Cannot load null AudioClip");
            return;
        }

        // Get actual sample count
        int actualSamples = audioClip.samples * audioClip.channels;

        // Clamp to maxSamples
        numSamples = Mathf.Min(maxSamples, actualSamples);

        // Allocate buffer of proper size
        var data = new float[numSamples];

        // Copy only what exists
        audioClip.GetData(data, 0);

        // Create tensor with padded data if needed
        float[] paddedData = new float[maxSamples];
        Array.Copy(data, paddedData, numSamples); // pad with 0s by default

        // Feed into model
        audioInput = new Tensor<float>(new TensorShape(1, maxSamples), paddedData);
    }
    


    void EncodeAudio()
    {
        spectrogram.Schedule(audioInput);

        if (encodedAudio != null)
        {
            encodedAudio.Dispose();
            encodedAudio = null;
        }

        using (var logmel = spectrogram.PeekOutput() as Tensor<float>)
        {
            encoder.Schedule(logmel);
            using (var temp = encoder.PeekOutput() as Tensor<float>)
            {
                // Copy data into a new tensor to own it
                var data = temp.ReadbackAndClone(); // returns a Tensor<float> you can own
                encodedAudio = data;
            }
        }
    }

    // Legacy method for backward compatibility
    async Awaitable InferenceStep()
    {
        ProcessInferenceStepInternal();
        await System.Threading.Tasks.Task.CompletedTask;
    }

    public void setOutPutString(string output) { outputString = output; }
    public string getOutPutString() { return outputString; }

    // Tokenizer
    public TextAsset vocabAsset; // JSON vocabulary file (assign in Inspector)
    void GetTokens()
    {
        var vocab = JsonConvert.DeserializeObject<Dictionary<string, int>>(vocabAsset.text);
        tokens = new string[vocab.Count];
        foreach (var item in vocab)
        {
            tokens[item.Value] = item.Key;
        }
    }

    string GetUnicodeText(string text)
    {
        var bytes = Encoding.GetEncoding("ISO-8859-1").GetBytes(ShiftCharacterDown(text));
        return Encoding.UTF8.GetString(bytes);
    }

    string ShiftCharacterDown(string text)
    {
        string outText = "";
        foreach (char letter in text)
        {
            outText += ((int)letter <= 256) ? letter : (char)whiteSpaceCharacters[(int)(letter - 256)];
        }
        return outText;
    }

    void SetupWhiteSpaceShifts()
    {
        for (int i = 0, n = 0; i < 256; i++)
        {
            if (IsWhiteSpace((char)i)) whiteSpaceCharacters[n++] = i;
        }
    }

    bool IsWhiteSpace(char c)
    {
        return !(('!' <= c && c <= '~') || ('\u00A0' <= c && c <= '\u00FF') || ('\u0100' <= c && c <= '\u017F'));
    }

    private void OnDestroy()
    {
        CancelTranscription();

        if (decoder1 != null) { decoder1.Dispose(); decoder1 = null; }
        if (decoder2 != null) { decoder2.Dispose(); decoder2 = null; }
        if (encoder != null) { encoder.Dispose(); encoder = null; }
        if (spectrogram != null) { spectrogram.Dispose(); spectrogram = null; }
        if (argmax != null) { argmax.Dispose(); argmax = null; }
        DisposeBuffers();
    }

    private void DisposeBuffers()
    {
        if (tokensTensor != null) { tokensTensor.Dispose(); tokensTensor = null; }
        if (lastTokenTensor != null) { lastTokenTensor.Dispose(); lastTokenTensor = null; }
        if (audioInput != null) { audioInput.Dispose(); audioInput = null; }
        if (encodedAudio != null) { encodedAudio.Dispose(); encodedAudio = null; }
        if (outputTokens.IsCreated) { outputTokens.Dispose(); }
        if (lastToken.IsCreated) { lastToken.Dispose(); }
    }
}