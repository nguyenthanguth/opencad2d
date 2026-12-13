using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Where Help opens a page from: the documentation site while Options' "Access online content when available" is on and the
    /// site answers, the copy in the help folder beside the exe otherwise. Every test gives its own probe, clock, folder and opener,
    /// so that nothing reaches the network, no browser starts and the settings of the user are not read or written.
    /// </summary>
    public sealed class HelpSiteTests : IDisposable
    {
        private const string Plot = HelpSite.Root + "guides/presenter/plot.html";
        private readonly TestFolder _folder = new TestFolder();
        private readonly List<string> _opened = new List<string>();
        private bool _online = true;
        private bool _reachable = true;
        private int _asked;
        private DateTime _now = new DateTime(2026, 12, 13, 9, 0, 0, DateTimeKind.Utc);

        public void Dispose() => _folder.Dispose();

        private HelpSite Site(Func<bool> probe = null) =>
            new HelpSite(
                () => _online,
                probe
                    ?? (
                        () =>
                        {
                            _asked++;
                            return _reachable;
                        }
                    ),
                Path.Combine(_folder.FullPath, "help"),
                () => _now,
                _opened.Add
            );

        private string Page(string relative)
        {
            string path = Path.Combine(_folder.FullPath, "help", relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "<html></html>");
            return path;
        }

        private static string FileAddress(string path) => new Uri(path).AbsoluteUri;

        // ---- The address in the folder

        [Fact]
        public void ALocalPage_KeepsItsPathAndItsAnchor()
        {
            string file = Page("guides/presenter/plot.html");

            Assert.Equal(FileAddress(file) + "#the-page-setup", Site().LocalAddress(Plot + "#the-page-setup"));
            Assert.Equal(FileAddress(file), Site().LocalAddress(Plot));
        }

        [Fact]
        public void TheIndexOfTheGuideAndOfTheSite_AreTheIndexFilesOfTheirFolders()
        {
            string guide = Page("guides/presenter/index.html");
            string home = Page("index.html");

            Assert.Equal(FileAddress(guide), Site().LocalAddress(HelpSite.Root + "guides/presenter/"));
            Assert.Equal(FileAddress(guide), Site().LocalAddress(HelpSite.Root + "guides/presenter/index.html"));
            Assert.Equal(FileAddress(home), Site().LocalAddress(HelpSite.Root));
        }

        [Fact]
        public void AFolderWithASpaceInItsName_IsGivenAsAnEscapedFileAddress()
        {
            var site = new HelpSite(
                () => true,
                () => true,
                Path.Combine(_folder.FullPath, "with space", "help"),
                () => _now,
                _opened.Add
            );
            string path = Path.Combine(_folder.FullPath, "with space", "help", "guides", "presenter");
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "app.html"), "<html></html>");

            string address = site.LocalAddress(CadHelpGuide + "app.html#updates");

            Assert.StartsWith("file:///", address, StringComparison.Ordinal);
            Assert.Contains("with%20space", address);
            Assert.EndsWith("/help/guides/presenter/app.html#updates", address, StringComparison.Ordinal);
        }

        private const string CadHelpGuide = HelpSite.Root + "guides/presenter/";

        [Fact]
        public void ALocalPage_IsNullWhereTheFolderHasNoSuchFile_OrTheAddressIsNotTheSites()
        {
            Page("guides/presenter/plot.html");
            HelpSite site = Site();

            Assert.Null(site.LocalAddress(HelpSite.Root + "guides/presenter/editing.html#the-commands"));
            Assert.Null(site.LocalAddress("https://example.com/opencad2d/guides/presenter/plot.html"));
            Assert.Null(site.LocalAddress(@"C:\Lisps\help.chm"));
            Assert.Null(site.LocalAddress(null));
        }

        [Fact]
        public void ALocalPage_NeverLeavesTheFolder()
        {
            File.WriteAllText(Path.Combine(_folder.FullPath, "secret.html"), "<html></html>");
            Directory.CreateDirectory(Path.Combine(_folder.FullPath, "help"));

            Assert.Null(Site().LocalAddress(HelpSite.Root + "../secret.html"));
            Assert.Null(Site().LocalAddress(HelpSite.Root + "%2E%2E/secret.html"));
        }

        // ---- Online or local

        [Fact]
        public async Task WhileTheSiteAnswers_TheOnlineAddressIsOpened()
        {
            Page("guides/presenter/plot.html");

            await Site().OpenAsync(Plot + "#the-page-setup");

            Assert.Equal(new[] { Plot + "#the-page-setup" }, _opened);
            Assert.Equal(1, _asked);
        }

        [Fact]
        public async Task WhereTheSiteDoesNotAnswer_TheLocalCopyIsOpened_AtTheSameHeading()
        {
            string file = Page("guides/presenter/plot.html");
            _reachable = false;

            await Site().OpenAsync(Plot + "#named-page-setups");

            Assert.Equal(new[] { FileAddress(file) + "#named-page-setups" }, _opened);
        }

        [Fact]
        public async Task AProbeThatThrows_IsTakenAsNoAnswer()
        {
            string file = Page("guides/presenter/plot.html");

            await Site(() => throw new HttpRequestException("no network")).OpenAsync(Plot);
            await Site(() => throw new TaskCanceledException()).OpenAsync(Plot);

            Assert.Equal(new[] { FileAddress(file), FileAddress(file) }, _opened);
        }

        [Fact]
        public async Task WithOnlineAccessOff_TheLocalCopyIsOpened_AndTheSiteIsNotAsked()
        {
            string file = Page("guides/presenter/plot.html");
            _online = false;

            await Site().OpenAsync(Plot + "#the-page-setup");

            Assert.Equal(new[] { FileAddress(file) + "#the-page-setup" }, _opened);
            Assert.Equal(0, _asked);
        }

        [Fact]
        public async Task WhereTheLocalPageIsMissing_TheOnlineAddressIsOpened_WhateverTheSettingAndTheSite()
        {
            _online = false;
            _reachable = false;

            await Site().OpenAsync(Plot + "#the-page-setup");

            Assert.Equal(new[] { Plot + "#the-page-setup" }, _opened);
            Assert.Equal(0, _asked);
        }

        [Fact]
        public async Task TheAnswerOfTheSite_IsKeptTenMinutes_ThenAsked_Again()
        {
            Page("guides/presenter/plot.html");
            HelpSite site = Site();

            await site.OpenAsync(Plot);
            _now = _now.AddMinutes(9).AddSeconds(59);
            _reachable = false;
            await site.OpenAsync(Plot);

            Assert.Equal(1, _asked);
            Assert.Equal(new[] { Plot, Plot }, _opened);

            _now = _now.AddSeconds(2);
            await site.OpenAsync(Plot);

            Assert.Equal(2, _asked);
            Assert.StartsWith("file:///", _opened.Last(), StringComparison.Ordinal);
        }

        [Fact]
        public async Task ASilentSite_IsAlsoKeptTenMinutes()
        {
            Page("guides/presenter/plot.html");
            _reachable = false;
            HelpSite site = Site();

            await site.OpenAsync(Plot);
            _now = _now.AddMinutes(5);
            _reachable = true;
            await site.OpenAsync(Plot);

            Assert.Equal(1, _asked);
            Assert.All(_opened, a => Assert.StartsWith("file:///", a, StringComparison.Ordinal));
        }

        [Fact]
        public async Task AnAddressThatIsNoPageOfTheSite_IsOpenedAsGiven_WithoutAskingTheSite()
        {
            await Site().OpenAsync(@"C:\Lisps\help.chm");
            await Site().OpenAsync(null);
            await Site().OpenAsync(string.Empty);

            Assert.Equal(new[] { @"C:\Lisps\help.chm" }, _opened);
            Assert.Equal(0, _asked);
        }

        [Fact]
        public async Task ABrowserThatCannotBeStarted_IsLoggedAndLeft()
        {
            var site = new HelpSite(
                () => true,
                () => true,
                Path.Combine(_folder.FullPath, "help"),
                () => _now,
                address => throw new System.ComponentModel.Win32Exception("no browser")
            );

            await site.OpenAsync(Plot);
        }

        [Fact]
        public async Task TheOpening_DoesNotWaitForTheSite_AndFollowsItsAnswer()
        {
            Page("guides/presenter/plot.html");
            using (var release = new System.Threading.ManualResetEventSlim())
            {
                HelpSite site = Site(() =>
                {
                    release.Wait(TimeSpan.FromSeconds(30));
                    return true;
                });

                Task opening = site.OpenAsync(Plot);

                Assert.False(opening.IsCompleted);
                Assert.Empty(_opened);

                release.Set();
                await opening;

                Assert.Equal(new[] { Plot }, _opened);
            }
        }

        // ---- The setting and the window

        [Fact]
        public void AccessOnlineContent_IsOnByDefault_AndKeptInTheSettingsFile()
        {
            Assert.True(new GlobalSettings().AccessOnlineContent);

            string path = Path.Combine(_folder.FullPath, "settings.json");
            new GlobalSettings { AccessOnlineContent = false }.Save(path);
            Assert.False(GlobalSettings.Load(path).AccessOnlineContent);

            new GlobalSettings { AccessOnlineContent = true }.Save(path);
            Assert.True(GlobalSettings.Load(path).AccessOnlineContent);
            Assert.False(
                new GlobalSettings { AccessOnlineContent = false }
                    .Clone()
                    .AccessOnlineContent
            );
        }

        [Fact]
        public void OptionsRow_IsOnAndEnabled_AndApplyingItSetsTheSetting_WhichTheWindowGivesTheHelpSite()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.ApplySettings(new GlobalSettings());
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("System");
            GlobalSettingRow row = dialog
                .Tabs.Single(t => t.Name == "System")
                .Rows.Single(r => r.Label == "Access online content when available");

            Assert.True(row.IsEnabled);
            Assert.True(row.IsOn);
            Assert.True(HelpSite.Current.OnlineAccess());

            row.IsOn = false;
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.False(model.Settings.AccessOnlineContent);
            Assert.False(HelpSite.Current.OnlineAccess());
        }
    }
}
