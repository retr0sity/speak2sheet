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
        public const string Address = "ioannis.karkalas.cs@gmail.com";

        public static string OnGitHub(string body) => $"{Issues}?body={Uri.EscapeDataString(body)}";

        public static string ByEmail(string subject, string body)
            => $"mailto:{Address}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(MailLines(body))}";

        /// <summary>A new message in Gmail, for people who read their email in the browser.</summary>
        public static string ByGmail(string subject, string body)
            => "https://mail.google.com/mail/?view=cm&fs=1"
                + $"&to={Uri.EscapeDataString(Address)}&su={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(MailLines(body))}";

        /// <summary>Everything as plain text, to be pasted into any email or chat.</summary>
        public static string AsText(string subject, string body) => MailLines($"{Address}\n{subject}\n\n{body}");

        /// <summary>Mail programs expect both characters at the end of a line.</summary>
        private static string MailLines(string text) => text.Replace("\r\n", "\n").Replace("\n", "\r\n");
    }
}
