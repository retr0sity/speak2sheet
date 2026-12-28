using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Speak2Sheet
{
    /// <summary>Finds students by a spoken name or ID. Results are candidate indices, best match first.</summary>
    public static class StudentMatcher
    {
        /// <summary>
        /// Every word of the query must match a different word of the name, in any order,
        /// so a surname, a first name or a full name all work.
        /// </summary>
        public static List<int> FindByName(IReadOnlyList<string> names, string query)
        {
            var queryWords = Words(query).Where(w => w.Length > 1).ToList();
            if (queryWords.Count == 0) return new List<int>();

            return Rank(names.Select(name => NameDistance(Words(name), queryWords)));
        }

        /// <summary>Prefers IDs that end with or contain the digits, and otherwise falls back to near misses.</summary>
        public static List<int> FindById(IReadOnlyList<string> ids, string query)
        {
            string wanted = Digits(query);
            if (wanted.Length == 0) return new List<int>();

            var digits = ids.Select(Digits).ToList();
            var direct = Rank(digits.Select(id =>
                id == wanted ? 0 : id.EndsWith(wanted, StringComparison.Ordinal) ? 1 : id.Contains(wanted) ? 2 : (int?)null));
            if (direct.Count > 0) return direct;

            int allowed = wanted.Length / 2;
            return Rank(digits.Select(id =>
            {
                if (id.Length == 0) return (int?)null;
                int distance = Levenshtein(id, wanted);
                return distance <= allowed ? distance : (int?)null;
            }));
        }

        private static List<int> Rank(IEnumerable<int?> distances)
            => distances.Select((distance, index) => (distance, index))
                .Where(x => x.distance.HasValue)
                .OrderBy(x => x.distance.Value)
                .Select(x => x.index)
                .ToList();

        private static int? NameDistance(List<string> nameWords, List<string> queryWords)
        {
            int? best = WordByWord(nameWords, queryWords);

            // Whisper sometimes splits one surname into two words.
            if (queryWords.Count > 1)
            {
                string joined = string.Concat(queryWords);
                foreach (string word in nameWords)
                {
                    int? distance = WordDistance(word, joined);
                    if (distance < (best ?? int.MaxValue)) best = distance;
                }
            }
            return best;
        }

        private static int? WordByWord(List<string> nameWords, List<string> queryWords)
        {
            var remaining = new List<string>(nameWords);
            int total = 0;
            foreach (string queryWord in queryWords.OrderByDescending(w => w.Length))
            {
                int bestIndex = -1, bestDistance = int.MaxValue;
                for (int i = 0; i < remaining.Count; i++)
                {
                    int? distance = WordDistance(remaining[i], queryWord);
                    if (distance < bestDistance) { bestDistance = distance.Value; bestIndex = i; }
                }
                if (bestIndex < 0) return null;
                total += bestDistance;
                remaining.RemoveAt(bestIndex);
            }
            return total;
        }

        /// <summary>
        /// Distance by spelling or by sound, whichever is closer. Doubled so that, at the same
        /// number of differences, the same spelling ranks just ahead of the same sound.
        /// </summary>
        private static int? WordDistance(string word, string query)
        {
            int? spelling = Distance(word, query, 0.4) * 2;
            int? sound = Distance(Phonetics.Sound(word), Phonetics.Sound(query), 0.35) * 2 + 1;
            return sound < (spelling ?? int.MaxValue) ? sound : spelling;
        }

        private static int? Distance(string word, string query, double tolerance)
        {
            if (word == query) return 0;
            if (query.Length >= 3 && word.Contains(query)) return 1;
            int distance = Levenshtein(word, query);
            return distance <= Math.Ceiling(query.Length * tolerance) ? distance : (int?)null;
        }

        private static List<string> Words(string text)
            => Regex.Split(TextNormalizer.Normalize(text), @"[^\p{L}\p{N}]+").Where(w => w.Length > 0).ToList();

        private static string Digits(string text) => Regex.Replace(text ?? "", "[^0-9]", "");

        private static int Levenshtein(string s, string t)
        {
            var previous = Enumerable.Range(0, t.Length + 1).ToArray();
            for (int i = 1; i <= s.Length; i++)
            {
                var current = new int[t.Length + 1];
                current[0] = i;
                for (int j = 1; j <= t.Length; j++)
                    current[j] = Math.Min(
                        Math.Min(previous[j] + 1, current[j - 1] + 1),
                        previous[j - 1] + (s[i - 1] == t[j - 1] ? 0 : 1));
                previous = current;
            }
            return previous[t.Length];
        }
    }
}
