using System;
using System.Collections.Generic;

namespace Speak2Sheet
{
    /// <summary>
    /// Cuts a running microphone signal into utterances, so that nobody has to press a button
    /// before and after speaking. Follows the background noise of the room.
    /// </summary>
    public sealed class SpeechSegmenter
    {
        private const double WindowSeconds = 0.03;
        private const double LeadSeconds = 0.3;       // kept from before the first loud window, for soft first letters
        private const double DraftSeconds = 0.3;      // a pause this long may well be the end
        private const double ShortestSpeech = 0.18;   // clicks and the app's own sounds are shorter
        private const double LongestSpeech = 20;

        // RMS levels on a 0-1 scale
        private const double Quietest = 0.002;
        private const double StartOverNoise = 3, StayOverNoise = 2;

        private readonly int windowSize, leadWindows, draftWindows, shortestWindows, longestWindows;
        private readonly List<float> pending = new List<float>();
        private readonly List<float[]> windows = new List<float[]>(); // the lead, or the utterance so far
        private double noise = -1;
        private int loud, quiet;

        public SpeechSegmenter(int sampleRate)
        {
            windowSize = (int)(sampleRate * WindowSeconds);
            leadWindows = (int)(LeadSeconds / WindowSeconds);
            draftWindows = (int)(DraftSeconds / WindowSeconds);
            shortestWindows = (int)(ShortestSpeech / WindowSeconds);
            longestWindows = (int)(LongestSpeech / WindowSeconds);
        }

        /// <summary>A silence this long ends an utterance. A pause between two words should be shorter.</summary>
        public double PauseSeconds { get; set; } = 0.9;

        public bool IsSpeaking { get; private set; }

        /// <summary>
        /// The utterance so far, while a pause suggests that it is complete; otherwise null. When nothing
        /// follows, this same array is returned as the utterance, so work on it can start during the pause.
        /// </summary>
        public float[] Draft { get; private set; }

        /// <summary>Takes the newest samples and returns the utterances that ended in them.</summary>
        public List<float[]> Add(float[] samples)
        {
            var finished = new List<float[]>();
            pending.AddRange(samples);
            int used = 0;
            for (; used + windowSize <= pending.Count; used += windowSize)
            {
                var utterance = AddWindow(pending.GetRange(used, windowSize).ToArray());
                if (utterance != null) finished.Add(utterance);
            }
            pending.RemoveRange(0, used);
            return finished;
        }

        /// <summary>Forgets what was heard so far, but not how loud the room is.</summary>
        public void Reset()
        {
            pending.Clear();
            windows.Clear();
            loud = quiet = 0;
            IsSpeaking = false;
            Draft = null;
        }

        private float[] AddWindow(float[] window)
        {
            double level = SpeechDetector.Level(window, 0, window.Length);
            if (noise < 0) noise = Math.Min(level, 0.01); // someone may already be speaking
            bool isLoud = level > Math.Max(Quietest, noise * (IsSpeaking ? StayOverNoise : StartOverNoise));

            // Falls quickly, rises slowly: a new steady noise is learned within seconds, a sentence is not.
            noise += (level - noise) * (level < noise ? 0.3 : isLoud ? 0.004 : 0.05);

            windows.Add(window);
            if (!IsSpeaking)
            {
                if (windows.Count > leadWindows) windows.RemoveAt(0);
                loud = isLoud ? loud + 1 : 0;
                if (loud < 2) return null;
                IsSpeaking = true;
                quiet = 0;
                return null;
            }

            if (isLoud) { loud++; quiet = 0; Draft = null; }
            else quiet++;
            if (quiet == draftWindows && loud >= shortestWindows) Draft = Join(windows);
            if (quiet < (int)(PauseSeconds / WindowSeconds) && windows.Count < longestWindows) return null;

            bool isSpeech = loud >= shortestWindows;
            var utterance = isSpeech ? Draft ?? Join(windows) : null;
            windows.Clear();
            loud = quiet = 0;
            IsSpeaking = false;
            Draft = null;
            return utterance;
        }

        private static float[] Join(List<float[]> parts)
        {
            var all = new List<float>();
            foreach (var part in parts) all.AddRange(part);
            return all.ToArray();
        }
    }
}
