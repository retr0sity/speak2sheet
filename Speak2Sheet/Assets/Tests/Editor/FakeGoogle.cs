using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using NPOI.SS.UserModel;
using NPOI.SS.Util;

namespace Speak2Sheet.Tests
{
    /// <summary>
    /// A stand-in for Google on this computer, with the parts of its interfaces that the app uses.
    /// It plays the user as well, who signs in and chooses a file in the browser.
    /// </summary>
    public sealed class FakeGoogle : IDisposable
    {
        public const string Sheet = "application/vnd.google-apps.spreadsheet", Excel = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        public const string Client = "{\"installed\":{\"client_id\":\"test-id\",\"client_secret\":\"test-secret\"}}";

        public sealed class StoredFile
        {
            public string Name, Type;
            public byte[] Content; // of a Google Sheet too, as an Excel file
            public bool Trashed, ReadOnly;
            public int Uploads;
        }

        private readonly HttpListener listener = new HttpListener();
        private readonly Dictionary<string, string> challenges = new Dictionary<string, string>();
        private readonly HashSet<string> accessTokens = new HashSet<string>();
        private readonly string root;
        private int number;

        public readonly Dictionary<string, StoredFile> Files = new Dictionary<string, StoredFile>();
        public readonly List<string> Log = new List<string>();
        public readonly GoogleAddresses Addresses;
        public string Account = "1001", Picks, ErrorAnswer;      // what the user does in the browser
        public bool PermissionEnded;
        public volatile bool Offline;
        public string RefusalReason;                              // refuses every request to Drive and Sheets
        public Func<string, byte[], byte[]> Damage;              // changes an answer on its way
        public Action BeforeUpload;

        public FakeGoogle()
        {
            var free = new TcpListener(IPAddress.Loopback, 0);
            free.Start();
            int port = ((IPEndPoint)free.LocalEndpoint).Port;
            free.Stop();
            root = $"http://127.0.0.1:{port}/";
            listener.Prefixes.Add(root);
            listener.Start();
            Addresses = new GoogleAddresses { SignIn = root + "auth", Tokens = root + "oauth/", Drive = root + "google/", Sheets = root + "sheets/" };
            _ = Task.Run(Serve);
        }

        public void Dispose() => listener.Close();

        public void ExpireAccess() { lock (accessTokens) accessTokens.Clear(); }

        /// <summary>What the browser and the user do with the page that the app shows.</summary>
        public void Browse(string page)
        {
            var query = Query(new Uri(page).Query);
            string back = query["redirect_uri"];
            lock (Log) Log.Add("browser " + page);
            string code = "code" + Interlocked.Increment(ref number);
            challenges[code] = query["code_challenge"];
            string answer = ErrorAnswer != null ? "error=" + ErrorAnswer
                : $"state={query["state"]}&code={code}&scope={Uri.EscapeDataString(query["scope"])}" + (query.ContainsKey("trigger_onepick") ? "&picked_file_ids=" + Picks : "");
            Task.Run(async () =>
            {
                using (var http = new HttpClient())
                {
                    // Like a browser: a spare connection without a request, and another request first
                    using (var spare = new TcpClient())
                    {
                        await spare.ConnectAsync("127.0.0.1", new Uri(back).Port);
                        var wrong = await http.GetAsync(new Uri(new Uri(back), "/favicon.ico?" + answer.Replace("code=", "code=x")));
                        LastPage = (int)wrong.StatusCode + " " + await http.GetStringAsync(back + "?" + answer);
                    }
                }
            });
        }

        public string LastPage;

        private static Dictionary<string, string> Query(string text) => text.TrimStart('?').Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=')).ToDictionary(p => p[0], p => WebUtility.UrlDecode(p[1]));

