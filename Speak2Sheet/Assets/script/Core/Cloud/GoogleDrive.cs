using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Speak2Sheet
{
    /// <summary>Where Google's interfaces are. Tests use a stand-in of their own.</summary>
    public sealed class GoogleAddresses
    {
        public string SignIn = "https://accounts.google.com/o/oauth2/v2/auth";
        public string Tokens = "https://oauth2.googleapis.com/";
        public string Drive = "https://www.googleapis.com/";
        public string Sheets = "https://sheets.googleapis.com/";
    }

    /// <summary>What Google tells about a file.</summary>
    internal sealed class DriveFile
    {
        public string Id, Name, MimeType, Checksum;
        public bool CanEdit;
        public long Size;

        public bool IsGoogleSheet => MimeType == GoogleDrive.SheetType;
    }

    /// <summary>
    /// Signing in to Google and working with the files that the user chose on Google's own page.
    /// The app asks for no more than that: it cannot see any other file.
    /// </summary>
    internal sealed class GoogleDrive
    {
        public const string SheetType = "application/vnd.google-apps.spreadsheet";
        public const string ExcelType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        private const string Scope = "https://www.googleapis.com/auth/drive.file";
        private const string FileFields = "id,name,mimeType,md5Checksum,size,trashed,capabilities/canModifyContent";

        /// <summary>The formats offered for choosing, and the endings that the files get on this computer.</summary>
        public static readonly Dictionary<string, string> Endings = new Dictionary<string, string>
        {
            { SheetType, ".xlsx" }, { ExcelType, ".xlsx" }, { "application/vnd.ms-excel.sheet.macroenabled.12", ".xlsm" }, { "application/vnd.ms-excel", ".xls" },
            { "application/vnd.oasis.opendocument.spreadsheet", ".ods" }, { "text/csv", ".csv" }, { "text/tab-separated-values", ".tsv" }
        };

        private readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        private readonly GoogleAddresses addresses;
        private readonly string clientId, clientSecret, accountFolder;
        private readonly Dictionary<string, (string token, DateTime until)> access = new Dictionary<string, (string, DateTime)>();

        /// <param name="client">The file that Google gives to the developer of an app: {"installed":{"client_id": ...}}</param>
        public GoogleDrive(byte[] client, GoogleAddresses addresses, string accountFolder)
        {
            var installed = Json.Parse(client).Element("installed");
            clientId = installed.Text("client_id") ?? throw new InvalidDataException("This is not the description of a desktop app from Google.");
            clientSecret = installed.Text("client_secret"); // part of every copy of a desktop app, so Google does not treat it as a secret
            this.addresses = addresses;
            this.accountFolder = accountFolder;
        }

        /// <summary>43 characters that nobody can guess.</summary>
        public static string RandomText()
        {
            var bytes = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return ToUrlText(bytes);
        }

        private static string ToUrlText(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        // --- Accounts ---

        // The file name is the number of the account; the content is the permission and the address of the user
        private string AccountFile(string account) => Path.Combine(accountFolder, account + ".account");

        /// <summary>Numbers and e-mail addresses of the connected accounts.</summary>
        public Dictionary<string, string> Accounts()
            => !Directory.Exists(accountFolder) ? new Dictionary<string, string>()
                : Directory.GetFiles(accountFolder, "*.account").Select(file => (file, text: SecretFile.Read(file))).Where(a => a.text != null)
                    .ToDictionary(a => Path.GetFileNameWithoutExtension(a.file), a => a.text.Split('\n').Last());

        /// <summary>Lets the user sign in, and choose a file if wanted, on Google's page in the browser.</summary>
        /// <returns>The account and the ID of the chosen file, or null when the user changed their mind.</returns>
        public async Task<(string account, string file)?> SignIn(bool chooseFile, Action<string> showPage, string lastMessage, CancellationToken cancel)
        {
            // Without internet the browser would only show an error page
            await Send(() => new HttpRequestMessage(HttpMethod.Get, addresses.Tokens), 10, cancel).ConfigureAwait(false);

            string verifier = RandomText(), state = RandomText(), challenge;
            using (var sha = SHA256.Create()) challenge = ToUrlText(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));

            using (var browser = new BrowserReply(lastMessage))
            {
                string page = $"{addresses.SignIn}?client_id={Escape(clientId)}&redirect_uri={Escape(browser.Address)}&response_type=code&scope={Escape(Scope)}"
                    + $"&access_type=offline&prompt=consent&code_challenge={challenge}&code_challenge_method=S256&state={state}";
                if (chooseFile) page += "&trigger_onepick=true&mimetypes=" + Escape(string.Join(",", Endings.Keys));
                showPage(page);

                var reply = await browser.Wait(cancel).ConfigureAwait(false);
                if (reply.TryGetValue("state", out string returned) && returned != state) throw new DriveException(DriveProblem.SignIn, "unexpected answer");
                if (reply.TryGetValue("error", out string error))
                    return error == "access_denied" ? ((string, string)?)null : throw new DriveException(DriveProblem.SignIn, error);
                string file = reply.TryGetValue("picked_file_ids", out string files) ? files.Split(',')[0] : "";
                if (!reply.TryGetValue("code", out string code) || chooseFile && file == "") return null;

                var tokens = await RequestToken(cancel, ("grant_type", "authorization_code"), ("code", code), ("code_verifier", verifier), ("redirect_uri", browser.Address)).ConfigureAwait(false);
                string token = tokens.Text("access_token"), permission = tokens.Text("refresh_token");
                if (token == null || permission == null || !(tokens.Text("scope") ?? Scope).Split(' ').Contains(Scope)) throw new DriveException(DriveProblem.SignIn, "incomplete permission");

                var user = Json.Parse(await SendWith(token, () => new HttpRequestMessage(HttpMethod.Get, addresses.Drive + "drive/v3/about?fields=user(permissionId,emailAddress)"), 30, cancel).ConfigureAwait(false));
                string account = user.Text("user", "permissionId") ?? "";
                if (account == "" || !account.All(char.IsLetterOrDigit)) throw new DriveException(DriveProblem.SignIn, "unknown account");
                SecretFile.Write(AccountFile(account), permission + "\n" + user.Text("user", "emailAddress"));
                Remember(account, tokens);
                return (account, file);
            }
        }

        /// <summary>Gives the permission back to Google and forgets the account.</summary>
        public async Task Disconnect(string account)
        {
            string permission = SecretFile.Read(AccountFile(account))?.Split('\n')[0];
            File.Delete(AccountFile(account));
            lock (access) access.Remove(account);
            if (permission == null) return;
            try
            {
                await Send(() => new HttpRequestMessage(HttpMethod.Post, addresses.Tokens + "revoke")
                {
                    Content = new FormUrlEncodedContent(new Dictionary<string, string> { { "token", permission } })
                }, 15, default).ConfigureAwait(false);
            }
            catch (DriveException) { } // it is deleted here in any case
        }

        private async Task<string> AccessToken(string account, bool renew)
        {
            lock (access)
                if (!renew && access.TryGetValue(account, out var known) && known.until > DateTime.UtcNow) return known.token;

            string permission = SecretFile.Read(AccountFile(account))?.Split('\n')[0] ?? throw new DriveException(DriveProblem.SignIn, "not connected");
            var tokens = await RequestToken(default, ("grant_type", "refresh_token"), ("refresh_token", permission)).ConfigureAwait(false);
            return Remember(account, tokens) ?? throw new DriveException(DriveProblem.SignIn, "no access token");
        }

        private string Remember(string account, XElement tokens)
        {
            string token = tokens.Text("access_token");
            int.TryParse(tokens.Text("expires_in"), out int seconds);
            lock (access) access[account] = (token, DateTime.UtcNow.AddSeconds(seconds - 60));
            return token;
        }

        private async Task<XElement> RequestToken(CancellationToken cancel, params (string name, string value)[] fields)
        {
            var form = fields.ToDictionary(f => f.name, f => f.value);
            form["client_id"] = clientId;
            if (clientSecret != null) form["client_secret"] = clientSecret;
            var (status, body) = await Send(() => new HttpRequestMessage(HttpMethod.Post, addresses.Tokens + "token") { Content = new FormUrlEncodedContent(form) }, 30, cancel).ConfigureAwait(false);
            var answer = Json.Parse(body, strict: status == HttpStatusCode.OK);
            if (status != HttpStatusCode.OK) throw new DriveException(DriveProblem.SignIn, $"{answer.Text("error")} {answer.Text("error_description")}");
            return answer;
        }

        // --- Files ---

        /// <param name="seconds">How long to wait for the answer before it counts as offline.</param>
        public async Task<DriveFile> Describe(string account, string id, int seconds = 30)
        {
            var file = Json.Parse(await SendAs(account, () => new HttpRequestMessage(HttpMethod.Get, FileAddress(id) + "&fields=" + FileFields), seconds).ConfigureAwait(false));
            if (file.Text("trashed") == "true") throw new DriveException(DriveProblem.Gone, "in the bin");
            return ReadFile(file);
        }

        private static DriveFile ReadFile(XElement file)
        {
            long.TryParse(file.Text("size"), out long size);
            return new DriveFile
            {
                Id = file.Text("id"), Name = file.Text("name") ?? "", MimeType = file.Text("mimeType") ?? "", Checksum = file.Text("md5Checksum") ?? "",
                Size = size, CanEdit = file.Text("capabilities", "canModifyContent") != "false"
            };
        }

        /// <summary>A Google Sheet arrives as an Excel file.</summary>
        public async Task<byte[]> Download(string account, DriveFile file)
        {
            byte[] content = await SendAs(account, () => new HttpRequestMessage(HttpMethod.Get, file.IsGoogleSheet
                ? $"{addresses.Drive}drive/v3/files/{Escape(file.Id)}/export?mimeType={Escape(ExcelType)}"
                : FileAddress(file.Id) + "&alt=media")).ConfigureAwait(false);
            return content.Length > 0 && IsWhole(file, content) ? content : throw new DriveException(DriveProblem.Offline, "incomplete download");
        }

        /// <summary>A lost connection does not always show itself as an error.</summary>
        private static bool IsWhole(DriveFile file, byte[] content)
        {
            if (file.Checksum == "") return true; // a Google Sheet has none
            using (var md5 = MD5.Create()) return string.Concat(md5.ComputeHash(content).Select(b => b.ToString("x2"))) == file.Checksum.ToLowerInvariant();
        }

        /// <returns>The file as it is now.</returns>
        public async Task<DriveFile> Upload(string account, string id, string mimeType, byte[] content)
        {
            var file = ReadFile(Json.Parse(await SendAs(account, () => new HttpRequestMessage(new HttpMethod("PATCH"),
                $"{addresses.Drive}upload/drive/v3/files/{Escape(id)}?uploadType=media&supportsAllDrives=true&fields={FileFields}")
            {
                Content = Content(content, mimeType)
            }).ConfigureAwait(false)));
            return IsWhole(file, content) ? file : throw new DriveException(DriveProblem.Offline, "incomplete upload");
        }

        public async Task<DriveFile> Create(string account, string name, string mimeType, byte[] content)
            => ReadFile(Json.Parse(await SendAs(account, () => new HttpRequestMessage(HttpMethod.Post,
                $"{addresses.Drive}upload/drive/v3/files?uploadType=multipart&fields={FileFields}")
            {
                Content = new MultipartContent("related")
                {
                    new StringContent($"{{\"name\":{Json.Write(name)},\"mimeType\":{Json.Write(mimeType)}}}", Encoding.UTF8, "application/json"),
                    Content(content, mimeType)
                }
            }).ConfigureAwait(false)));

        /// <summary>The name of the first table and its values, straight from Google Sheets.</summary>
        public async Task<(string title, XElement values)> ReadSheet(string account, string id)
        {
            var sheets = Json.Parse(await SendAs(account, () => new HttpRequestMessage(HttpMethod.Get,
                SheetAddress(id) + "?fields=sheets.properties(title,index,sheetType)")).ConfigureAwait(false));
            string title = sheets.Element("sheets")?.Elements().Where(s => (s.Text("properties", "sheetType") ?? "GRID") == "GRID")
                .Select(s => s.Text("properties", "title")).FirstOrDefault() ?? throw new DriveException(DriveProblem.Unsupported, "no table");
            var values = Json.Parse(await SendAs(account, () => new HttpRequestMessage(HttpMethod.Get,
                $"{SheetAddress(id)}/values/{Escape(Quote(title))}?valueRenderOption=UNFORMATTED_VALUE")).ConfigureAwait(false));
            return (title, values);
        }

        /// <summary>Writes single cells, so that everything else in the Google Sheet stays as it is.</summary>
        public Task WriteSheet(string account, string id, string title, IEnumerable<CellChange> changes)
        {
            string data = string.Join(",", changes.Select(c =>
                $"{{\"range\":{Json.Write($"{Quote(title)}!{ColumnLetters(c.Column)}{c.Row + 1}")},\"values\":[[{Json.Write(c.Value)}]]}}"));
            return SendAs(account, () => new HttpRequestMessage(HttpMethod.Post, SheetAddress(id) + "/values:batchUpdate")
            {
                Content = new StringContent($"{{\"valueInputOption\":\"RAW\",\"data\":[{data}]}}", Encoding.UTF8, "application/json")
            });
        }

        private static string Quote(string title) => "'" + title.Replace("'", "''") + "'";

        private static string ColumnLetters(int column)
            => (column >= 26 ? ColumnLetters(column / 26 - 1) : "") + (char)('A' + column % 26);

        private string FileAddress(string id) => $"{addresses.Drive}drive/v3/files/{Escape(id)}?supportsAllDrives=true";
        private string SheetAddress(string id) => $"{addresses.Sheets}v4/spreadsheets/{Escape(id)}";
        private static string Escape(string text) => Uri.EscapeDataString(text);

        private static HttpContent Content(byte[] bytes, string mimeType)
        {
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
            return content;
        }

        // --- Requests ---

        private async Task<byte[]> SendAs(string account, Func<HttpRequestMessage> request, int seconds = 60)
        {
            try
            {
                return await SendWith(await AccessToken(account, renew: false).ConfigureAwait(false), request, seconds, default).ConfigureAwait(false);
            }
            catch (DriveException e) when (e.Problem == DriveProblem.SignIn)
            {
                return await SendWith(await AccessToken(account, renew: true).ConfigureAwait(false), request, seconds, default).ConfigureAwait(false);
            }
        }

        private async Task<byte[]> SendWith(string token, Func<HttpRequestMessage> request, int seconds, CancellationToken cancel)
        {
            var (status, body) = await Send(() =>
            {
                var message = request();
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                return message;
            }, seconds, cancel).ConfigureAwait(false);
            if ((int)status / 100 == 2) return body;

            var error = Json.Parse(body, strict: false).Element("error");
            string details = $"{(int)status} {error.Text("message")}";
            string reason = error?.Element("errors")?.Elements().FirstOrDefault().Text("reason") ?? "";
            throw new DriveException(
                status == HttpStatusCode.Unauthorized ? DriveProblem.SignIn
                : status == HttpStatusCode.NotFound ? DriveProblem.Gone
                : reason == "rateLimitExceeded" || reason == "userRateLimitExceeded" ? DriveProblem.Offline
                : reason == "exportSizeLimitExceeded" ? DriveProblem.TooLarge
                : DriveProblem.Refused, details);
        }

        /// <summary>One request. Whatever may work later counts as offline.</summary>
        private async Task<(HttpStatusCode status, byte[] body)> Send(Func<HttpRequestMessage> request, int seconds, CancellationToken cancel)
        {
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                limit.CancelAfter(TimeSpan.FromSeconds(seconds));
                try
                {
                    using (var message = request())
                    using (var response = await http.SendAsync(message, limit.Token).ConfigureAwait(false))
                    {
                        byte[] body = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        if (response.StatusCode == HttpStatusCode.OK && body.Length == 0) throw new DriveException(DriveProblem.Offline, "empty answer");
                        if ((int)response.StatusCode >= 500 || (int)response.StatusCode == 429) throw new DriveException(DriveProblem.Offline, ((int)response.StatusCode).ToString());
                        return (response.StatusCode, body);
                    }
                }
                catch (Exception e) when (!cancel.IsCancellationRequested && (e is HttpRequestException || e is OperationCanceledException || e is IOException || e is WebException))
                {
                    throw new DriveException(DriveProblem.Offline, e.Message, e);
                }
            }
        }
    }
}
