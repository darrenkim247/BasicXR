// WavUtility.cs by darktable, public domain, see https://gist.github.com/darktable/2317063
// Adapted for Unity 2020+
using UnityEngine;
using System.IO;
using System.Threading.Tasks;
using UnityEngine.Networking;

public static class WavUtility
{
    public static void Save(string filePath, float[] samples, int sampleRate = 16000)
    {
        byte[] wavData = ConvertToWav(samples, sampleRate);
        File.WriteAllBytes(filePath, wavData);
    }

    private static byte[] ConvertToWav(float[] samples, int sampleRate)
    {
        int byteCount = samples.Length * sizeof(short);
        int headerSize = 44;
        byte[] bytes = new byte[byteCount + headerSize];

        // WAV header
        int hz = sampleRate;
        short channels = 1;
        short bitsPerSample = 16;

        int fileSize = byteCount + headerSize - 8;

        using (MemoryStream stream = new MemoryStream(bytes))
        using (BinaryWriter writer = new BinaryWriter(stream))
        {
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(fileSize);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));

            // fmt chunk
            writer.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
            writer.Write(16); // Sub-chunk size
            writer.Write((short)1); // Audio format (PCM)
            writer.Write(channels);
            writer.Write(hz);
            writer.Write(hz * channels * bitsPerSample / 8); // Byte rate
            writer.Write((short)(channels * bitsPerSample / 8)); // Block align
            writer.Write(bitsPerSample);

            // data chunk
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            writer.Write(byteCount);

            // PCM data
            foreach (float sample in samples)
            {
                short intSample = (short)(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue);
                writer.Write(intSample);
            }
        }

        return bytes;
    }

    public static void FromAudioClip(AudioClip clip, string filepath, bool trim = true)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filepath));
        using (var fileStream = CreateEmpty(filepath))
        {
            ConvertAndWrite(fileStream, clip, trim);
            WriteHeader(fileStream, clip);
        }
    }

    static FileStream CreateEmpty(string filepath)
    {
        var fileStream = new FileStream(filepath, FileMode.Create);
        byte emptyByte = new byte();
        for (int i = 0; i < 44; i++)
        {
            fileStream.WriteByte(emptyByte);
        }
        return fileStream;
    }

    static void ConvertAndWrite(FileStream fileStream, AudioClip clip, bool trim)
    {
        float[] samples = new float[clip.samples];
        clip.GetData(samples, 0);

        short[] intData = new short[samples.Length];
        byte[] bytesData = new byte[samples.Length * 2];

        float rescaleFactor = 32767;
        for (int i = 0; i < samples.Length; i++)
        {
            intData[i] = (short)(samples[i] * rescaleFactor);
            byte[] byteArr = System.BitConverter.GetBytes(intData[i]);
            byteArr.CopyTo(bytesData, i * 2);
        }
        fileStream.Write(bytesData, 0, bytesData.Length);
    }

    static void WriteHeader(FileStream fileStream, AudioClip clip)
    {
        fileStream.Seek(0, SeekOrigin.Begin);

        var hz = clip.frequency;
        var channels = clip.channels;
        var samples = clip.samples;

        fileStream.Write(System.Text.Encoding.UTF8.GetBytes("RIFF"), 0, 4);
        fileStream.Write(System.BitConverter.GetBytes(fileStream.Length - 8), 0, 4);
        fileStream.Write(System.Text.Encoding.UTF8.GetBytes("WAVE"), 0, 4);
        fileStream.Write(System.Text.Encoding.UTF8.GetBytes("fmt "), 0, 4);
        fileStream.Write(System.BitConverter.GetBytes(16), 0, 4);
        fileStream.Write(System.BitConverter.GetBytes((ushort)1), 0, 2);
        fileStream.Write(System.BitConverter.GetBytes((ushort)channels), 0, 2);
        fileStream.Write(System.BitConverter.GetBytes(hz), 0, 4);
        fileStream.Write(System.BitConverter.GetBytes(hz * channels * 2), 0, 4);
        fileStream.Write(System.BitConverter.GetBytes((ushort)(channels * 2)), 0, 2);
        fileStream.Write(System.BitConverter.GetBytes((ushort)16), 0, 2);
        fileStream.Write(System.Text.Encoding.UTF8.GetBytes("data"), 0, 4);
        fileStream.Write(System.BitConverter.GetBytes(samples * channels * 2), 0, 4);
    }

    public static async Task<AudioClip> LoadAudioClipAsync(string path)
    {
        string url = "file://" + Path.GetFullPath(path);

        using (UnityWebRequest www = UnityWebRequestMultimedia.GetAudioClip(url, AudioType.WAV))
        {
            var request = www.SendWebRequest();

            while (!request.isDone)
                await Task.Delay(50);

            if (www.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError("Failed to load AudioClip: " + www.error);
                return null;
            }

            return DownloadHandlerAudioClip.GetContent(www);
        }
    }
}