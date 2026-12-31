using System;

namespace Speak2Sheet
{
    /// <summary>
    /// Addresses that open a prepared problem report in the browser or the mail program. Nothing is sent by
    /// the app: people see the whole text there, can change it, and decide themselves whether to send it.
    /// </summary>
    public static class ProblemReport
    {
        private const string Issues = "https://github.com/retr0sity/speak2sheet/issues/new";
        private const string Mail = "mailto:ioannis.karkalas.cs@gmail.com";

        public static string OnGitHub(string body) => $"{Issues}?body={Uri.EscapeDataString(body)}";

        public static string ByEmail(string subject, string body)
        {
            string lines = body.Replace("\r\n", "\n").Replace("\n", "\r\n"); // mail programs expect both characters
            return $"{Mail}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(lines)}";
        }
    }
}
