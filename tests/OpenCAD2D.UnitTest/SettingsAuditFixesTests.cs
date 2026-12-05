using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    public sealed class SettingsAuditFixesTests : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "oc2d-settings-audit-" + Guid.NewGuid().ToString("N")
        );

        public SettingsAuditFixesTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_root))
                {
                    foreach (string file in Directory.GetFiles(_root, "*", SearchOption.AllDirectories))
                    {
                        try
                        {
                            File.SetAttributes(file, FileAttributes.Normal);
                        }
                        catch { }
                    }

                    Directory.Delete(_root, true);
                }
            }
            catch { }
        }

        private sealed class NoopLock : IDisposable
        {
            public void Dispose() { }
        }

        [Fact]
        public void WithLock_DeletePendingAfterLongContention_RetriesInsteadOfThrowing()
        {
            string path = Path.Combine(_root, "new-settings.json");
            long now = 0;
            int attempt = 0;
            bool ran = false;

            // Deterministic sequence: IOException contention for 200 ms, then delete-pending UnauthorizedAccessException
            // at 200 ms and 260 ms (< 150 ms after first denial), then lock acquired at 300 ms.
            CadSettingsFile.WithLockCore(
                path,
                () => ran = true,
                _ =>
                {
                    attempt++;

                    if (attempt == 1)
                    {
                        now = 0;
                        throw new IOException("held");
                    }

                    if (attempt == 2)
                    {
                        now = 200;
                        throw new UnauthorizedAccessException("delete-pending 1");
                    }

                    if (attempt == 3)
                    {
                        now = 260;
                        throw new UnauthorizedAccessException("delete-pending 2");
                    }

                    now = 300;
                    return new NoopLock();
                },
                () => now
            );

            Assert.True(ran);
            Assert.Equal(4, attempt);

            // Continuous UnauthorizedAccessException for >= 150 ms on a non-existent target file still throws.
            long aclNow = 0;
            int aclAttempts = 0;
            Assert.Throws<UnauthorizedAccessException>(() =>
                CadSettingsFile.WithLockCore(
                    path,
                    () => { },
                    _ =>
                    {
                        aclAttempts++;
                        aclNow = aclAttempts == 1 ? 200 : 360;
                        throw new UnauthorizedAccessException("acl denied");
                    },
                    () => aclNow
                )
            );
            Assert.Equal(2, aclAttempts);
        }

        [Fact]
        public void FolderOfCodeBase_PreservesHashAndPercentInInstallPath()
        {
            string sharp = Path.Combine(_root, "C#", "App");
            Directory.CreateDirectory(sharp);
            string codeBaseSharp = "file:///" + sharp.Replace('\\', '/') + "/OpenCAD2D.Core.dll";
            Assert.Equal(sharp, CadSupportFolders.FolderOfCodeBase(codeBaseSharp));

            string pct = Path.Combine(_root, "Foo%20Bar", "App");
            Directory.CreateDirectory(pct);
            string codeBasePct = "file:///" + pct.Replace('\\', '/') + "/OpenCAD2D.Core.dll";
            Assert.Equal(pct, CadSupportFolders.FolderOfCodeBase(codeBasePct));
        }

        [Fact]
        public void TemplateFind_InvalidPathCharsAndQuotedWhitespace_ReturnsNull()
        {
            Assert.Null(CadTemplate.Find("bad|name", _root));
            Assert.Null(CadTemplate.Find("\"   \"", _root));
        }

        [Fact]
        public async Task Replace_RetriesWhenTargetBrieflyHeldByReader()
        {
            string target = Path.Combine(_root, "settings.json");
            string temp = CadSettingsFile.TempName(target);
            File.WriteAllText(target, "{\"a\":1}");
            File.WriteAllText(temp, "{\"a\":2}");

            using (var opened = new ManualResetEventSlim(false))
            {
                Task reader = Task.Run(() =>
                {
                    using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        opened.Set();
                        Thread.Sleep(60);
                    }
                });

                opened.Wait();
                CadSettingsFile.Replace(temp, target);
                await reader;
            }

            Assert.Equal("{\"a\":2}", File.ReadAllText(target));
        }

        [Fact]
        public void TempName_PrefixesLongPathWhenTempExceedsMaxPlainPath()
        {
            string dir = _root;
            while (dir.Length < 215)
            {
                dir = Path.Combine(dir, "abcdefghij1234567890");
            }

            string path = Path.Combine(dir, "settings.json");
            Assert.InRange(path.Length, 223, 255);

            string temp = CadSettingsFile.TempName(path);
            Assert.StartsWith(@"\\?\", temp, StringComparison.Ordinal);
        }

        [Fact]
        public void SampleTemplate_ConfiguresModelAndPaperMarginsLikeUseMillimetreSheet()
        {
            DxfDatabase sample = CadTemplate.CreateSample();
            DxfLayout model = sample.Layouts[0];
            DxfLayout a3 = sample.Layouts[1];

            Assert.Equal(DxfPlotPaperUnit.Millimeters, model.PlotPaperUnits);
            Assert.Equal(420.0, model.PlotPaperSize.X, 6);
            Assert.Equal(297.0, model.PlotPaperSize.Y, 6);
            Assert.True(model.UseStandardScale);
            Assert.True(model.PrintLineweights);
            Assert.True(model.PlotPlotStyles);

            Assert.Equal(5.0, a3.PlotPaperMargins.MinPoint.X, 6);
            Assert.Equal(5.0, a3.PlotPaperMargins.MinPoint.Y, 6);
            Assert.Equal(5.0, a3.PlotPaperMargins.MaxPoint.X, 6);
            Assert.Equal(5.0, a3.PlotPaperMargins.MaxPoint.Y, 6);
        }

        [Fact]
        public void RootedFolder_RejectsDriveRelativeAndRootRelativePaths()
        {
            Assert.Null(GlobalSettings.RootedFolder("C:temp"));
            Assert.Null(GlobalSettings.RootedFolder(@"\temp"));
            Assert.Null(GlobalSettings.RootedFolder("/temp"));
            Assert.Null(GlobalSettings.RootedFolder(@"\\"));
            Assert.Null(GlobalSettings.RootedFolder(@"\\server"));

            var settings = new GlobalSettings { AutosaveFolder = "C:temp" };
            Assert.Equal(GlobalSettings.DefaultAutosaveFolder, settings.EffectiveAutosaveFolder);
        }

        [Fact]
        public void SupportWalk_InvalidPathOrColon_ReturnsEmptyInsteadOfThrowing()
        {
            Assert.Empty(CadSupportWalk.FilesOf(@"C:\foo:bar", _ => true));
            Assert.Empty(CadSupportWalk.SubfoldersOf(@"C:\foo:bar"));
            Assert.Empty(CadSupportWalk.SubfoldersOf("bad|path"));
        }

        [Fact]
        public async Task PeekMainWindow_RetriesWhenBrieflyLocked()
        {
            string path = Path.Combine(_root, "peek.json");
            var settings = new GlobalSettings { MainWindow = new CadWindowPlacement(10, 20, 800, 600, false, 1.0) };
            settings.Save(path);

            CadWindowPlacement peeked;
            using (var opened = new ManualResetEventSlim(false))
            {
                Task locker = Task.Run(() =>
                {
                    using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        opened.Set();
                        Thread.Sleep(60);
                    }
                });

                opened.Wait();
                peeked = GlobalSettings.PeekMainWindow(path);
                await locker;
            }

            Assert.NotNull(peeked);
            Assert.Equal(800, peeked.Width);
        }

        [Fact]
        public void SettingsEdgeCases_ClampsCountsRejectsNumericSnapsNormalizesNullAndDates()
        {
            // (1) MergeChanged clamps commandUses to int.MaxValue
            string path = Path.Combine(_root, "merge.json");
            File.WriteAllText(path, "{\"commandUses\":{\"LINE\":2147483645}}");

            GlobalSettings first = GlobalSettings.Load(path);
            GlobalSettings second = GlobalSettings.Load(path);
            first.CountCommandUse("LINE");
            first.CountCommandUse("LINE");
            first.SaveChanged(path);
            second.CountCommandUse("LINE");
            second.CountCommandUse("LINE");
            second.SaveChanged(path);

            GlobalSettings reloaded = GlobalSettings.Load(path);
            Assert.Equal(int.MaxValue, reloaded.CommandUses["LINE"]);

            // (2) Snaps rejects numeric strings like "99999" and "1"
            GlobalSettings badSnaps = GlobalSettings.FromJson("{\"canvas\":{\"snaps\":\"99999\"}}");
            Assert.Equal(new GlobalSettings().Snaps, badSnaps.Snaps);
            GlobalSettings numericSnaps = GlobalSettings.FromJson("{\"canvas\":{\"snaps\":\"1\"}}");
            Assert.Equal(new GlobalSettings().Snaps, numericSnaps.Snaps);

            // (3) PolarAddedAngles = null stores empty string
            var polar = new GlobalSettings { PolarAddedAngles = null };
            Assert.Equal(string.Empty, polar.PolarAddedAngles);

            // (4) NoteFileOpened with DateTime.MaxValue does not throw
            var dates = new GlobalSettings();
            dates.NoteFileOpened(@"C:\a.dwg", DateTime.MaxValue);
            dates.NoteFileOpened(@"C:\b.dwg", DateTime.MaxValue);
            Assert.Equal(2, dates.RecentFiles.Count);

            // (5) NoteRecentSheetSet trims path
            var sheets = new GlobalSettings();
            sheets.NoteRecentSheetSet("  C:\\a.dst  ");
            Assert.Equal(@"C:\a.dst", sheets.RecentSheetSets[0]);

            // (6) ReadRecords filters Typed == Command and merges duplicate autoCorrections
            GlobalSettings corr = GlobalSettings.FromJson(
                "{\"autoCorrections\":["
                    + "{\"typed\":\"LINE\",\"command\":\"LINE\",\"count\":5},"
                    + "{\"typed\":\"LIEN\",\"command\":\"LINE\",\"count\":2},"
                    + "{\"typed\":\"lien\",\"command\":\"line\",\"count\":2}"
                    + "]}"
            );
            Assert.Single(corr.AutoCorrections);
            Assert.Equal("LIEN", corr.AutoCorrections[0].Typed);
            Assert.Equal("LINE", corr.AutoCorrections[0].Command);
            Assert.Equal(4, corr.AutoCorrections[0].Count);
        }
    }
}
