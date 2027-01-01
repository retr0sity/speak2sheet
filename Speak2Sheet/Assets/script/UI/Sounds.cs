using UnityEngine;

/// <summary>
/// Short tones, so that a teacher looking at the exam paper knows what happened.
/// They are too short for the microphone to take them for speech.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class Sounds : MonoBehaviour
{
    private const int Rate = 44100;
    private const float Volume = 0.25f;

    private AudioSource source;
    private AudioClip selected, written, check, problem;

    private void Awake()
    {
        source = GetComponent<AudioSource>();
        selected = Tones(0.08f, 660);
        written = Tones(0.07f, 660, 990);
        check = Tones(0.055f, 880, 587, 880);
        problem = Tones(0.07f, 330, 247);
    }

    public void Selected() => Play(selected);
    public void Written() => Play(written);

    /// <summary>A grade was written, but deserves a look.</summary>
    public void Check() => Play(check);

    public void Problem() => Play(problem);

    private void Play(AudioClip clip)
    {
        if (SavedSettings.Sounds) source.PlayOneShot(clip, Volume);
    }

    private static AudioClip Tones(float seconds, params float[] frequencies)
    {
        int length = (int)(seconds * Rate);
        var samples = new float[length * frequencies.Length];
        for (int i = 0; i < samples.Length; i++)
        {
            float within = i % length / (float)length;
            samples[i] = Mathf.Sin(2 * Mathf.PI * frequencies[i / length] * i / Rate) * Mathf.Sin(Mathf.PI * within);
        }
        var clip = AudioClip.Create("Tone", samples.Length, 1, Rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