        private async Task Serve()
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await listener.GetContextAsync(); }
                catch (Exception) { return; }
                try
                {
                    if (Offline) { context.Response.Abort(); continue; }
                    var body = new MemoryStream();
                    context.Request.InputStream.CopyTo(body);
                    var (status, answer) = Answer(context.Request, body.ToArray());
                    if (Damage != null) answer = Damage(context.Request.Url.PathAndQuery, answer);
                    context.Response.StatusCode = status;
                    context.Response.ContentLength64 = answer.Length;
                    context.Response.OutputStream.Write(answer, 0, answer.Length);
                    context.Response.Close();
                }
                catch (Exception e)
                {
                    lock (Log) Log.Add("broken " + e);
                    context.Response.Abort();
                }
            }
        }

        private static (int, byte[]) Text(int status, string text) => (status, Encoding.UTF8.GetBytes(text));
        private static (int, byte[]) Error(int status, string reason) => Text(status, $"{{\"error\":{{\"code\":{status},\"message\":\"test\",\"errors\":[{{\"reason\":\"{reason}\"}}]}}}}");

        private (int, byte[]) Answer(HttpListenerRequest request, byte[] body)
        {
            string path = request.Url.AbsolutePath.TrimStart('/'), method = request.HttpMethod;
            lock (Log) Log.Add($"{method} {path}{request.Url.Query}");

            if (path == "oauth/") return Text(404, "");
            if (path == "oauth/revoke") { PermissionEnded = true; return Text(200, "{}"); }
            if (path == "oauth/token") return Token(Query(Encoding.UTF8.GetString(body)));

            lock (accessTokens)
                if (!accessTokens.Contains((request.Headers["Authorization"] ?? "").Replace("Bearer ", ""))) return Error(401, "authError");
            if (RefusalReason != null) return Error(RefusalReason == "backendError" ? 503 : 403, RefusalReason);
            if (path == "google/drive/v3/about") return Text(200, $"{{\"user\":{{\"permissionId\":\"{Account}\",\"emailAddress\":\"user{Account}@example.com\"}}}}");
            if (path == "google/upload/drive/v3/files") return Create(request, body);

            string id = path.Split('/')[path.StartsWith("google/upload") ? 5 : path.StartsWith("google") ? 4 : 3].Replace(":batchUpdate", "");
            if (!Files.TryGetValue(id, out var file)) return Error(404, "notFound");
            if (path.StartsWith("sheets/")) return Values(path, method, file, body);
            if (path.EndsWith("/export") || request.Url.Query.Contains("alt=media")) return (200, file.Content);
            if (method == "PATCH")
            {
                BeforeUpload?.Invoke();
                if (request.ContentType != file.Type) return Error(400, "type");
                file.Content = body;
                file.Uploads++;
            }
            return Describe(id, file);
        }

        private (int, byte[]) Token(Dictionary<string, string> form)
        {
            if (form["client_id"] != "test-id" || form["client_secret"] != "test-secret") return Text(401, "{\"error\":\"invalid_client\"}");
            bool signIn = form["grant_type"] == "authorization_code";
            if (signIn)
            {
                string proof;
                using (var sha = SHA256.Create())
                    proof = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(form["code_verifier"]))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                if (!challenges.TryGetValue(form["code"], out string challenge) || challenge != proof) return Text(400, "{\"error\":\"invalid_grant\"}");
                PermissionEnded = false;
            }
            else if (PermissionEnded || form["refresh_token"] != "refresh" + Account) return Text(400, "{\"error\":\"invalid_grant\"}");

            string token = "access" + Interlocked.Increment(ref number);
            lock (accessTokens) accessTokens.Add(token);
            return Text(200, $"{{\"access_token\":\"{token}\",\"expires_in\":3599,\"scope\":\"https://www.googleapis.com/auth/drive.file\",\"token_type\":\"Bearer\""
                + (signIn ? $",\"refresh_token\":\"refresh{Account}\"" : "") + "}");
        }

        private static (int, byte[]) Describe(string id, StoredFile file)
        {
            string sum;
            using (var md5 = MD5.Create()) sum = BitConverter.ToString(md5.ComputeHash(file.Content)).Replace("-", "").ToLower();
            return Text(200, $"{{\"id\":\"{id}\",\"name\":\"{file.Name}\",\"mimeType\":\"{file.Type}\",\"trashed\":{(file.Trashed ? "true" : "false")},"
                + $"\"capabilities\":{{\"canModifyContent\":{(file.ReadOnly ? "false" : "true")}}}" + (file.Type == Sheet ? "" : $",\"md5Checksum\":\"{sum}\",\"size\":\"{file.Content.Length}\"") + "}");
        }

        private (int, byte[]) Create(HttpListenerRequest request, byte[] body)
        {
            // The two parts, with every byte as one character so that nothing is lost
            var latin = Encoding.GetEncoding(28591);
            string mark = "--" + request.ContentType.Split(new[] { "boundary=" }, StringSplitOptions.None)[1].Trim('"');
            var parts = latin.GetString(body).Split(new[] { mark }, StringSplitOptions.None).Skip(1).Take(2)
                .Select(p => p.Substring(p.IndexOf("\r\n\r\n") + 4)).Select(p => latin.GetBytes(p.Substring(0, p.Length - 2))).ToArray();
            var info = Read(parts[0]);
            string id = "new" + Interlocked.Increment(ref number);
            Files[id] = new StoredFile { Name = info.Element("name").Value, Type = info.Element("mimeType").Value, Content = parts[1] };
            return Describe(id, Files[id]);
        }

        private static XElement Read(byte[] json)
        {
            using (var reader = JsonReaderWriterFactory.CreateJsonReader(json, XmlDictionaryReaderQuotas.Max)) return XElement.Load(reader);
        }

        // --- Google Sheets ---

        private static (int, byte[]) Values(string path, string method, StoredFile file, byte[] body)
        {
            var workbook = WorkbookFactory.Create(new MemoryStream(file.Content));
            var sheet = workbook.GetSheetAt(0);
            if (method == "GET" && !path.Contains("/values/"))
                return Text(200, $"{{\"sheets\":[{{\"properties\":{{\"title\":\"{sheet.SheetName}\",\"index\":0,\"sheetType\":\"GRID\"}}}}]}}");

            string quoted = "'" + sheet.SheetName.Replace("'", "''") + "'";
            if (method == "GET")
            {
                if (WebUtility.UrlDecode(path.Split('/').Last()) != quoted) return Error(400, "range");
                string Json(ICell cell) => cell == null ? "\"\"" : (cell.CellType == CellType.Formula ? cell.CachedFormulaResultType : cell.CellType) == CellType.Numeric
                    ? cell.NumericCellValue.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : "\"" + cell.ToString().Replace("\"", "\\\"") + "\"";
                return Text(200, "{\"values\":[" + string.Join(",", Enumerable.Range(0, sheet.LastRowNum + 1).Select(r => "[" + string.Join(",",
                    Enumerable.Range(0, Math.Max(0, (int)(sheet.GetRow(r)?.LastCellNum ?? 0))).Select(c => Json(sheet.GetRow(r).GetCell(c)))) + "]")) + "]}");
            }

            var request = Read(body);
            if (request.Element("valueInputOption").Value != "RAW") return Error(400, "input");
            foreach (var item in request.Element("data").Elements())
            {
                string range = item.Element("range").Value;
                if (!range.StartsWith(quoted + "!")) return Error(400, "range");
                var place = new CellReference(range.Substring(quoted.Length + 1));
                var value = item.Element("values").Element("item").Element("item");
                var row = sheet.GetRow(place.Row) ?? sheet.CreateRow(place.Row);
                var cell = row.GetCell(place.Col) ?? row.CreateCell(place.Col);
                if ((string)value.Attribute("type") == "number") cell.SetCellValue((double)value);
                else if (value.Value == "") cell.SetCellType(CellType.Blank);
                else cell.SetCellValue(value.Value);
            }
            var saved = new MemoryStream();
            workbook.Write(saved, true);
            file.Content = saved.ToArray();
            file.Uploads++;
            return Text(200, "{}");
        }
    }
}
