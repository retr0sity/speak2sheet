using System;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class SpeechDetectorTests
    {
        private const int Rate = 16000;

        /// <summary>Two seconds of noise, with a tone in the middle standing in for a spoken word.</summary>
        private static float[] Recording(double noise, double word)
        {
            var random = new Random(1);
            var samples = new float[2 * Rate];
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = (float)(noise * (random.NextDouble() * 2 - 1));
                if (i > Rate / 2 && i < Rate) samples[i] += (float)(word * Math.Sin(i * 0.1));
            }
            return samples;
        }

        [TestCase(0, 0.3)]
        [TestCase(0.005, 0.1)]
        [TestCase(0.002, 0.01, Description = "quiet microphone")]
        [TestCase(0.05, 0.3, Description = "noisy room")]
        public void HearsSpeech(double noise, double word)
            => Assert.IsTrue(SpeechDetector.HasSpeech(Recording(noise, word), Rate));

        [TestCase(0)]
        [TestCase(0.001)]
        [TestCase(0.01)]
        public void IgnoresSilenceAndSteadyNoise(double noise)
            => Assert.IsFalse(SpeechDetector.HasSpeech(Recording(noise, 0), Rate));

        [Test]
        public void IgnoresAnEmptyRecording() => Assert.IsFalse(SpeechDetector.HasSpeech(new float[0], Rate));
    }
}
