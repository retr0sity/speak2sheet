using UnityEngine;

/// <summary>The microphone as a stream of samples, read block by block.</summary>
public sealed class MicrophoneFeed
{
    private const int BufferSeconds = 10; // more than any pause between two frames

    private readonly int sampleRate;
    private AudioClip clip;
    private int position;

    public MicrophoneFeed(int sampleRate) => this.sampleRate = sampleRate;

    public static bool IsAvailable => Microphone.devices.Length > 0;

    /// <summary>False when it was never started, or when the microphone was unplugged.</summary>
    public bool IsRunning => clip != null && Microphone.IsRecording(null);

    public void Start()
    {
        Stop();
        clip = Microphone.Start(null, true, BufferSeconds, sampleRate);
    }

    public void Stop()
    {
        if (clip == null) return;
        Microphone.End(null);
        Object.Destroy(clip);
        clip = null;
        position = 0;
    }

    /// <summary>The mono samples recorded since the last call.</summary>
    public float[] Read()
    {
        if (clip == null) return new float[0];
        int count = (Microphone.GetPosition(null) - position + clip.samples) % clip.samples;
        if (count == 0) return new float[0];

        var samples = new float[count * clip.channels];
        clip.GetData(samples, position); // continues at the start of the clip when it reaches the end
        position = (position + count) % clip.samples;
        if (clip.channels == 1) return samples;

        var mono = new float[count];
        for (int i = 0; i < samples.Length; i++) mono[i / clip.channels] += samples[i] / clip.channels;
        return mono;
    }
}
