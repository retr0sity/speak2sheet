using System.Collections.Generic;
using System.Linq;

namespace Speak2Sheet
{
    /// <summary>What changed in one version, as it is written in its release on GitHub.</summary>
    public sealed class PatchNotes
    {
        public sealed class Section
        {
            public string Title;
            public readonly List<string> Items = new List<string>();
        }

        public string Version;
        public readonly List<Section> Sections = new List<Section>();

        /// <summary>Reads "# 1.2.3" for a version, "**New**" for a section and "- text" for an item, newest version first.</summary>
        public static List<PatchNotes> Read(string text)
        {
            var all = new List<PatchNotes>();
            foreach (string line in text.Split('\n').Select(line => line.Trim()))
            {
                if (line.StartsWith("# ")) all.Add(new PatchNotes { Version = line.Substring(2) });
                else if (line.StartsWith("**")) all.Last().Sections.Add(new Section { Title = line.Trim('*') });
                else if (line.StartsWith("- ")) all.Last().Sections.Last().Items.Add(line.Substring(2));
            }
            return all;
        }

        /// <summary>The notes that somebody has not seen yet who used a version before the installed one.</summary>
        public static List<PatchNotes> Since(IEnumerable<PatchNotes> all, string before, string installed)
            => all.Where(notes => Release.IsNewer(notes.Version, before) && !Release.IsNewer(notes.Version, installed)).ToList();

        /// <summary>Whether more changed than the last number, so more than a few corrections.</summary>
        public static bool IsBigStep(string before, string installed)
            => System.Version.TryParse(before, out var from) && System.Version.TryParse(installed, out var to)
                && (to.Major, to.Minor).CompareTo((from.Major, from.Minor)) > 0;
    }
}
