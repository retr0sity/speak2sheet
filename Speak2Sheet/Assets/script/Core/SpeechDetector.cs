using System;
using System.Collections.Generic;
using System.Linq;

namespace Speak2Sheet
{
    /// <summary>
    /// Tells a recording with speech from silence or steady background noise.
    /// Needed because Whisper invents whole sentences when there is nothing to hear.
    /// </summary>
    public static class SpeechDetector
    {
        // Levels are RMS on a 0-1 scale. Kept low so that quiet microphones still work.
        private const double Silence = 0.002;
        private const double ClearlyAudible = 0.02;
        private const double SpeechOverNoise = 3;

        public static bool HasSpeech(float[] samples, int sampleRate)
        {
            var levels = WindowLevels(samples, Math.Max(1, sampleRate / 20));
            if (levels.Count == 0) return false;

            levels.Sort();
            double loud = levels[(int)((levels.Count - 1) * 0.95)]; // skips a single click
            double quiet = levels[(int)((levels.Count - 1) * 0.1)];
            if (loud < Silence) return false;
            return loud >= ClearlyAudible || loud >= quiet * SpeechOverNoise;
        }

        private static List<double> WindowLevels(float[] samples, int size)
        {
            var levels = new List<double>();
            for (int start = 0; start + size <= samples.Length; start += size)
            {
                double sum = 0;
                for (int i = start; i < start + size; i++) sum += samples[i] * samples[i];
                levels.Add(Math.Sqrt(sum / size));
            }
            return levels;
        }
    }
}
