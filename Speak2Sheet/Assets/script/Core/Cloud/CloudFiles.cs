using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Speak2Sheet
{
    /// <summary>
    /// Gradebooks on Google Drive: opens them as a copy on this computer and brings the changes back.
    /// One thing happens at a time, away from the thread that draws the app.
    /// </summary>
    public sealed class CloudFiles
    {
        // Google's limit for the simple way of uploading. Gradebooks are far smaller.
        private const long LargestFile = 5 * 1000 * 1000;

        private readonly GoogleDrive drive;
        private readonly string root;
        private readonly SemaphoreSlim turn = new SemaphoreSlim(1);

        /// <param name="client">The description of the app that Google gives to its developer.</param>
        /// <param name="folder">Where the copies and the permission are kept.</param>
        public CloudFiles(byte[] client, GoogleAddresses addresses, string folder)
        {
            root = Path.GetFullPath(folder);
            drive = new GoogleDrive(client, addresses, root);
        }

        /// <summary>The e-mail addresses of the connected Google accounts.</summary>
        public List<string> Accounts() => drive.Accounts().Values.ToList();

        /// <summary>The copy that a path belongs to, or null for an ordinary file.</summary>
        public CloudCopy Find(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            path = Path.GetFullPath(path);
            return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? CloudCopy.All(root).FirstOrDefault(c => c.FilePath == path) : null;
        }

        private async Task<T> InTurn<T>(Func<Task<T>> work)
        {
            await turn.WaitAsync().ConfigureAwait(false);
            try { return await Task.Run(work).ConfigureAwait(false); }
            finally { turn.Release(); }
        }

        /// <summary>Lets the user sign in and choose a file in the browser.</summary>
        /// <param name="chosen">Called when the browser is no longer needed and the download starts.</param>
        /// <returns>The copy to open, or null when the user changed their mind.</returns>
        public async Task<CloudCopy> Choose(Action<string> showPage, string lastMessage, Action chosen, CancellationToken cancel)
        {
            var choice = await drive.SignIn(true, showPage, lastMessage, cancel).ConfigureAwait(false);
            if (choice == null) return null;
            chosen();
            var (account, id) = choice.Value;
            return await InTurn(async () =>
            {
                var file = await drive.Describe(account, id).ConfigureAwait(false);
                var known = CloudCopy.All(root).FirstOrDefault(c => c.Id == file.Id);
                if (known == null) return CloudCopy.Create(root, file, account, await Download(account, file).ConfigureAwait(false));
                known.Account = account;
                known.SaveInfo();
                return known;
            }).ConfigureAwait(false);
        }

        /// <summary>Renews the permission for a copy, with the account that it came from.</summary>
        public async Task<bool> ConnectAgain(CloudCopy copy, Action<string> showPage, string lastMessage, CancellationToken cancel)
        {
            var choice = await drive.SignIn(false, showPage, lastMessage, cancel).ConfigureAwait(false);
            if (choice == null) return false;
            return choice.Value.account == copy.Account ? true : throw new DriveException(DriveProblem.Gone, "another account");
        }

        private async Task<byte[]> Download(string account, DriveFile file)
        {
            if (!GoogleDrive.Endings.ContainsKey(file.MimeType)) throw new DriveException(DriveProblem.Unsupported, file.MimeType);
            if (file.Size > LargestFile) throw new DriveException(DriveProblem.TooLarge);
            if (!file.CanEdit) throw new DriveException(DriveProblem.Refused, "may only be read");
            byte[] content = await drive.Download(account, file).ConfigureAwait(false);
            Read(content);
            return content;
        }

        private static Spreadsheet Read(byte[] content)
        {
            try { return Spreadsheet.Open(content); }
            catch (Exception e) { throw new DriveException(DriveProblem.Unsupported, e.Message, e); } // the libraries throw many kinds
        }

        /// <summary>
        /// Before a copy is opened: uploads what is still waiting, and fetches the newest version. If this fails, the copy
        /// can be opened all the same.
        /// </summary>
        public Task Refresh(CloudCopy copy) => InTurn(async () =>
        {
            if (copy.IsWaiting()) await Upload(copy, File.ReadAllBytes(copy.FilePath), false, 10).ConfigureAwait(false);
            var file = await drive.Describe(copy.Account, copy.Id, 10).ConfigureAwait(false);
            if (!file.IsGoogleSheet && file.Checksum != "" && file.Checksum == copy.Checksum) return true;
            copy.SetContent(await Download(copy.Account, file).ConfigureAwait(false));
            copy.Checksum = file.Checksum;
            copy.SaveInfo();
            return true;
        });

        /// <summary>Uploads what was written in a copy since the last time.</summary>
        /// <param name="replace">Whether to replace what others wrote in the same cells.</param>
        /// <returns>Whether the file on Google Drive now has changes of others that this copy does not show.</returns>
        public Task<bool> Upload(CloudCopy copy, bool replace = false)
        {
            // Read at once, because saving again must not meet a file that is in use
            byte[] now = File.ReadAllBytes(copy.FilePath);
            return InTurn(() => Upload(copy, now, replace, 30));
        }

        private async Task<bool> Upload(CloudCopy copy, byte[] now, bool replace, int seconds)
        {
            byte[] uploaded = copy.Uploaded;
            if (now.SequenceEqual(uploaded)) return false;
            var before = Cells.Of(Read(uploaded));
            var changes = Merge.Changes(before, Cells.Of(Read(now)));
            if (changes.Count == 0) return false;

            var file = await drive.Describe(copy.Account, copy.Id, seconds).ConfigureAwait(false);
            bool othersChanged = false;
            if (file.IsGoogleSheet)
            {
                var (title, values) = await drive.ReadSheet(copy.Account, copy.Id).ConfigureAwait(false);
                List<CellChange> write;
                (write, othersChanged) = Merge.Place(before, changes, Cells.Of(values), replace);
                if (write.Count > 0) await drive.WriteSheet(copy.Account, copy.Id, title, write).ConfigureAwait(false);
            }
            else if (file.Checksum != "" && file.Checksum == copy.Checksum)
            {
                copy.Checksum = (await drive.Upload(copy.Account, copy.Id, file.MimeType, now).ConfigureAwait(false)).Checksum;
            }
            else
            {
                var other = Read(await Download(copy.Account, file).ConfigureAwait(false));
                List<CellChange> write;
                (write, othersChanged) = Merge.Place(before, changes, Cells.Of(other), replace);
                foreach (var change in write) other.Write(change.Row, change.Column, change.Value is string text && text == "" ? DBNull.Value : change.Value);
                if (write.Count > 0) await drive.Upload(copy.Account, copy.Id, file.MimeType, other.ToBytes()).ConfigureAwait(false);
                copy.Checksum = ""; // so that the next opening fetches the merged version
            }
            copy.SetUploaded(now);
            return othersChanged;
        }

        /// <summary>Saves the version of this computer as a new file on Google Drive, and continues with that one.</summary>
        public Task UploadSeparately(CloudCopy copy, string name)
        {
            byte[] now = File.ReadAllBytes(copy.FilePath);
            return InTurn(async () =>
            {
                string type = copy.MimeType == GoogleDrive.SheetType ? GoogleDrive.ExcelType : copy.MimeType;
                var file = await drive.Create(copy.Account, name + Path.GetExtension(copy.FilePath), type, now).ConfigureAwait(false);
                (copy.Id, copy.MimeType, copy.Checksum) = (file.Id, type, file.Checksum);
                copy.SetUploaded(now);
                return true;
            });
        }

        /// <summary>Uploads what is left from earlier sessions, as far as it needs no decision.</summary>
        /// <returns>Whether nothing is left.</returns>
        public async Task<bool> UploadAll(CloudCopy except = null)
        {
            bool all = true;
            foreach (var copy in await Task.Run(() => CloudCopy.All(root)).ConfigureAwait(false))
                if (copy.FilePath != except?.FilePath)
                    try { await Upload(copy).ConfigureAwait(false); }
                    catch (DriveException) { all = false; }
            return all;
        }

        /// <summary>Ends the connection and deletes the copies here, unless one is open.</summary>
        /// <returns>False when there are changes that Google Drive does not have, and nothing was done.</returns>
        public async Task<bool> Disconnect(CloudCopy open)
        {
            if (!await UploadAll().ConfigureAwait(false)) return false;
            return await InTurn(async () =>
            {
                foreach (string account in drive.Accounts().Keys) await drive.Disconnect(account).ConfigureAwait(false);
                foreach (var copy in CloudCopy.All(root))
                    if (copy.FilePath != open?.FilePath) copy.Delete();
                return true;
            }).ConfigureAwait(false);
        }
    }
}
