using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Speak2Sheet.Tests
{
    public class SpeechSegmenterTests
    {
        private const int Rate = 16000;

        /// <summary>Parts of (seconds, loudness of the voice), over steady noise, fed in uneven blocks like a microphone.</summary>
        private static List<float[]> Hear(double noise, params (double seconds, double voice)[] parts) => Hear(noise, null, parts);

        private static List<float[]> Hear(double noise, double? pause, (double seconds, double voice)[] parts)
        {
            var random = new Random(1);
            var signal = new List<float>();
            foreach (var (seconds, voice) in parts)
                for (int i = 0; i < seconds * Rate; i++)
                    signal.Add((float)(noise * (random.NextDouble() * 2 - 1) + voice * Math.Sin(i * 0.1)));

            var segmenter = new SpeechSegmenter(Rate);
            if (pause.HasValue) segmenter.PauseSeconds = pause.Value;
            var found = new List<float[]>();
            for (int at = 0; at < signal.Count;)
            {
                int count = Math.Min(random.Next(100, 900), signal.Count - at);
                found.AddRange(segmenter.Add(signal.Skip(at).Take(count).ToArray()));
                at += count;
            }
            return found;
        }

        [TestCase(0, 0.2)]
        [TestCase(0.002, 0.02, Description = "quiet microphone")]
        [TestCase(0.03, 0.3, Description = "noisy room")]
        public void SeparatesUtterances(double noise, double voice)
        {
            var found = Hear(noise, (1, 0), (0.6, voice), (1.5, 0), (0.4, voice), (1.5, 0));
            Assert.AreEqual(2, found.Count);
            Assert.That(found[0].Length / (double)Rate, Is.InRange(0.8, 2.0), "the word, a lead and the pause");
        }

        [Test]
        public void KeepsWordsWithAShortPauseTogether()
            => Assert.AreEqual(1, Hear(0.002, (1, 0), (0.5, 0.2), (0.5, 0), (0.5, 0.2), (1.5, 0)).Count);

        [TestCase(0.6, 0.75, 2)]
        [TestCase(0.9, 0.75, 1)]
        [TestCase(0.9, 1.2, 2)]
        [TestCase(1.5, 1.2, 1)]
        [TestCase(1.5, 1.8, 2)]
        public void TheChosenPauseEndsAnUtterance(double pause, double silence, int expected)
            => Assert.AreEqual(expected, Hear(0.002, pause, new[] { (1, 0), (0.5, 0.2), (silence, 0), (0.5, 0.2), (2, 0.0) }).Count);

        [Test]
        public void OffersADraftBeforeThePauseIsOver()
        {
            var segmenter = new SpeechSegmenter(Rate);
            float[] Sound(double seconds, double voice)
                => Enumerable.Range(0, (int)(seconds * Rate)).Select(i => (float)(voice * Math.Sin(i * 0.1))).ToArray();

            segmenter.Add(Sound(1, 0));
            segmenter.Add(Sound(0.6, 0.2));
            Assert.IsNull(segmenter.Draft, "still speaking");
            Assert.IsEmpty(segmenter.Add(Sound(0.4, 0)));
            var first = segmenter.Draft;
            Assert.IsNotNull(first, "a pause");

            segmenter.Add(Sound(0.5, 0.2));
            Assert.IsNull(segmenter.Draft, "speaking again");
            segmenter.Add(Sound(0.4, 0));
            var second = segmenter.Draft;
            Assert.Greater(second.Length, first.Length, "both parts");

            var found = segmenter.Add(Sound(0.8, 0));
            Assert.AreSame(second, found.Single());
            Assert.IsNull(segmenter.Draft);
        }

        [Test]
        public void IgnoresClicksAndSteadyNoise()
        {
            Assert.IsEmpty(Hear(0.002, (1, 0), (0.05, 0.5), (2, 0), (0.1, 0.5), (2, 0)));
            Assert.IsEmpty(Hear(0.05, (6, 0)));
        }

        [Test]
        public void HearsSomeoneWhoIsAlreadySpeaking()
            => Assert.AreEqual(1, Hear(0.002, (0.8, 0.2), (1.5, 0)).Count);

        [Test]
        public void GetsUsedToANewSteadyNoise()
        {
            var found = Hear(0.001, (1, 0), (40, 0.05), (1.5, 0), (0.5, 0.3), (1.5, 0));
            Assert.LessOrEqual(found.Count, 3);
            Assert.GreaterOrEqual(found.Count, 1);
        }
    }
}
