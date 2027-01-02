using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace OpenCAD2D.Updates
{
    /// <summary>How far a download has come: bytes done of the bytes the file will be.</summary>
    internal readonly struct UpdateProgress
    {
        /// <summary>Makes the progress.</summary>
        /// <param name="done">The bytes written so far.</param>
        /// <param name="total">The bytes the file is, or 0 where that is not known.</param>
        public UpdateProgress(long done, long total)
        {
            Done = done;
            Total = total;
        }

        /// <summary>Gets the bytes written so far.</summary>
        public long Done { get; }

        /// <summary>Gets the bytes the file is; 0 where that is not known.</summary>
        public long Total { get; }
    }

    /// <summary>
    /// Finds the latest release of OpenCAD2D and downloads its setup, over an <see cref="HttpClient"/> the caller gives, so that
    /// a test serves the answers itself; the client should not follow redirects (<c>AllowAutoRedirect = false</c>), since this
    /// follows them itself, hop by hop, each address checked. It asks only when one of its methods is called and keeps nothing
    /// between calls. The release is read from GitHub's API
    /// (<c>https://api.github.com/repos/nguyenthanguth/opencad2d/releases/latest</c>, sent no token); where that fails or is
    /// rate-limited, the version alone is read from where the website's download link
    /// (<c>https://opencad2d.com/download/windows</c>) leads. Only HTTPS addresses on <c>github.com</c>,
    /// <c>objects.githubusercontent.com</c>, <c>release-assets.githubusercontent.com</c> and <c>opencad2d.com</c> are asked, the
    /// setup is cut off at 500 MB or, where the release gives its size, at that size, and what is downloaded is kept only when its SHA-256 is the one the release published.
    /// </summary>
    internal sealed class UpdateClient
    {
        /// <summary>The address of the latest release in GitHub's API.</summary>
        internal static readonly Uri LatestAddress = new Uri(
            "https://api.github.com/repos/nguyenthanguth/opencad2d/releases/latest"
        );

        /// <summary>The address the website's download link answers at; it leads to the setup of the latest release.</summary>
        internal static readonly Uri SiteAddress = new Uri("https://opencad2d.com/download/windows");

        private const long MostAnswer = 1024 * 1024;
        private const int MostRedirects = 5;
        private static readonly TimeSpan ProgressEvery = TimeSpan.FromMilliseconds(100);
        private static readonly string[] Hosts =
        {
            "github.com",
            "objects.githubusercontent.com",
            "release-assets.githubusercontent.com",
            "opencad2d.com",
        };

        private readonly HttpClient _http;
        private readonly string _agent;

        /// <summary>Makes the client.</summary>
        /// <param name="http">The client every request goes through; the caller owns it.</param>
        /// <param name="appVersion">The version the requests say they come from, as <c>OpenCAD2D/3.1.0</c>.</param>
        /// <param name="stall">How long a download may go without a byte before it is given up; 60 seconds where null.</param>
        /// <exception cref="ArgumentNullException">Thrown when the client is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the time is not above zero.</exception>
        public UpdateClient(HttpClient http, UpdateVersion appVersion, TimeSpan? stall = null)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _agent = "OpenCAD2D/" + appVersion;
            Stall = stall ?? TimeSpan.FromSeconds(60);

            if (Stall <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(stall), "The time must be above zero.");
            }
        }

        /// <summary>Gets how long a download may go without a byte before it is given up.</summary>
        public TimeSpan Stall { get; }

        /// <summary>
        /// Gets whether an address may be asked: HTTPS, on one of the hosts named in the description of this class (a host's
        /// own name, not a name that merely ends with it), with no user name or password in it.
        /// </summary>
        /// <param name="address">The address.</param>
        /// <returns>True where it may.</returns>
        public static bool IsAllowedAddress(Uri address)
        {
            if (
                address == null
                || !address.IsAbsoluteUri
                || address.Scheme != Uri.UriSchemeHttps
                || address.UserInfo.Length != 0
            )
            {
                return false;
            }

            foreach (string host in Hosts)
            {
                if (string.Equals(address.IdnHost, host, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Finds the latest release: from GitHub's API, and where that fails (no connection, an error answer such as the rate
        /// limit's 403, an answer that is no release) from the website's download link, which gives the version alone.
        /// </summary>
        /// <param name="cancel">Cancels the request.</param>
        /// <returns>The release.</returns>
        /// <exception cref="UpdateException">Thrown when neither the API nor the website gave a release; the one it carries is the API's failure.</exception>
        /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancel"/> is cancelled.</exception>
        public async Task<UpdateRelease> LatestAsync(CancellationToken cancel = default)
        {
            try
            {
                byte[] answer = await ReadAsync(HttpMethod.Get, LatestAddress, cancel).ConfigureAwait(false);
                return UpdateRelease.Parse(new System.Text.UTF8Encoding(false).GetString(answer));
            }
            catch (UpdateException apiFault)
            {
                try
                {
                    return await FromSiteAsync(cancel).ConfigureAwait(false);
                }
                catch (UpdateException)
                {
                    throw apiFault;
                }
            }
        }

        /// <summary>
        /// Downloads the setup of a release into a folder (made where it is missing) and keeps it only where its SHA-256 is the one
        /// the release published. A file of the same name already there that has that SHA-256 is used as it is, nothing
        /// downloaded; any other file of that name is replaced. The download goes to a <c>.part</c> file that is deleted where it
        /// is cancelled, fails or does not match. Before it starts, every other <c>OpenCAD2D-Setup-*.exe</c> and <c>*.part</c> file of the
        /// folder, the setups of earlier tries and releases, is deleted; one that cannot be (it is in use) is left.
        /// </summary>
        /// <param name="release">The release.</param>
        /// <param name="folder">The folder to put the setup in.</param>
        /// <param name="progress">Told how far the download has come, at most ten times a second and at its end; may be null.</param>
        /// <param name="cancel">Cancels the download.</param>
        /// <returns>The full path of the setup, its SHA-256 checked.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the release or the folder is null.</exception>
        /// <exception cref="UpdateException">Thrown when the release has no SHA-256 (<see cref="UpdateFault.NoDigest"/>), no setup or one that may not be downloaded (<see cref="UpdateFault.Refused"/>), the file is not the one published (<see cref="UpdateFault.DigestMismatch"/>), the server fails (<see cref="UpdateFault.Network"/>) or the folder cannot be written (<see cref="UpdateFault.Disk"/>).</exception>
        /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancel"/> is cancelled.</exception>
        public async Task<string> DownloadAsync(
            UpdateRelease release,
            string folder,
            IProgress<UpdateProgress> progress,
            CancellationToken cancel = default
        )
        {
            if (release == null)
            {
                throw new ArgumentNullException(nameof(release));
            }

            if (folder == null)
            {
                throw new ArgumentNullException(nameof(folder));
            }

            if (!release.HasSetup)
            {
                throw new UpdateException(
                    UpdateFault.Refused,
                    CadTexts.Get("cmd.update-client.the-release-has-no-setup-this"),
                    release.Version.ToString()
                );
            }

            if (!release.HasDigest)
            {
                throw new UpdateException(
                    UpdateFault.NoDigest,
                    CadTexts.Get("cmd.update-client.the-release-has-no-published-sha"),
                    release.SetupUrl.Host
                );
            }

            string path = Path.Combine(folder, release.SetupFile);
            string part = path + ".part";

            try
            {
                Directory.CreateDirectory(folder);
                Tidy(folder, path);

                if (File.Exists(path))
                {
                    if (HasDigest(path, release.Sha256))
                    {
                        progress?.Report(new UpdateProgress(release.SetupSize, release.SetupSize));
                        return path;
                    }

                    File.Delete(path);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                throw Unwritable(folder, e);
            }

            try
            {
                string actual = await WriteAsync(release, part, progress, cancel).ConfigureAwait(false);

                if (!string.Equals(actual, release.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new UpdateException(
                        UpdateFault.DigestMismatch,
                        CadTexts.Get("cmd.update-client.the-download-is-not-the-file"),
                        release.SetupUrl.Host
                    )
                    {
                        Expected = release.Sha256,
                        Actual = actual,
                    };
                }

                try
                {
                    File.Move(part, path);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    throw Unwritable(folder, e);
                }

                return path;
            }
            finally
            {
                DeleteQuietly(part);
            }
        }

        /// <summary>Works out the SHA-256 of what a stream holds from its start to its end.</summary>
        /// <param name="stream">The stream, read from its current position.</param>
        /// <returns>The SHA-256 as 64 lower-case hex digits.</returns>
        public static string Sha256Of(Stream stream)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                return CadSettingsFile.ToLowerHex(sha.ComputeHash(stream));
            }
        }

        /// <summary>Gets whether a file has the SHA-256 given, whatever the case of its hex digits.</summary>
        /// <param name="path">The file.</param>
        /// <param name="sha256">The SHA-256 as 64 hex digits.</param>
        /// <returns>True where the file reads and has that SHA-256.</returns>
        public static bool HasDigest(string path, string sha256)
        {
            try
            {
                return string.Equals(
                    CadSettingsFile.Sha256OfFile(path),
                    sha256 ?? string.Empty,
                    StringComparison.OrdinalIgnoreCase
                );
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        // The version alone, from where the website's download link leads: the Location of its redirect, or the address the
        // client came to where it followed the redirect itself.
        private async Task<UpdateRelease> FromSiteAsync(CancellationToken cancel)
        {
            using (var request = Request(HttpMethod.Head, SiteAddress))
            {
                try
                {
                    using (HttpResponseMessage response = await _http.SendAsync(request, cancel).ConfigureAwait(false))
                    {
                        Uri where = Redirect(response, SiteAddress)
                            ?? (response.IsSuccessStatusCode ? response.RequestMessage?.RequestUri : null);

                        if (where == null)
                        {
                            throw new UpdateException(
                                UpdateFault.Network,
                                CadTexts.Format(
                                    "cmd.update-client.the-server-answered",
                                    (int)response.StatusCode,
                                    response.ReasonPhrase
                                ),
                                SiteAddress.Host
                            );
                        }

                        return UpdateRelease.FromSetupAddress(where);
                    }
                }
                catch (Exception e) when (IsNetworkFault(e, cancel))
                {
                    throw Broken(e, SiteAddress);
                }
            }
        }

        // One request read whole, at most a megabyte, for the API.
        private async Task<byte[]> ReadAsync(HttpMethod method, Uri address, CancellationToken cancel)
        {
            using (var request = Request(method, address))
            {
                request.Headers.Accept.ParseAdd("application/vnd.github+json");

                try
                {
                    using (
                        HttpResponseMessage response = await _http
                            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel)
                            .ConfigureAwait(false)
                    )
                    {
                        Check(response, address);

                        if (response.Content.Headers.ContentLength > MostAnswer)
                        {
                            throw TooBig(address);
                        }

                        using (Stream source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (var all = new MemoryStream())
                        {
                            var buffer = new byte[81920];
                            int read;

                            while (
                                (read = await source.ReadAsync(buffer, 0, buffer.Length, cancel).ConfigureAwait(false))
                                > 0
                            )
                            {
                                if (all.Length + read > MostAnswer)
                                {
                                    throw TooBig(address);
                                }

                                all.Write(buffer, 0, read);
                            }

                            return all.ToArray();
                        }
                    }
                }
                catch (Exception e) when (IsNetworkFault(e, cancel))
                {
                    throw Broken(e, address);
                }
            }
        }

        // The setup streamed to a file, its SHA-256 worked out as it comes; its address followed through the redirects of GitHub.
        private async Task<string> WriteAsync(
            UpdateRelease release,
            string part,
            IProgress<UpdateProgress> progress,
            CancellationToken cancel
        )
        {
            Uri address = release.SetupUrl;

            try
            {
                for (int hops = 0; ; hops++)
                {
                    if (!IsAllowedAddress(address))
                    {
                        throw new UpdateException(
                            UpdateFault.Refused,
                            CadTexts.Get("cmd.update-client.the-download-was-passed-on-to"),
                            address.Host
                        );
                    }

                    using (var request = Request(HttpMethod.Get, address))
                    using (
                        HttpResponseMessage response = await _http
                            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel)
                            .ConfigureAwait(false)
                    )
                    {
                        Uri next = Redirect(response, address);

                        if (next != null)
                        {
                            if (hops >= MostRedirects)
                            {
                                throw new UpdateException(
                                    UpdateFault.Network,
                                    CadTexts.Get("cmd.update-client.the-download-was-passed-on-too"),
                                    address.Host
                                );
                            }

                            address = next;
                            continue;
                        }

                        Check(response, address);
                        long total = response.Content.Headers.ContentLength ?? release.SetupSize;

                        // No more than the size the release gives where it gives one, and never more than the limit.
                        long most = release.SetupSize > 0 ? release.SetupSize : UpdateRelease.MostSetup;

                        if (total > most)
                        {
                            throw TooBig(address);
                        }

                        return await CopyAsync(response, address, part, total, most, progress, cancel)
                            .ConfigureAwait(false);
                    }
                }
            }
            catch (Exception e) when (IsNetworkFault(e, cancel))
            {
                throw Broken(e, address);
            }
        }

        private async Task<string> CopyAsync(
            HttpResponseMessage response,
            Uri address,
            string part,
            long total,
            long most,
            IProgress<UpdateProgress> progress,
            CancellationToken cancel
        )
        {
            using (CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            using (System.Security.Cryptography.SHA256 hash = System.Security.Cryptography.SHA256.Create())
            using (Stream source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (FileStream target = Open(part))
            {
                var buffer = new byte[81920];
                long done = 0;
                Stopwatch lastReport = Stopwatch.StartNew();

                while (true)
                {
                    // A download that stands still is given up, one that goes on slowly is not.
                    limit.CancelAfter(Stall);
                    int read = await source.ReadAsync(buffer, 0, buffer.Length, limit.Token).ConfigureAwait(false);

                    if (read == 0)
                    {
                        break;
                    }

                    done += read;

                    if (done > most)
                    {
                        throw TooBig(address);
                    }

                    hash.TransformBlock(buffer, 0, read, null, 0);

                    try
                    {
                        target.Write(buffer, 0, read);
                    }
                    catch (IOException e)
                    {
                        throw Unwritable(Path.GetDirectoryName(part), e);
                    }

                    if (progress != null && lastReport.Elapsed >= ProgressEvery)
                    {
                        progress.Report(new UpdateProgress(done, Math.Max(total, done)));
                        lastReport.Restart();
                    }
                }

                try
                {
                    // A disk that fills up shows when the last bytes are written out, which is not the network's fault either.
                    target.Flush();
                }
                catch (IOException e)
                {
                    throw Unwritable(Path.GetDirectoryName(part), e);
                }

                hash.TransformFinalBlock(buffer, 0, 0);
                progress?.Report(new UpdateProgress(done, done));
                return CadSettingsFile.ToLowerHex(hash.Hash);
            }
        }

        // The setups and partial files an earlier release or try left in the folder, but the one that may be used now.
        private static void Tidy(string folder, string keep)
        {
            foreach (string pattern in new[] { "OpenCAD2D-Setup-*.exe", "*.part" })
            {
                foreach (string old in Directory.GetFiles(folder, pattern))
                {
                    if (!string.Equals(old, keep, StringComparison.OrdinalIgnoreCase))
                    {
                        DeleteQuietly(old);
                    }
                }
            }
        }

        /// <summary>
        /// Deletes from the download folder the setups of the version that is running or an older one: the setup of an update that
        /// was installed (the app that started it has ended, and the new one runs), about 100 MB that nothing will use again. A setup
        /// of a newer version is kept, as it may be the one downloaded and waiting; a setup that is still running, or any other
        /// file, is left alone.
        /// </summary>
        /// <param name="folder">The folder the setups are downloaded to.</param>
        /// <param name="running">The version of the running app.</param>
        /// <exception cref="ArgumentNullException">Thrown when the folder is null.</exception>
        internal static void TidyInstalled(string folder, UpdateVersion running)
        {
            if (folder == null)
            {
                throw new ArgumentNullException(nameof(folder));
            }

            try
            {
                if (!Directory.Exists(folder))
                {
                    return;
                }

                foreach (string old in Directory.GetFiles(folder, "OpenCAD2D-Setup-*.exe"))
                {
                    if (
                        UpdateRelease.TryVersionOfSetup(Path.GetFileName(old), out UpdateVersion version)
                        && version.CompareTo(running) <= 0
                    )
                    {
                        DeleteQuietly(old);
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        private static FileStream Open(string part)
        {
            try
            {
                return new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                throw Unwritable(Path.GetDirectoryName(part), e);
            }
        }

        private static UpdateException Unwritable(string folder, Exception e) =>
            new UpdateException(
                UpdateFault.Disk,
                CadTexts.Format("cmd.update-client.the-setup-could-not-be-written", folder),
                string.Empty,
                e
            );

        private HttpRequestMessage Request(HttpMethod method, Uri address)
        {
            var request = new HttpRequestMessage(method, address);
            request.Headers.UserAgent.ParseAdd(_agent);
            return request;
        }

        // Where a redirect leads, as an address; null for an answer that is no redirect.
        private static Uri Redirect(HttpResponseMessage response, Uri from)
        {
            int status = (int)response.StatusCode;
            Uri location = response.Headers.Location;

            if (status < 300 || status >= 400 || location == null)
            {
                return null;
            }

            return location.IsAbsoluteUri ? location : new Uri(from, location);
        }

        private static void Check(HttpResponseMessage response, Uri address)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new UpdateException(
                    UpdateFault.Network,
                    CadTexts.Format(
                        "cmd.update-client.the-server-answered",
                        (int)response.StatusCode,
                        response.ReasonPhrase
                    ),
                    address.Host
                );
            }
        }

        // A fault of the network or of the server's answer, not the caller's cancel and not one of this class's own.
        private static bool IsNetworkFault(Exception e, CancellationToken cancel) =>
            !(e is UpdateException)
            && !cancel.IsCancellationRequested
            && (e is HttpRequestException || e is OperationCanceledException || e is IOException || e is WebException);

        private static UpdateException Broken(Exception e, Uri address) =>
            new UpdateException(
                UpdateFault.Network,
                e is OperationCanceledException
                    ? CadTexts.Get("cmd.update-client.the-server-did-not-answer-in")
                    : CadTexts.Get("cmd.update-client.the-server-could-not-be-reached"),
                address.Host,
                e is OperationCanceledException ? null : e
            );

        private static UpdateException TooBig(Uri address) =>
            new UpdateException(
                UpdateFault.Refused,
                CadTexts.Get("cmd.update-client.the-servers-answer-is-larger-than"),
                address.Host
            );

        private static void DeleteQuietly(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }
    }
}
