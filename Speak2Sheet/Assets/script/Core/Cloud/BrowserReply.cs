using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Speak2Sheet
{
    /// <summary>
    /// Waits for the browser to come back from Google's page. It listens only on this computer, and only at an
    /// address with a random part, so that no other web page can send an answer.
    /// </summary>
    internal sealed class BrowserReply : IDisposable
    {
        private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        private readonly string path = "/" + GoogleDrive.RandomText();
        private readonly TaskCompletionSource<Dictionary<string, string>> reply =
            new TaskCompletionSource<Dictionary<string, string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly byte[] page;

        /// <param name="message">Shown in the browser at the end.</param>
        public BrowserReply(string message)
        {
            byte[] html = Encoding.UTF8.GetBytes("<!DOCTYPE html><meta charset=\"utf-8\"><title>Speak2Sheet</title>"
                + "<body style=\"font:20px sans-serif;text-align:center;margin-top:20vh\"><p>" + WebUtility.HtmlEncode(message));
            page = Answer("200 OK", html);
            listener.Start();
            Address = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}{path}";
            _ = AcceptAll();
        }

        public string Address { get; }

        public async Task<Dictionary<string, string>> Wait(CancellationToken cancel)
        {
            using (cancel.Register(() => reply.TrySetCanceled())) return await reply.Task.ConfigureAwait(false);
        }

        public void Dispose() => listener.Stop();

        private async Task AcceptAll()
        {
            try
            {
                while (true) _ = Serve(await listener.AcceptTcpClientAsync().ConfigureAwait(false));
            }
            catch (Exception e) when (e is ObjectDisposedException || e is SocketException || e is InvalidOperationException) { } // stopped
        }

        private async Task Serve(TcpClient client)
        {
            using (client)
                try
                {
                    var stream = client.GetStream();
                    var reading = ReadHead(stream);
                    // Browsers open spare connections on which nothing is ever sent
                    if (await Task.WhenAny(reading, Task.Delay(10000)).ConfigureAwait(false) != reading) return;
                    string[] request = (await reading.ConfigureAwait(false)).Split('\r')[0].Split(' ');
                    string[] target = request.Length > 1 ? request[1].Split(new[] { '?' }, 2) : new[] { "" };
                    bool expected = request[0] == "GET" && target[0] == path && target.Length == 2;

                    byte[] answer = expected ? page : Answer("404 Not Found", Array.Empty<byte>());
                    await stream.WriteAsync(answer, 0, answer.Length).ConfigureAwait(false);
                    client.Client.Shutdown(SocketShutdown.Send);
                    if (expected) reply.TrySetResult(ReadQuery(target[1]));
                }
                catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException) { }
        }

        private static async Task<string> ReadHead(Stream stream)
        {
            var text = new StringBuilder();
            var buffer = new byte[4096];
            int count;
            while (text.Length < 65536 && (count = await stream.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
            {
                text.Append(Encoding.ASCII.GetString(buffer, 0, count));
                if (text.ToString().Contains("\r\n\r\n")) break;
            }
            return text.ToString();
        }

        private static byte[] Answer(string status, byte[] body)
            => Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\n"
                + "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n").Concat(body).ToArray();

        private static Dictionary<string, string> ReadQuery(string query)
            => query.Split('&').Select(part => part.Split(new[] { '=' }, 2)).GroupBy(part => part[0])
                .ToDictionary(group => group.Key, group => WebUtility.UrlDecode(group.First().ElementAtOrDefault(1) ?? ""));
    }
}
