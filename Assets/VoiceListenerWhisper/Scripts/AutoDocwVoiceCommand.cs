//AutoDocListener.cs(Corrected)
// Key fixes: reset lastSamplePosition and chunkCounter when restarting microphone after wake word, improved chunk logic.
/*
using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System;
using System.Linq;
using TMPro;

public class AutoDocListener : MonoBehaviour
{
    private static string[] possibleCommands = new[]
    {
        "open settings",
        "edit avatar",
        "show exercises today",
        "show exercises this week",
        "pause game",
        "exit application",
        "go back",
        "select item",
        "reload level"
    };

    public WhisperEngine runWhisper; // assign in Inspector
    public int sampleRate = 16000;
    public int chunkLengthSec = 5;
    public string saveFolder = "AudioChunks";
    public TMP_Text FeedbackText;
    private string wakeWord = "Hey Immergo";

    private int mainRecordDuration = 3; // Seconds for main recording (after "Hey Immergo")

    private AudioClip recordingClip;
    private int lastSamplePosition = 0;
    private List<(float[] samples, int index)> audioChunks = new List<(float[], int)>();
    private bool isRecording = false;
    private int chunkCounter = 0;
    private string logFilePath;
    private int lastTranscribedIndex = -1;

    void Start()
    {
        StartMicrophoneMonitor();
        string fullPath = Path.Combine(Application.persistentDataPath, saveFolder);
        Directory.CreateDirectory(fullPath);
        logFilePath = Path.Combine(fullPath, "transcription_log.txt");
        File.WriteAllText(logFilePath, "Transcription Log\n------------------\n");

        StartCoroutine(PollAudioChunks());
    }

    void StartMicrophoneMonitor()
    {
        // Always stop previous recording if any
        if (Microphone.IsRecording(null))
            Microphone.End(null);

        recordingClip = Microphone.Start(null, true, 60, sampleRate);
        isRecording = true;

        // --- CRITICAL: Reset buffer state when (re)starting mic ---
        lastSamplePosition = 0;
        // If you want to keep global chunk numbers, comment out next line;
        // Otherwise, uncomment to restart from Chunk 1 after each session:
        // chunkCounter = 0;
        // Optionally clear chunk buffers if you want only fresh session:
        // audioChunks.Clear();

        Debug.Log("Recording started...");
    }

    IEnumerator PollAudioChunks()
    {
        int chunkSize = sampleRate * chunkLengthSec;

        while (isRecording)
        {
            int currentPosition = Microphone.GetPosition(null);
            int samplesToRead = currentPosition - lastSamplePosition;
            if (samplesToRead < 0) samplesToRead += recordingClip.samples;

            if (samplesToRead >= chunkSize)
            {
                float[] samples = new float[chunkSize];
                recordingClip.GetData(samples, lastSamplePosition);

                // --- SKIP BLANK CHUNKS ---
                if (samples.All(x => Mathf.Abs(x) < 0.0001f))
                {
                    Debug.Log("Blank chunk, skipping...");
                    lastSamplePosition = (lastSamplePosition + chunkSize) % recordingClip.samples;
                    continue;
                }

                audioChunks.Add((samples, chunkCounter++));
                Debug.Log($"Captured chunk #{chunkCounter} ({chunkLengthSec}s)");
                lastSamplePosition = (lastSamplePosition + chunkSize) % recordingClip.samples;

                // Transcribe immediately
                var newChunk = new List<(float[], int)> { (samples, chunkCounter - 1) };
                StartCoroutine(TranscribeChunks(newChunk));
            }

            yield return null;
        }
    }

    IEnumerator TranscribeChunks(List<(float[] samples, int index)> chunks)
    {
        foreach (var (chunk, index) in chunks)
        {
            if (index <= lastTranscribedIndex) yield break; // Skip if already processed

            Debug.Log($"[DEBUG] Starting transcription for chunk {index + 1}");

            float chunkStartTime = index * chunkLengthSec;
            float chunkEndTime = chunkStartTime + chunkLengthSec;

            AudioClip clip = AudioClip.Create($"chunk_{index + 1}", chunk.Length, 1, sampleRate, false);
            clip.SetData(chunk, 0);

            runWhisper.ResetState();
            runWhisper.setOutPutString("");
            runWhisper.Initialize(clip);

            float timeout = 10f;
            float timer = 0f;

            while (runWhisper.transcribe && timer < timeout)
            {
                timer += Time.deltaTime;
                yield return null;
            }

            string result = runWhisper.getOutPutString();
            string entry;

            if (timer >= timeout)
            {
                Debug.LogWarning($"[DEBUG] Chunk {index + 1} timed out.");
                entry = $"[{TimeStamp()}] Chunk {index + 1} [{chunkStartTime:0.0}s?{chunkEndTime:0.0}s]: [Timed out]\n";
            }
            else
            {
                //Debug.Log($"[DEBUG] Chunk {index + 1} result: {result}");
                FeedbackText.text = $"[DEBUG] Chunk {index + 1} result: {result}";
                entry = $"[{TimeStamp()}] Chunk {index + 1} [{chunkStartTime:0.0}s?{chunkEndTime:0.0}s]: {result}\n";
                if (result.Contains("hey ", StringComparison.OrdinalIgnoreCase) || result.Contains("hey,", StringComparison.OrdinalIgnoreCase))
                {
                    // Find the index where "hey " starts (case-insensitive)
                    int startIndex = result.IndexOf("hey", StringComparison.OrdinalIgnoreCase);
                    if (startIndex < 0) startIndex = 0;
                    // Calculate the length to capture after "hey " (15 characters after the word "hey")
                    int lengthToCapture = Math.Min(15, result.Length - startIndex);
                    // Extract the substring
                    string extracted = result.Substring(startIndex, lengthToCapture);
                    if (MatchWakeWord(extracted, "hey immergo"))
                    {
                        Debug.Log("Trigger word triggered");
                        StartCoroutine(MainRecordingCoroutine());
                    }
                }
            }

            File.AppendAllText(logFilePath, entry);
            lastTranscribedIndex = index;
        }
    }

    IEnumerator MainRecordingCoroutine()
    {
        // --- STOP BACKGROUND ---
        isRecording = false;
        Debug.Log("Say Command...");
        AudioClip actionClip = Microphone.Start(null, false, mainRecordDuration, sampleRate);
        yield return new WaitForSeconds(mainRecordDuration);
        Microphone.End(null);

        runWhisper.ResetState();
        runWhisper.setOutPutString("");
        runWhisper.Initialize(actionClip);

        float timeout = 10f;
        float timer = 0f;

        while (runWhisper.transcribe && timer < timeout)
        {
            timer += Time.deltaTime;
            yield return null;
        }

        string result = runWhisper.getOutPutString();

        if (timer >= timeout)
        {
            Debug.LogWarning($"[DEBUG] Action Transcription timed out.");
        }
        else
        {
            string command = MatchCommand(result);
            Debug.Log($"[DEBUG] Action Transcription Command is: {command}");
        }
        // (Optional) Reset for re-listening after action
        yield return new WaitForSeconds(1.0f);

        // --- RESET BUFFER STATE BEFORE RESTARTING ---
        lastSamplePosition = 0;
        // Optionally, reset or increment chunkCounter as needed:
        // chunkCounter = 0;
        // Optionally, clear audioChunks if you want to discard old chunks:
        // audioChunks.Clear();

        StartMicrophoneMonitor();
        StartCoroutine(PollAudioChunks());
    }

    static bool MatchWakeWord(string userText, string wakeWord)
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

        Debug.Log($"The best match is: {bestMatch} with a Highest Score of: {highestScore}");

        if (highestScore >= 65) // FuzzySharp returns 0–100, so this is 65% similarity
            return true;
        else
            return false;
    }

    static string MatchCommand(string userText)
    {
        if (string.IsNullOrWhiteSpace(userText))
            return "No command recognized.";

        string bestMatch = null;
        int highestScore = 0;

        foreach (var command in possibleCommands)
        {
            int score = FuzzySharp.Fuzz.Ratio(userText.ToLower(), command.ToLower());
            if (score > highestScore)
            {
                highestScore = score;
                bestMatch = command;
            }
        }

        Debug.Log($"The best match is: {bestMatch} with a Highest Score of: {highestScore}");

        if (highestScore >= 60) // FuzzySharp returns 0–100, so this is 60% similarity
            return bestMatch ?? "No matching command found.";
        else
            return "No confident match found";
    }

    void OnApplicationQuit()
    {
        isRecording = false;
        Microphone.End(null);
        runWhisper.CancelTranscription();
        Debug.Log($"[DEBUG] Application quitting, audioChunks.Count = {audioChunks.Count}");
        string fullPath = Path.Combine(Application.persistentDataPath, saveFolder);
        Directory.CreateDirectory(fullPath);

        foreach (var (chunk, index) in audioChunks)
        {
            string filePath = Path.Combine(fullPath, $"chunk_{index + 1}.wav");
            WavUtility.Save(filePath, chunk, sampleRate);
            Debug.Log($"Saved: {filePath}");
        }

        Debug.Log($"Saved {audioChunks.Count} audio chunks to {fullPath}");
    }

    public List<(float[], int)> GetRecordedChunks() => audioChunks;

    string TimeStamp() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
} */