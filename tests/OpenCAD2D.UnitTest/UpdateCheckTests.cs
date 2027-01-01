using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using OpenCAD2D.Tests;
using OpenCAD2D.TextGuard;
using OpenCAD2D.Updates;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The update check and install of the engine (UPD): reading a version and a release, finding the latest one from GitHub's
    /// API and from the website's link where the API fails, downloading the setup with its SHA-256 checked, the notes shown as
    /// plain lines, when the start-up check runs and what it tells, how the setup is started and the three settings. A fake
    /// server answers every request, so no test touches the network, and no setup is ever started.
    /// </summary>
    public sealed class UpdateCheckTests : IDisposable
    {
        private const string Api = "https://api.github.com/repos/nguyenthanguth/opencad2d/releases/latest";
        private const string Site = "https://opencad2d.com/download/windows";
        private const string SetupAddress =
            "https://github.com/nguyenthanguth/opencad2d/releases/download/v3.2.0/OpenCAD2D-Setup-3.2.0.exe";

        private readonly string _root = Path.Combine(Path.GetTempPath(), "gk", "upd-" + Guid.NewGuid().ToString("N"));
        private readonly FakeUpdateServer _server = new FakeUpdateServer();
        private readonly HttpClient _http;

        public UpdateCheckTests()
        {
            Directory.CreateDirectory(_root);
            _http = _server.Client();
        }

        public void Dispose()
        {
            _http.Dispose();

            try
            {
                Directory.Delete(_root, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static UpdateVersion V(string text)
        {
            Assert.True(UpdateVersion.TryParse(text, out UpdateVersion version), text);
            return version;
        }

        private UpdateClient Client(TimeSpan? stall = null) => new UpdateClient(_http, V("3.1.0"), stall);

        private string Folder => Path.Combine(_root, "OpenCAD2D-update");

        private static UpdateRelease ReleaseOf(byte[] setup, string digest = null, string url = null) =>
            UpdateRelease.Parse(FakeUpdateServer.Release("3.2.0", setup, digest: digest, url: url));

        // ---- Versions

        [Theory]
        [InlineData("3.2.0", 3, 2, 0)]
        [InlineData("v3.2.0", 3, 2, 0)]
        [InlineData("V10.0.12", 10, 0, 12)]
        [InlineData("  3.1.0  ", 3, 1, 0)]
        [InlineData("3.1.0+4f1c2ab9", 3, 1, 0)]
        [InlineData("v3.1.0+4f1c2ab9", 3, 1, 0)]
        public void AVersion_ReadsAsThreeNumbers_WhateverItsVAndItsBuildTail(
            string text,
            int major,
            int minor,
            int patch
        )
        {
            Assert.True(UpdateVersion.TryParse(text, out UpdateVersion version));
            Assert.Equal((major, minor, patch), (version.Major, version.Minor, version.Patch));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("3")]
        [InlineData("3.2")]
        [InlineData("3.2.0.1")]
        [InlineData("3.2.0-beta.1")]
        [InlineData("v3.2.0-rc1+abc")]
        [InlineData("3.x.0")]
        [InlineData("-3.2.0")]
        [InlineData("3..0")]
        [InlineData("1234567890.0.0")]
        public void APreReleaseOrOddText_IsNoVersion(string text)
        {
            Assert.False(UpdateVersion.TryParse(text, out UpdateVersion version));
            Assert.Equal(default, version);
        }

        [Theory]
        [InlineData("3.1.0", "3.2.0", -1)]
        [InlineData("3.2.0", "3.1.9", 1)]
        [InlineData("3.2.0", "3.2.0", 0)]
        [InlineData("3.10.0", "3.9.0", 1)]
        [InlineData("2.99.99", "3.0.0", -1)]
        [InlineData("3.1.10", "3.1.9", 1)]
        public void Versions_AreComparedNumberByNumber_NotAsText(string left, string right, int sign)
        {
            Assert.Equal(sign, Math.Sign(V(left).CompareTo(V(right))));
            Assert.Equal(sign > 0, V(left) > V(right));
            Assert.Equal(sign < 0, V(left) < V(right));
            Assert.Equal(sign == 0, V(left).Equals(V(right)));
        }

        [Fact]
        public void TheRunningVersion_IsThreeNumbers_OfThisBuild()
        {
            UpdateVersion current = UpdateVersion.Current;

            Assert.True(UpdateVersion.TryParse(current.ToString(), out UpdateVersion again));
            Assert.Equal(current, again);
            Assert.True(current > V("0.0.0"));
        }

        // ---- A release from GitHub's API

        [Fact]
        public void TheReleaseGitHubGave_IsRead_WithItsSetupItsSizeItsDigestAndItsDate()
        {
            UpdateRelease release = UpdateRelease.Parse(FakeUpdateServer.LatestRelease);

            Assert.Equal(V("3.1.0"), release.Version);
            Assert.Equal(new DateTime(2026, 12, 12, 15, 47, 39, DateTimeKind.Utc), release.Published);
            Assert.StartsWith("OpenCAD2D 3.1.0, a free 2D CAD program", release.Notes, StringComparison.Ordinal);
            Assert.Equal("OpenCAD2D-Setup-3.1.0.exe", release.SetupFile);
            Assert.Equal(
                "https://github.com/nguyenthanguth/opencad2d/releases/download/v3.1.0/OpenCAD2D-Setup-3.1.0.exe",
                release.SetupUrl.AbsoluteUri
            );
            Assert.Equal(96813959, release.SetupSize);
            Assert.Equal("72a312913301f980fdbcf1966e34999f7366830214bd51877fc9cd4e466f0d7b", release.Sha256);
            Assert.True(release.HasSetup);
            Assert.True(release.HasDigest);
        }

        [Fact]
        public void ADigestInCapitals_IsKeptInLowerCase()
        {
            string json = FakeUpdateServer.Release(
                "3.2.0",
                FakeUpdateServer.Setup(10),
                digest: "sha256:" + new string('A', 64)
            );

            Assert.Equal(new string('a', 64), UpdateRelease.Parse(json).Sha256);
        }

        [Theory]
        [InlineData("sha256:abc")]
        [InlineData("sha1:0123456789012345678901234567890123456789")]
        [InlineData("")]
        public void ADigestThatIsMissingOrNotASha256_LeavesTheReleaseWithNone(string digest)
        {
            UpdateRelease release = UpdateRelease.Parse(
                FakeUpdateServer.Release("3.2.0", FakeUpdateServer.Setup(10), digest: digest)
            );

            Assert.True(release.HasSetup);
            Assert.False(release.HasDigest);
            Assert.Equal(string.Empty, release.Sha256);
        }

        [Theory]
        [InlineData("https://evil.example/OpenCAD2D-Setup-3.2.0.exe")]
        [InlineData("https://github.com.evil.example/OpenCAD2D-Setup-3.2.0.exe")]
        [InlineData("http://github.com/nguyenthanguth/opencad2d/releases/download/v3.2.0/OpenCAD2D-Setup-3.2.0.exe")]
        [InlineData(
            "https://user:pw@github.com/nguyenthanguth/opencad2d/releases/download/v3.2.0/OpenCAD2D-Setup-3.2.0.exe"
        )]
        [InlineData("not an address")]
        public void ASetupOnAHostNotAllowed_IsLeftOut_SoTheReleaseHasNoSetup(string url)
        {
            UpdateRelease release = UpdateRelease.Parse(
                FakeUpdateServer.Release("3.2.0", FakeUpdateServer.Setup(10), url: url)
            );

            Assert.Equal(V("3.2.0"), release.Version);
            Assert.False(release.HasSetup);
            Assert.Null(release.SetupUrl);
            Assert.Equal(string.Empty, release.SetupFile);
        }

        [Fact]
        public void AnAssetWithTheWrongNameOrTheWrongVersion_IsNotTheSetup()
        {
            string json = FakeUpdateServer.Release("3.2.0", FakeUpdateServer.Setup(10));
            string wrongName = json.Replace("OpenCAD2D-Setup-3.2.0.exe\",\"size", "Setup.exe\",\"size");
            string wrongVersion = json.Replace(
                "OpenCAD2D-Setup-3.2.0.exe\",\"size",
                "OpenCAD2D-Setup-3.1.0.exe\",\"size"
            );

            Assert.False(UpdateRelease.Parse(wrongName).HasSetup);
            Assert.False(UpdateRelease.Parse(wrongVersion).HasSetup);
        }

        [Fact]
        public void ASetupOverFiveHundredMegabytes_OrOfNoSize_IsLeftOut()
        {
            string json = FakeUpdateServer.Release("3.2.0", FakeUpdateServer.Setup(10));

            Assert.True(
                UpdateRelease.Parse(json.Replace("\"size\":10", "\"size\":" + UpdateRelease.MostSetup)).HasSetup
            );
            Assert.False(
                UpdateRelease.Parse(json.Replace("\"size\":10", "\"size\":" + (UpdateRelease.MostSetup + 1))).HasSetup
            );
            Assert.False(UpdateRelease.Parse(json.Replace("\"size\":10", "\"size\":0")).HasSetup);
        }

        [Theory]
        [InlineData("{\"tag_name\":\"v3.2.0-beta.1\",\"assets\":[]}")]
        [InlineData("{\"tag_name\":\"nightly\",\"assets\":[]}")]
        [InlineData("{\"tag_name\":\"v3.2.0\",\"prerelease\":true}")]
        [InlineData("{\"tag_name\":\"v3.2.0\",\"draft\":true}")]
        [InlineData("{\"assets\":[]}")]
        [InlineData("[]")]
        [InlineData("<html>rate limited</html>")]
        [InlineData("")]
        public void AnAnswerThatIsNoRelease_IsRefusedAsUnreadable(string json)
        {
            UpdateException e = Assert.Throws<UpdateException>(() => UpdateRelease.Parse(json));

            Assert.Equal(UpdateFault.Unreadable, e.Fault);
        }

        [Fact]
        public void ARelease_WithoutNotesOrAssets_IsStillARelease()
        {
            UpdateRelease release = UpdateRelease.Parse("{\"tag_name\":\"v3.2.0\"}");

            Assert.Equal(V("3.2.0"), release.Version);
            Assert.Equal(string.Empty, release.Notes);
            Assert.Null(release.Published);
            Assert.False(release.HasSetup);
        }

        [Fact]
        public void ANameOrADigestWithATrailingNewLine_IsNoSetupAndNoDigest()
        {
            string json = FakeUpdateServer.Release("3.2.0", FakeUpdateServer.Setup(10));

            Assert.False(
                UpdateRelease
                    .Parse(json.Replace("OpenCAD2D-Setup-3.2.0.exe\",\"size", "OpenCAD2D-Setup-3.2.0.exe\\n\",\"size"))
                    .HasSetup
            );
            Assert.False(
                UpdateRelease
                    .Parse(
                        json.Replace("\"digest\":\"sha256:", "\"digest\":\"sha256:")
                            .Replace("\",\"browser", "\\n\",\"browser")
                    )
                    .HasDigest
            );
        }

        // ---- The addresses that may be asked

        [Theory]
        [InlineData("https://github.com/nguyenthanguth/opencad2d/releases/download/v3.2.0/x.exe", true)]
        [InlineData("https://GitHub.com/x", true)]
        [InlineData("https://objects.githubusercontent.com/github-production-release-asset/1", true)]
        [InlineData("https://release-assets.githubusercontent.com/github-production-release-asset/1", true)]
        [InlineData("https://opencad2d.com/download", true)]
        [InlineData("https://api.github.com/repos/x", false)]
        [InlineData("http://github.com/x", false)]
        [InlineData("https://raw.githubusercontent.com/x", false)]
        [InlineData("https://www.github.com/x", false)]
        [InlineData("https://notgithub.com/x", false)]
        [InlineData("https://github.com.evil.example/x", false)]
        [InlineData("https://evil.example/github.com", false)]
        [InlineData("https://user@github.com/x", false)]
        [InlineData("ftp://github.com/x", false)]
        [InlineData("file:///C:/x.exe", false)]
        public void OnlyHttpsOnTheHostsOfGitHubAndTheSite_MayBeAsked(string address, bool allowed)
        {
            Assert.Equal(allowed, UpdateClient.IsAllowedAddress(new Uri(address)));
        }

        [Fact]
        public void NoAddress_IsAllowed() => Assert.False(UpdateClient.IsAllowedAddress(null));

        // ---- Finding the latest release

        [Fact]
        public async Task TheLatestRelease_IsAskedOfGitHub_AsOpenCAD2D_WithTheJsonAccept_AndNoToken()
        {
            _server.Respond = (r, c) => Task.FromResult(FakeUpdateServer.Json(FakeUpdateServer.LatestRelease));

            UpdateRelease release = await Client().LatestAsync();

            Assert.Equal(V("3.1.0"), release.Version);
            Assert.Equal("GET " + Api, Assert.Single(_server.Requests));
            Assert.Equal("OpenCAD2D/3.1.0", Assert.Single(_server.Agents));
            Assert.Equal("application/vnd.github+json", Assert.Single(_server.Accepts));
            Assert.All(_server.Authorizations, a => Assert.Equal(string.Empty, a));
        }

        [Theory]
        [InlineData(HttpStatusCode.Forbidden)]
        [InlineData((HttpStatusCode)429)]
        [InlineData(HttpStatusCode.NotFound)]
        [InlineData(HttpStatusCode.InternalServerError)]
        public async Task WhereTheApiFailsOrIsRateLimited_TheVersionIsReadFromTheWebsitesLink(HttpStatusCode status)
        {
            _server.Route(
                new Dictionary<string, Func<HttpResponseMessage>>
                {
                    [Api] = () => FakeUpdateServer.Status(status),
                    [Site] = () => FakeUpdateServer.Redirect(SetupAddress),
                }
            );

            UpdateRelease release = await Client().LatestAsync();

            Assert.Equal(V("3.2.0"), release.Version);
            Assert.False(release.HasSetup);
            Assert.False(release.HasDigest);
            Assert.Null(release.Published);
            Assert.Equal(string.Empty, release.Notes);
            Assert.Equal(new[] { "GET " + Api, "HEAD " + Site }, _server.Requests);
        }

        [Fact]
        public async Task WhereTheNetworkIsDownForTheApi_TheWebsiteIsTriedAndAnswers()
        {
            _server.Respond = (r, c) =>
                r.RequestUri.Host == "api.github.com"
                    ? throw new HttpRequestException("No such host is known.")
                    : Task.FromResult(FakeUpdateServer.Redirect("/releases/download/v3.4.1/OpenCAD2D-Setup-3.4.1.exe"));

            UpdateRelease release = await Client().LatestAsync();

            Assert.Equal(V("3.4.1"), release.Version);
        }

        [Fact]
        public async Task AnApiAnswerThatIsNoRelease_FallsBackToTheWebsite()
        {
            _server.Route(
                new Dictionary<string, Func<HttpResponseMessage>>
                {
                    [Api] = () => FakeUpdateServer.Json("<html>nothing</html>"),
                    [Site] = () => FakeUpdateServer.Redirect(SetupAddress),
                }
            );

            Assert.Equal(V("3.2.0"), (await Client().LatestAsync()).Version);
        }

        [Fact]
        public async Task WhereTheClientFollowedTheWebsitesRedirectItself_TheAddressItCameToGivesTheVersion()
        {
            _server.Respond = (r, c) =>
            {
                if (r.RequestUri.Host == "api.github.com")
                {
                    return Task.FromResult(FakeUpdateServer.Status(HttpStatusCode.Forbidden));
                }

                HttpResponseMessage answer = FakeUpdateServer.Status(HttpStatusCode.OK);
                answer.RequestMessage = new HttpRequestMessage(
                    HttpMethod.Head,
                    "https://github.com/x/releases/download/v3.3.0/OpenCAD2D-Setup-3.3.0.exe"
                );
                return Task.FromResult(answer);
            };

            Assert.Equal(V("3.3.0"), (await Client().LatestAsync()).Version);
        }

        [Fact]
        public async Task WhereBothFail_TheApisFaultIsTheOneThatIsReported()
        {
            _server.Respond = (r, c) => Task.FromResult(FakeUpdateServer.Status(HttpStatusCode.ServiceUnavailable));

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() => Client().LatestAsync());

            Assert.Equal(UpdateFault.Network, e.Fault);
            Assert.Equal("api.github.com", e.Host);
            Assert.Contains("503", e.Message, StringComparison.Ordinal);
            Assert.Equal(2, _server.Requests.Count);
        }

        [Fact]
        public async Task AWebsiteLinkThatLeadsToNoSetup_IsNoVersion()
        {
            _server.Route(
                new Dictionary<string, Func<HttpResponseMessage>>
                {
                    [Api] = () => FakeUpdateServer.Status(HttpStatusCode.Forbidden),
                    [Site] = () => FakeUpdateServer.Redirect("https://opencad2d.com/somewhere-else"),
                }
            );

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() => Client().LatestAsync());

            Assert.Equal(UpdateFault.Network, e.Fault);
        }

        [Fact]
        public async Task AnApiAnswerOverAMegabyte_IsRefused()
        {
            _server.Respond = (r, c) =>
                Task.FromResult(
                    r.RequestUri.Host == "api.github.com"
                        ? FakeUpdateServer.File(new byte[1024 * 1024 + 1])
                        : FakeUpdateServer.Status(HttpStatusCode.NotFound)
                );

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() => Client().LatestAsync());

            Assert.Equal(UpdateFault.Refused, e.Fault);
        }

        [Fact]
        public async Task ACancelledLookup_ThrowsCancelled_NotAFault_AndAsksTheWebsiteNothing()
        {
            var cancel = new CancellationTokenSource();
            _server.Respond = async (r, c) =>
            {
                cancel.Cancel();
                await Task.Delay(Timeout.Infinite, c);
                return FakeUpdateServer.Status(HttpStatusCode.OK);
            };

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Client().LatestAsync(cancel.Token));

            Assert.Single(_server.Requests);
        }

        // ---- Downloading the setup

        [Fact]
        public async Task TheSetup_IsDownloadedWithItsSha256Checked_AndKeptUnderItsName()
        {
            byte[] setup = FakeUpdateServer.Setup(300000);
            _server.Respond = (r, c) => Task.FromResult(FakeUpdateServer.File(setup));
            var reports = new List<UpdateProgress>();

            string path = await Client().DownloadAsync(ReleaseOf(setup), Folder, new SyncProgress(reports.Add));

            Assert.Equal(Path.Combine(Folder, "OpenCAD2D-Setup-3.2.0.exe"), path);
            Assert.Equal(setup, File.ReadAllBytes(path));
            Assert.Equal(new[] { path }, Directory.GetFiles(Folder));
            Assert.Equal(setup.Length, reports.Last().Done);
            Assert.Equal(setup.Length, reports.Last().Total);
            Assert.Equal("GET " + SetupAddress, Assert.Single(_server.Requests));
        }

        [Fact]
        public async Task ADownloadThatIsNotTheFilePublished_IsDeleted_AndTheTwoDigestsAreGiven()
        {
            byte[] published = FakeUpdateServer.Setup(5000, 1);
            byte[] served = FakeUpdateServer.Setup(5000, 2);
            _server.Respond = (r, c) => Task.FromResult(FakeUpdateServer.File(served));

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() =>
                Client().DownloadAsync(ReleaseOf(published), Folder, null)
            );

            Assert.Equal(UpdateFault.DigestMismatch, e.Fault);
            Assert.Equal(FakeUpdateServer.Sha(published), e.Expected);
            Assert.Equal(FakeUpdateServer.Sha(served), e.Actual);
            Assert.Empty(Directory.GetFileSystemEntries(Folder));
        }

        [Fact]
        public async Task AReleaseWithNoDigest_IsNotDownloadedAtAll()
        {
            byte[] setup = FakeUpdateServer.Setup(1000);
            _server.Respond = (r, c) => Task.FromResult(FakeUpdateServer.File(setup));

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() =>
                Client().DownloadAsync(ReleaseOf(setup, digest: ""), Folder, null)
            );

            Assert.Equal(UpdateFault.NoDigest, e.Fault);
            Assert.Empty(_server.Requests);
            Assert.False(Directory.Exists(Folder));
        }

        [Fact]
        public async Task AReleaseWithNoSetup_IsRefused_AndNothingIsAsked()
        {
            UpdateRelease versionOnly = UpdateRelease.FromSetupAddress(new Uri(SetupAddress));

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() =>
                Client().DownloadAsync(versionOnly, Folder, null)
            );

            Assert.Equal(UpdateFault.Refused, e.Fault);
            Assert.Empty(_server.Requests);
        }

        [Theory]
        [InlineData("https://objects.githubusercontent.com/github-production-release-asset/1?sig=abc")]
        [InlineData("https://release-assets.githubusercontent.com/github-production-release-asset/1?sig=abc")]
        public async Task GitHubsRedirectToItsAssetStore_IsFollowed_EachHopChecked(string store)
        {
            byte[] setup = FakeUpdateServer.Setup(4000);
            _server.Respond = (r, c) =>
                Task.FromResult(
                    r.RequestUri.Host == "github.com" ? FakeUpdateServer.Redirect(store) : FakeUpdateServer.File(setup)
                );

            string path = await Client().DownloadAsync(ReleaseOf(setup), Folder, null);

            Assert.Equal(setup, File.ReadAllBytes(path));
            Assert.Equal(2, _server.Requests.Count);
        }

        [Theory]
        [InlineData("https://evil.example/OpenCAD2D-Setup-3.2.0.exe")]
        [InlineData("http://objects.githubusercontent.com/x")]
        [InlineData("https://github.com.evil.example/x")]
        public async Task ARedirectToAHostNotAllowed_IsRefused_BeforeItIsAsked(string target)
        {
            byte[] setup = FakeUpdateServer.Setup(4000);
            _server.Respond = (r, c) =>
                Task.FromResult(
                    r.RequestUri.Host == "github.com" ? FakeUpdateServer.Redirect(target) : FakeUpdateServer.File(setup)
                );

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() =>
                Client().DownloadAsync(ReleaseOf(setup), Folder, null)
            );

            Assert.Equal(UpdateFault.Refused, e.Fault);
            Assert.Single(_server.Requests);
            Assert.Empty(Directory.GetFileSystemEntries(Folder));
        }

        [Fact]
        public async Task ARedirectWithoutEnd_IsGivenUpAfterFiveHops()
        {
            byte[] setup = FakeUpdateServer.Setup(100);
            _server.Respond = (r, c) => Task.FromResult(FakeUpdateServer.Redirect("https://github.com/again"));

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() =>
                Client().DownloadAsync(ReleaseOf(setup), Folder, null)
            );

            Assert.Equal(UpdateFault.Network, e.Fault);
            Assert.Equal(6, _server.Requests.Count);
        }

        [Fact]
        public async Task AServerThatSaysItIsSendingOverFiveHundredMegabytes_IsRefusedBeforeAByteIsRead()
        {
            byte[] setup = FakeUpdateServer.Setup(100);
            _server.Respond = (r, c) =>
            {
                HttpResponseMessage answer = FakeUpdateServer.Status(HttpStatusCode.OK);
                answer.Content = new StreamContent(new MemoryStream(new byte[10]));
                answer.Content.Headers.ContentLength = UpdateRelease.MostSetup + 1;
                return Task.FromResult(answer);
            };

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() =>
                Client().DownloadAsync(ReleaseOf(setup), Folder, null)
            );

            Assert.Equal(UpdateFault.Refused, e.Fault);
            Assert.Empty(Directory.GetFileSystemEntries(Folder));
        }

        [Fact]
        public async Task AServerThatSendsMoreThanTheSizeTheReleaseGives_IsCutOff_AndLeavesNoFile()
        {
            byte[] published = FakeUpdateServer.Setup(5000);
            byte[] served = FakeUpdateServer.Setup(7000);
            _server.Respond = (r, c) =>
            {
                HttpResponseMessage answer = FakeUpdateServer.File(served);
                answer.Content.Headers.ContentLength = null;
                return Task.FromResult(answer);
            };

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() =>
                Client().DownloadAsync(ReleaseOf(published), Folder, null)
            );

            Assert.Equal(UpdateFault.Refused, e.Fault);
            Assert.Empty(Directory.GetFileSystemEntries(Folder));
        }

        [Fact]
        public async Task AServerThatSaysItSendsMoreThanTheSizeTheReleaseGives_IsRefusedAtTheHeader()
        {
            byte[] published = FakeUpdateServer.Setup(5000);
            _server.Respond = (r, c) => Task.FromResult(FakeUpdateServer.File(FakeUpdateServer.Setup(5001)));

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() =>
                Client().DownloadAsync(ReleaseOf(published), Folder, null)
            );

            Assert.Equal(UpdateFault.Refused, e.Fault);
        }

        [Fact]
        public async Task AFileAlreadyThereWithTheRightSha256_IsUsedAsItIs_NothingDownloaded()
        {
            byte[] setup = FakeUpdateServer.Setup(2000);
            Directory.CreateDirectory(Folder);
            string existing = Path.Combine(Folder, "OpenCAD2D-Setup-3.2.0.exe");
            File.WriteAllBytes(existing, setup);

            string path = await Client().DownloadAsync(ReleaseOf(setup), Folder, null);

            Assert.Equal(existing, path);
            Assert.Empty(_server.Requests);
        }

        [Fact]
        public async Task AFileAlreadyThereThatIsNotTheOnePublished_IsReplaced()
        {
            byte[] setup = FakeUpdateServer.Setup(2000);
            Directory.CreateDirectory(Folder);
            string existing = Path.Combine(Folder, "OpenCAD2D-Setup-3.2.0.exe");
            File.WriteAllBytes(existing, FakeUpdateServer.Setup(2000, 9));
            _server.Respond = (r, c) => Task.FromResult(FakeUpdateServer.File(setup));

            string path = await Client().DownloadAsync(ReleaseOf(setup), Folder, null);

            Assert.Equal(setup, File.ReadAllBytes(path));
            Assert.Single(_server.Requests);
        }

        [Fact]
        public async Task ACancelledDownload_LeavesNoPartialFile()
        {
            byte[] setup = FakeUpdateServer.Setup(200000);
            var cancel = new CancellationTokenSource();
            _server.Respond = (r, c) =>
            {
                HttpResponseMessage answer = FakeUpdateServer.Status(HttpStatusCode.OK);
                answer.Content = new StreamContent(new HalfThenStop(setup, cancel));
                answer.Content.Headers.ContentLength = setup.Length;
                return Task.FromResult(answer);
            };

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                Client().DownloadAsync(ReleaseOf(setup), Folder, null, cancel.Token)
            );

            Assert.Empty(Directory.GetFileSystemEntries(Folder));
        }

        [Fact]
        public async Task ADownloadThatStandsStill_IsGivenUpAfterTheStall_AndLeavesNoFile()
        {
            byte[] setup = FakeUpdateServer.Setup(200000);
            _server.Respond = (r, c) =>
            {
                HttpResponseMessage answer = FakeUpdateServer.Status(HttpStatusCode.OK);
                answer.Content = new StreamContent(new HalfThenStop(setup, null));
                answer.Content.Headers.ContentLength = setup.Length;
                return Task.FromResult(answer);
            };

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() =>
                Client(TimeSpan.FromMilliseconds(300)).DownloadAsync(ReleaseOf(setup), Folder, null)
            );

            Assert.Equal(UpdateFault.Network, e.Fault);
            Assert.Empty(Directory.GetFileSystemEntries(Folder));
        }

        [Fact]
        public async Task ABodyThatBreaksOff_IsANetworkFault_AndLeavesNoFile()
        {
            byte[] setup = FakeUpdateServer.Setup(200000);
            _server.Respond = (r, c) =>
            {
                HttpResponseMessage answer = FakeUpdateServer.Status(HttpStatusCode.OK);
                answer.Content = new StreamContent(new BreaksOff(setup));
                answer.Content.Headers.ContentLength = setup.Length;
                return Task.FromResult(answer);
            };

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() =>
                Client().DownloadAsync(ReleaseOf(setup), Folder, null)
            );

            Assert.Equal(UpdateFault.Network, e.Fault);
            Assert.Empty(Directory.GetFileSystemEntries(Folder));
        }

        [Fact]
        public async Task AFolderThatCannotBeMade_IsADiskFault_NotANetworkOne()
        {
            byte[] setup = FakeUpdateServer.Setup(100);
            string blocked = Path.Combine(_root, "blocked");
            File.WriteAllText(blocked, "a file where the folder should be");
            _server.Respond = (r, c) => Task.FromResult(FakeUpdateServer.File(setup));

            UpdateException e = await Assert.ThrowsAsync<UpdateException>(() =>
                Client().DownloadAsync(ReleaseOf(setup), Path.Combine(blocked, "update"), null)
            );

            Assert.Equal(UpdateFault.Disk, e.Fault);
            Assert.Empty(_server.Requests);
        }

        [Fact]
        public void TheDigestOfAFile_IsComparedWhateverTheCaseOfItsHex()
        {
            byte[] bytes = FakeUpdateServer.Setup(500);
            string file = Path.Combine(_root, "f.bin");
            File.WriteAllBytes(file, bytes);

            Assert.True(UpdateClient.HasDigest(file, FakeUpdateServer.Sha(bytes)));
            Assert.True(UpdateClient.HasDigest(file, FakeUpdateServer.Sha(bytes).ToUpperInvariant()));
            Assert.False(UpdateClient.HasDigest(file, FakeUpdateServer.Sha(FakeUpdateServer.Setup(500, 3))));
            Assert.False(UpdateClient.HasDigest(file, null));
            Assert.False(UpdateClient.HasDigest(Path.Combine(_root, "missing.bin"), FakeUpdateServer.Sha(bytes)));
        }

        [Fact]
        public async Task BeforeADownload_TheSetupsAndPartialFilesOfEarlierTries_AreDeleted_AndNothingElse()
        {
            byte[] setup = FakeUpdateServer.Setup(3000);
            Directory.CreateDirectory(Folder);
            string[] old =
            {
                "OpenCAD2D-Setup-3.0.0.exe",
                "OpenCAD2D-Setup-3.1.0.exe",
                "OpenCAD2D-Setup-3.1.5.exe.part",
                "OpenCAD2D-Setup-3.2.0.exe.part",
                "stray.part",
            };

            foreach (string name in old)
            {
                File.WriteAllBytes(Path.Combine(Folder, name), new byte[] { 1, 2, 3 });
            }

            File.WriteAllText(Path.Combine(Folder, "notes.txt"), "not ours to delete");
            _server.Respond = (r, c) => Task.FromResult(FakeUpdateServer.File(setup));

            string path = await Client().DownloadAsync(ReleaseOf(setup), Folder, null);

            Assert.Equal(
                new[] { "OpenCAD2D-Setup-3.2.0.exe", "notes.txt" },
                Directory.GetFiles(Folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)
            );
            Assert.Equal(setup, File.ReadAllBytes(path));
        }

        [Fact]
        public async Task TheVerifiedFileThatIsReused_Stays_WhileTheOldOnesGo()
        {
            byte[] setup = FakeUpdateServer.Setup(3000);
            Directory.CreateDirectory(Folder);
            string reused = Path.Combine(Folder, "OpenCAD2D-Setup-3.2.0.exe");
            File.WriteAllBytes(reused, setup);
            File.WriteAllBytes(Path.Combine(Folder, "OpenCAD2D-Setup-3.1.0.exe"), new byte[] { 9 });
            File.WriteAllBytes(Path.Combine(Folder, "OpenCAD2D-Setup-3.2.0.exe.part"), new byte[] { 9 });

            string path = await Client().DownloadAsync(ReleaseOf(setup), Folder, null);

            Assert.Equal(reused, path);
            Assert.Equal(new[] { reused }, Directory.GetFiles(Folder));
            Assert.Empty(_server.Requests);
        }

        [Fact]
        public async Task AnOldSetupThatCannotBeDeleted_DoesNotStopTheDownload()
        {
            byte[] setup = FakeUpdateServer.Setup(3000);
            Directory.CreateDirectory(Folder);
            string busy = Path.Combine(Folder, "OpenCAD2D-Setup-3.0.0.exe");
            File.WriteAllBytes(busy, new byte[] { 1 });
            _server.Respond = (r, c) => Task.FromResult(FakeUpdateServer.File(setup));

            using (new FileStream(busy, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                string path = await Client().DownloadAsync(ReleaseOf(setup), Folder, null);

                Assert.Equal(setup, File.ReadAllBytes(path));
                Assert.True(File.Exists(busy));
            }
        }

        // ---- The release notes

        [Fact]
        public void Notes_AreShownAsHeadingsParagraphsAndBullets_WithNoMarkup()
        {
            const string markdown =
                "# OpenCAD2D 3.2.0\n\nA **free** 2D CAD, see [the guide](https://example.com/guide) and `HELP`.\nSecond line of it.\n\n"
                + "## New\n\n- First item with ![logo](x.png) a picture\n* Second item <b>bold</b>\n1. Third item\n\n"
                + "> A quote\n\n---\n\n```\ncode line\n```\n\nSee <https://opencad2d.com/x> and <!-- hidden -->done.";

            IReadOnlyList<UpdateNoteLine> lines = UpdateNotes.ToLines(markdown);

            Assert.Equal(
                new[]
                {
                    (UpdateNoteKind.Heading, "OpenCAD2D 3.2.0"),
                    (UpdateNoteKind.Paragraph, "A free 2D CAD, see the guide and HELP. Second line of it."),
                    (UpdateNoteKind.Heading, "New"),
                    (UpdateNoteKind.Bullet, "First item with  a picture"),
                    (UpdateNoteKind.Bullet, "Second item bold"),
                    (UpdateNoteKind.Bullet, "Third item"),
                    (UpdateNoteKind.Paragraph, "A quote"),
                    (UpdateNoteKind.Paragraph, "code line"),
                    (UpdateNoteKind.Paragraph, "See https://opencad2d.com/x and done."),
                },
                lines.Select(l => (l.Kind, l.Text))
            );
        }

        [Fact]
        public void TheRealNotesOf3_1_0_ReadAsPlainLines_WithNoMarkOfMarkdownLeft()
        {
            UpdateRelease release = UpdateRelease.Parse(FakeUpdateServer.LatestRelease);

            IReadOnlyList<UpdateNoteLine> lines = UpdateNotes.ToLines(release.Notes);

            Assert.NotEmpty(lines);
            Assert.Contains(lines, l => l.Kind == UpdateNoteKind.Heading && l.Text == "Highlights");
            Assert.All(lines, l => Assert.DoesNotContain("**", l.Text, StringComparison.Ordinal));
            Assert.All(lines, l => Assert.DoesNotContain("`", l.Text, StringComparison.Ordinal));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   \n \r\n ")]
        public void NoNotes_GiveNoLines(string markdown) => Assert.Empty(UpdateNotes.ToLines(markdown));

        [Fact]
        public void LongNotes_AreCutAtTwentyThousandCharacters()
        {
            string markdown = string.Join("\n\n", Enumerable.Repeat(new string('x', 99), 500));

            int total = UpdateNotes.ToLines(markdown).Sum(l => l.Text.Length);

            Assert.True(total <= UpdateNotes.MostCharacters, total.ToString());
            Assert.True(total > 19000, total.ToString());
        }

        // ---- When the app asks by itself

        [Theory]
        [InlineData(null, true)]
        [InlineData("2026-12-12T09:00:00Z", true)]
        [InlineData("2026-12-12T10:00:00Z", true)]
        [InlineData("2026-12-12T10:00:01Z", false)]
        [InlineData("2026-12-13T09:59:59Z", false)]
        [InlineData("2026-12-13T10:00:00Z", false)]
        [InlineData("2026-12-14T10:00:00Z", true)]
        public void TheStartUpCheck_IsDueTwentyFourHoursAfterTheLast_AndWhereTheClockWasSetBack(string last, bool due)
        {
            var now = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
            DateTime? lastCheck =
                last == null
                    ? (DateTime?)null
                    : DateTime.Parse(
                        last,
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AdjustToUniversal
                    );

            Assert.Equal(due, UpdatePolicy.IsDue(lastCheck, now));
        }

        [Theory]
        [InlineData("3.1.0", "3.2.0", "", true)]
        [InlineData("3.1.0", "3.1.1", "3.1.0", true)]
        [InlineData("3.1.0", "3.2.0", "3.2.0", false)]
        [InlineData("3.1.0", "3.2.0", "v3.2.0", false)]
        [InlineData("3.1.0", "3.3.0", "3.2.0", true)]
        [InlineData("3.1.0", "3.1.0", "", false)]
        [InlineData("3.2.0", "3.1.0", "", false)]
        [InlineData("3.1.0", "3.2.0", "garbage", true)]
        public void TheNotice_IsShownForANewerReleaseThatIsNotTheSkippedOne(
            string current,
            string latest,
            string skipped,
            bool shown
        )
        {
            UpdateRelease release = UpdateRelease.Parse("{\"tag_name\":\"v" + latest + "\"}");

            Assert.Equal(shown, UpdatePolicy.ShouldNotify(V(current), release, skipped));
        }

        [Fact]
        public void NoRelease_IsNeverNewer()
        {
            Assert.False(UpdatePolicy.IsNewer(V("3.1.0"), null));
            Assert.False(UpdatePolicy.ShouldNotify(V("3.1.0"), null, string.Empty));
        }

        // ---- Starting the setup

        [Fact]
        public void EveryLanguageOfTheAppIsOneOfTheSetup()
        {
            string script = File.ReadAllText(Path.Combine(CadSource.Root(), "tools", "installer", "OpenCAD2D.iss"));
            string[] switches = CadLanguage.All.Select(UpdateSetup.LanguageSwitch).ToArray();

            Assert.Equal(switches.Length, switches.Distinct().Count());
            Assert.All(switches, s => Assert.Contains("Name: \"" + s.Substring("/LANG=".Length) + "\";", script));
        }

        [Fact]
        public void TheSetup_IsStartedSilently_ClosingTheApp_AskingToRelaunchIt_NeverRestartingTheComputer()
        {
            System.Diagnostics.ProcessStartInfo started = null;
            int calls = 0;

            UpdateSetup.Start(@"C:\Temp\OpenCAD2D-update\OpenCAD2D-Setup-3.2.0.exe", info =>
            {
                calls++;
                started = info;
            });

            Assert.Equal(1, calls);
            Assert.Equal(@"C:\Temp\OpenCAD2D-update\OpenCAD2D-Setup-3.2.0.exe", started.FileName);
            Assert.Equal(
                "/SILENT /NORESTART /NORESTARTAPPLICATIONS /CLOSEAPPLICATIONS /RELAUNCH=1 /LANG=english",
                started.Arguments
            );
            Assert.True(started.UseShellExecute);
        }

        [Fact]
        public void AStarterThatFails_LetsItsExceptionOut_ForTheDialogToShow()
        {
            var refused = new System.ComponentModel.Win32Exception(1223);

            var thrown = Assert.Throws<System.ComponentModel.Win32Exception>(() =>
                UpdateSetup.Start("setup.exe", info => throw refused)
            );

            Assert.Equal(1223, thrown.NativeErrorCode);
        }

        [Theory]
        [InlineData("")]
        [InlineData("  ")]
        [InlineData(null)]
        public void NoPath_IsNoSetup(string path)
        {
            Assert.Throws<ArgumentException>(() => UpdateSetup.Start(path, info => { }));
        }

        // ---- The settings

        [Fact]
        public void TheUpdateSettings_StartOnWithNothingChecked_AndSurviveASaveAndALoad()
        {
            var fresh = new GlobalSettings();
            Assert.True(fresh.CheckForUpdates);
            Assert.Null(fresh.LastUpdateCheck);
            Assert.Equal(string.Empty, fresh.SkippedUpdateVersion);

            string path = Path.Combine(_root, "settings.json");
            var settings = new GlobalSettings
            {
                CheckForUpdates = false,
                LastUpdateCheck = new DateTime(2026, 12, 13, 8, 30, 15, DateTimeKind.Utc),
                SkippedUpdateVersion = "v3.2.0",
            };
            settings.Save(path);

            string text = File.ReadAllText(path);
            Assert.Contains("\"checkAtStart\": false", text, StringComparison.Ordinal);
            Assert.Contains("\"lastChecked\": \"2026-12-13T08:30:15.0000000Z\"", text, StringComparison.Ordinal);
            Assert.Contains("\"skippedVersion\": \"3.2.0\"", text, StringComparison.Ordinal);

            GlobalSettings loaded = GlobalSettings.Load(path);
            Assert.False(loaded.CheckForUpdates);
            Assert.Equal(new DateTime(2026, 12, 13, 8, 30, 15, DateTimeKind.Utc), loaded.LastUpdateCheck);
            Assert.Equal(DateTimeKind.Utc, loaded.LastUpdateCheck.Value.Kind);
            Assert.Equal("3.2.0", loaded.SkippedUpdateVersion);
            Assert.Equal(new DateTime(2026, 12, 13, 8, 30, 15, DateTimeKind.Utc), loaded.Clone().LastUpdateCheck);
        }

        [Fact]
        public void ALocalTime_IsKeptAsUtc()
        {
            var local = new DateTime(2026, 12, 13, 8, 0, 0, DateTimeKind.Local);
            var settings = new GlobalSettings { LastUpdateCheck = local };

            Assert.Equal(DateTimeKind.Utc, settings.LastUpdateCheck.Value.Kind);
            Assert.Equal(local.ToUniversalTime(), settings.LastUpdateCheck);
        }

        [Fact]
        public void AnUpdateSettingThatDoesNotRead_FallsBackToItsDefault_TheRestOfTheFileIsKept()
        {
            string path = Path.Combine(_root, "odd.json");
            File.WriteAllText(
                path,
                "{ \"updates\": { \"checkAtStart\": false, \"lastChecked\": \"yesterday\", \"skippedVersion\": \"v3.x\" }, \"saveAndExport\": { \"autosaveMinutes\": 3 } }"
            );

            GlobalSettings loaded = GlobalSettings.Load(path);

            Assert.False(loaded.CheckForUpdates);
            Assert.Null(loaded.LastUpdateCheck);
            Assert.Equal(string.Empty, loaded.SkippedUpdateVersion);
            Assert.Equal(3, loaded.AutosaveMinutes);
        }

        [Fact]
        public void AFileOfAnOlderVersion_HasNoUpdatesSection_AndTheDefaultsStand()
        {
            string path = Path.Combine(_root, "old.json");
            File.WriteAllText(path, "{ \"saveAndExport\": { \"autosaveMinutes\": 3 } }");

            GlobalSettings loaded = GlobalSettings.Load(path);

            Assert.True(loaded.CheckForUpdates);
            Assert.Null(loaded.LastUpdateCheck);
        }

        [Fact]
        public void TheSkippedVersion_MustBeAVersionOrEmpty()
        {
            var settings = new GlobalSettings();

            Assert.Throws<ArgumentException>(() => settings.SkippedUpdateVersion = "next");
            Assert.Throws<ArgumentException>(() => settings.SkippedUpdateVersion = "3.2.0-beta");
            settings.SkippedUpdateVersion = "  ";
            Assert.Equal(string.Empty, settings.SkippedUpdateVersion);
            settings.SkippedUpdateVersion = null;
            Assert.Equal(string.Empty, settings.SkippedUpdateVersion);
        }

        [Fact]
        public void WhenTheAppWasLastLookedAtAndWhatWasSkipped_AreRecords_ResetAndImportKeepThem_ButNotTheSwitch()
        {
            var live = new GlobalSettings
            {
                CheckForUpdates = false,
                LastUpdateCheck = new DateTime(2026, 12, 13, 8, 0, 0, DateTimeKind.Utc),
                SkippedUpdateVersion = "3.2.0",
            };
            var defaults = new GlobalSettings();

            defaults.CopyRecordsFrom(live);

            Assert.Equal(live.LastUpdateCheck, defaults.LastUpdateCheck);
            Assert.Equal("3.2.0", defaults.SkippedUpdateVersion);
            Assert.True(defaults.CheckForUpdates);
        }

        // ---- Fakes of a body

        private sealed class SyncProgress : IProgress<UpdateProgress>
        {
            private readonly Action<UpdateProgress> _report;

            public SyncProgress(Action<UpdateProgress> report) => _report = report;

            public void Report(UpdateProgress value) => _report(value);
        }

        // Gives half of its bytes, then cancels the token given (a user who pressed Cancel) or waits for good (a server gone quiet).
        private sealed class HalfThenStop : ScriptedStream
        {
            private readonly byte[] _bytes;
            private readonly CancellationTokenSource _cancel;
            private int _read;

            public HalfThenStop(byte[] bytes, CancellationTokenSource cancel)
                : base(bytes.Length)
            {
                _bytes = bytes;
                _cancel = cancel;
            }

            public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
            {
                if (_read >= _bytes.Length / 2)
                {
                    _cancel?.Cancel();
                    await Task.Delay(Timeout.Infinite, token);
                }

                int n = Math.Min(Math.Min(count, 4096), _bytes.Length / 2 - _read);
                Array.Copy(_bytes, _read, buffer, offset, n);
                _read += n;
                return n;
            }
        }

        // Gives a few bytes, then fails as a connection that drops does.
        private sealed class BreaksOff : ScriptedStream
        {
            private readonly byte[] _bytes;
            private int _read;

            public BreaksOff(byte[] bytes)
                : base(bytes.Length) => _bytes = bytes;

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
            {
                if (_read > 0)
                {
                    throw new IOException("The connection was closed.");
                }

                int n = Math.Min(count, 1000);
                Array.Copy(_bytes, 0, buffer, offset, n);
                _read = n;
                return Task.FromResult(n);
            }
        }

        // A body read only through ReadAsync.
        private abstract class ScriptedStream : Stream
        {
            private readonly long _length;

            protected ScriptedStream(long length) => _length = length;

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => _length;

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count) =>
                ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

            public override void Flush() { }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
