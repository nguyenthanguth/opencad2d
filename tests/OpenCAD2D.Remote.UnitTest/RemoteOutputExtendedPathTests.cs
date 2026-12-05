using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// Extended-length (<c>\\?\</c>) and Win32 device (<c>\\.\</c>) paths on every Remote request that writes a file: the open
    /// drawing's own file (and another open drawing's file) is never overwritten through any spelling of its path, valid
    /// extended paths to other files still work, and invalid <c>\\?\</c> forms are refused in words instead of an internal error.
    /// </summary>
    public class RemoteOutputExtendedPathTests
    {
        private readonly ITestOutputHelper _output;

        public RemoteOutputExtendedPathTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetShortPathNameW")]
        private static extern uint GetShortPathName(string longPath, StringBuilder shortPath, uint size);

        private static string Short(string path)
        {
            var text = new StringBuilder(520);
            return GetShortPathName(path, text, (uint)text.Capacity) > 0 ? text.ToString() : path;
        }

        private static DxfDatabase SampleDatabase()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            return db;
        }

        /// <summary>
        /// A host that implements <see cref="ICadRemoteOutput"/> by writing marker bytes to the target path, so any request
        /// that slips past the own-file guard overwrites the file and makes the test fail.
        /// </summary>
        private sealed class OutputStubHost : ICadRemoteHost, ICadRemoteOutput
        {
            private readonly TestHost _inner = new TestHost();

            public object Gate => _inner.Gate;

            public string Title => _inner.Title;

            public IReadOnlyList<CadDocument> Documents => _inner.Documents;

            public CadDocument ActiveDocument => _inner.ActiveDocument;

            public CadDocument Add(CadDocument document) => _inner.Add(document);

            public CadDocument Open(string path) => _inner.Open(path);

            public CadDocument New(string template) => _inner.New(template);

            public void Activate(CadDocument document) => _inner.Activate(document);

            public void Close(CadDocument document) => _inner.Close(document);

            public CadCommandSession SessionOf(CadDocument document) => _inner.SessionOf(document);

            public void Type(CadDocument document, string line) => _inner.Type(document, line);

            public void Save(CadDocument document) => _inner.Save(document);

            public void SaveAs(CadDocument document, string path, string version) =>
                _inner.SaveAs(document, path, version);

            public CadRemotePicture RenderPng(CadDocument document, CadRemoteRenderRequest request) =>
                new CadRemotePicture(new byte[] { 1 }, 1, 1);

            public void WriteSvg(CadDocument document, string path, CadRemoteRenderRequest request) =>
                File.WriteAllText(path, "<svg>overwritten</svg>");

            public CadPlotPage PlotPdf(CadDocument document, string path, CadRemotePlotRequest request)
            {
                File.WriteAllText(path, "%PDF-overwritten");
                return CadPlotPage.Compute(document, document.ModelSpace, new CadPlotSettings(), DisplayBox.Empty);
            }

            public IReadOnlyList<CadPlotPage> PublishPdf(
                CadDocument document,
                string path,
                IReadOnlyList<CadRemotePlotRequest> sheets
            )
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, "%PDF-published-overwritten");
                CadPlotPage page = CadPlotPage.Compute(
                    document,
                    document.ModelSpace,
                    new CadPlotSettings(),
                    DisplayBox.Empty
                );
                return sheets.Select(_ => page).ToList();
            }
        }

        private static CadRemoteServer ServeWithOutput(Harness harness, OutputStubHost host)
        {
            var server = new CadRemoteServer(
                host,
                new InlineDispatcher(host.Gate),
                harness.Folder,
                Guid.NewGuid().ToString("N").Substring(0, 8)
            );
            server.Start();
            return server;
        }

        private static void AssertRefused(Action call, string expectedSubstring)
        {
            CadRemoteException refused = Assert.Throws<CadRemoteException>(call);
            Assert.DoesNotContain("could not do the request", refused.Message);
            Assert.Contains(expectedSubstring, refused.Message);
        }

        [Fact]
        public void SaveCopy_RefusesOwnFileAndOtherOpenDrawing_ThroughExtendedAndDevicePaths()
        {
            var harness = new Harness();
            using (harness)
            {
                string folder = Path.Combine(harness.Folder, "A long folder name for plans");
                Directory.CreateDirectory(folder);
                string own = Path.Combine(folder, "first drawing of the plate.dxf");
                string other = Path.Combine(folder, "second drawing of the plate.dxf");
                CadDocument.From(SampleDatabase()).SaveAs(own);
                CadDocument.From(SampleDatabase()).SaveAs(other);

                CadDocument otherDoc = CadDocument.Open(other);
                CadDocument ownDoc = CadDocument.Open(own);
                // Modify the open drawing in memory so any accidental SaveCopy overwrite changes the file bytes.
                ownDoc.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(99, 99, 0)));

                var host = new TestHost();
                host.Add(otherDoc);
                host.Add(ownDoc);
                harness.Serve(host);

                CadRemoteDocument remote = harness.Connect().Documents.Single(d => d.IsActive);
                byte[] ownBefore = File.ReadAllBytes(own);
                byte[] otherBefore = File.ReadAllBytes(other);
                string shortOwn = Short(own);
                string shortOther = Short(other);

                string[] ownAliases =
                {
                    @"\\?\" + own,
                    @"\\.\" + own,
                    @"\\?\" + own.ToUpperInvariant(),
                    @"\\.\" + own.ToUpperInvariant(),
                    @"\\?\" + shortOwn,
                    @"\\.\" + shortOwn,
                    @"\\.\" + own.Replace('\\', '/'),
                    @"\\.\" + Path.Combine(folder, "sub", "..", "first drawing of the plate.dxf"),
                    "//./" + own.Replace('\\', '/'),
                    own.Replace('\\', '/'),
                };

                foreach (string alias in ownAliases)
                {
                    AssertRefused(() => remote.SaveCopy(alias, "dxf", null, true), "own file");
                    Assert.Equal(ownBefore, File.ReadAllBytes(own));
                }

                string[] otherAliases =
                {
                    @"\\?\" + other,
                    @"\\.\" + other,
                    @"\\?\" + other.ToUpperInvariant(),
                    @"\\.\" + other.ToUpperInvariant(),
                    @"\\?\" + shortOther,
                    @"\\.\" + shortOther,
                    @"\\.\" + other.Replace('\\', '/'),
                };

                foreach (string alias in otherAliases)
                {
                    AssertRefused(() => remote.SaveCopy(alias, "dxf", null, true), "open in the app");
                    Assert.Equal(otherBefore, File.ReadAllBytes(other));
                }
            }
        }

        [Fact]
        public void SaveCopy_RefusesPlainPath_WhenOpenDrawingWasOpenedWithExtendedPrefix()
        {
            var harness = new Harness();
            using (harness)
            {
                string own = Path.Combine(harness.Folder, "extended-open.dxf");
                CadDocument.From(SampleDatabase()).SaveAs(own);
                CadDocument doc = CadDocument.Open(@"\\?\" + own);
                doc.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 50, 0)));

                var host = new TestHost();
                host.Add(doc);
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                byte[] before = File.ReadAllBytes(own);

                AssertRefused(() => remote.SaveCopy(own, "dxf", null, true), "own file");
                AssertRefused(() => remote.SaveCopy(@"\\.\" + own, "dxf", null, true), "own file");
                Assert.Equal(before, File.ReadAllBytes(own));
            }
        }

        [Fact]
        public void PlotPdf_PublishPdf_ExportSvg_AndExportToFile_RefuseOwnFileThroughExtendedAndDevicePaths()
        {
            var harness = new Harness();
            using (harness)
            {
                string ownPdf = Path.Combine(harness.Folder, "sheet.pdf");
                string ownSvg = Path.Combine(harness.Folder, "sheet.svg");
                string ownJson = Path.Combine(harness.Folder, "sheet.json");
                CadDocument.From(SampleDatabase()).SaveAs(ownPdf);
                CadDocument.From(SampleDatabase()).SaveAs(ownSvg);
                CadDocument.From(SampleDatabase()).SaveAs(ownJson);

                var host = new OutputStubHost();
                host.Add(CadDocument.Open(ownPdf));
                host.Add(CadDocument.Open(ownSvg));
                host.Add(CadDocument.Open(ownJson));

                using (ServeWithOutput(harness, host))
                {
                    CadApplication app = harness.Connect();
                    CadRemoteDocument pdfDoc = app.Documents.Single(d => d.Name == "sheet.pdf");
                    CadRemoteDocument svgDoc = app.Documents.Single(d => d.Name == "sheet.svg");
                    CadRemoteDocument jsonDoc = app.Documents.Single(d => d.Name == "sheet.json");

                    byte[] pdfBefore = File.ReadAllBytes(ownPdf);
                    byte[] svgBefore = File.ReadAllBytes(ownSvg);
                    byte[] jsonBefore = File.ReadAllBytes(ownJson);

                    foreach (string prefix in new[] { @"\\?\", @"\\.\" })
                    {
                        AssertRefused(
                            () => pdfDoc.PlotPdf(prefix + ownPdf, true, new CadRemotePlotRequest()),
                            "own file"
                        );
                        AssertRefused(
                            () => pdfDoc.PublishPdf(prefix + ownPdf, true, new[] { new CadRemotePlotRequest() }),
                            "own file"
                        );
                        AssertRefused(
                            () => svgDoc.ExportSvg(prefix + ownSvg, true, new CadRemoteRenderRequest()),
                            "own file"
                        );
                        AssertRefused(
                            () => jsonDoc.ExportToFile("json", null, 0.001, prefix + ownJson, true),
                            "own file"
                        );
                    }

                    // Cross-document check: pdfDoc must not overwrite svgDoc's or jsonDoc's open file either.
                    AssertRefused(
                        () => pdfDoc.ExportSvg(@"\\?\" + ownSvg, true, new CadRemoteRenderRequest()),
                        "open in the app"
                    );
                    AssertRefused(
                        () => pdfDoc.ExportToFile("json", null, 0.001, @"\\.\" + ownJson, true),
                        "open in the app"
                    );

                    Assert.Equal(pdfBefore, File.ReadAllBytes(ownPdf));
                    Assert.Equal(svgBefore, File.ReadAllBytes(ownSvg));
                    Assert.Equal(jsonBefore, File.ReadAllBytes(ownJson));
                }
            }
        }

        [Fact]
        public void InvalidExtendedAndDevicePaths_AreRefusedInWords_NeverInternalError()
        {
            var harness = new Harness();
            using (harness)
            {
                var host = new TestHost();
                host.Add(CadDocument.From(SampleDatabase(), "A-101.dxf"));
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                string sub = Path.Combine(harness.Folder, "sub");
                Directory.CreateDirectory(sub);

                string[] invalidDxf =
                {
                    @"\\?\" + sub + @"\..\dd.dxf",
                    @"\\?\" + sub + @"\.\dot.dxf",
                    @"\\?\" + harness.Folder.Replace('\\', '/') + "/fwd.dxf",
                    "//?/" + harness.Folder.Replace('\\', '/') + "/fwd.dxf",
                    @"\\?\" + harness.Folder + @"\\double.dxf",
                    @"\\?\UNC\localhost\nonexistent_opencad2d_share_misc72\x.dxf",
                    @"\\?\UNC\localhost\x.dxf",
                    @"\\?\GLOBALROOT\Device\HarddiskVolume1\x.dxf",
                    @"\\.\GLOBALROOT\Device\HarddiskVolume1\x.dxf",
                    @"\\.\PhysicalDrive0.dxf",
                    @"\\.\pipe\x.dxf",
                    @"\\?\" + harness.Folder + @"\a*b.dxf",
                    @"\\?\" + harness.Folder + @"\a?b.dxf",
                };

                foreach (string bad in invalidDxf)
                {
                    CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                        remote.SaveCopy(bad, "dxf", null, true)
                    );
                    Assert.DoesNotContain("could not do the request", refused.Message);
                    Assert.False(string.IsNullOrWhiteSpace(refused.Message));
                }

                CadRemoteException exportRefused = Assert.Throws<CadRemoteException>(() =>
                    remote.ExportToFile(
                        "json",
                        null,
                        0.001,
                        @"\\?\UNC\localhost\nonexistent_opencad2d_share_misc72\x.json",
                        true
                    )
                );
                Assert.DoesNotContain("could not do the request", exportRefused.Message);
            }
        }

        [Fact]
        public void ExtendedPathWithTrailingSpaceOrDot_IsRefusedNamingTheReason()
        {
            var harness = new Harness();
            using (harness)
            {
                string own = Path.Combine(harness.Folder, "own.dxf");
                CadDocument.From(SampleDatabase()).SaveAs(own);
                var host = new TestHost();
                host.Add(CadDocument.Open(own));
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                byte[] before = File.ReadAllBytes(own);

                string[] badPaths =
                {
                    @"\\?\" + own + " ",
                    @"\\?\" + own + ".",
                    @"\\?\" + Path.Combine(harness.Folder, "bad.", "out.dxf"),
                    @"\\?\" + Path.Combine(harness.Folder, "bad ", "out.dxf"),
                };

                foreach (string bad in badPaths)
                {
                    AssertRefused(() => remote.SaveCopy(bad, "dxf", null, true), "ends in a space or dot");
                }

                Assert.Equal(before, File.ReadAllBytes(own));
            }
        }

        private static void CreateJunction(string linkPath, string targetPath)
        {
            var start = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c mklink /J \"" + linkPath + "\" \"" + targetPath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using (Process process = Process.Start(start))
            {
                process.WaitForExit(15000);
                Assert.Equal(0, process.ExitCode);
            }
        }

        [Fact]
        public void DirectoryJunction_ToOpenDrawingsFolder_IsRefusedForAllRemoteOutputs()
        {
            var harness = new Harness();
            using (harness)
            {
                string real = Path.Combine(harness.Folder, "real");
                string junc = Path.Combine(harness.Folder, "junc");
                Directory.CreateDirectory(real);
                CreateJunction(junc, real);

                try
                {
                    string ownDxf = Path.Combine(real, "own.dxf");
                    string otherDxf = Path.Combine(real, "other.dxf");
                    string ownPdf = Path.Combine(real, "own.pdf");
                    string ownSvg = Path.Combine(real, "own.svg");
                    string ownJson = Path.Combine(real, "own.json");

                    CadDocument.From(SampleDatabase()).SaveAs(ownDxf);
                    CadDocument.From(SampleDatabase()).SaveAs(otherDxf);
                    CadDocument.From(SampleDatabase()).SaveAs(ownPdf);
                    CadDocument.From(SampleDatabase()).SaveAs(ownSvg);
                    CadDocument.From(SampleDatabase()).SaveAs(ownJson);

                    CadDocument ownDoc = CadDocument.Open(ownDxf);
                    ownDoc.Database.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(77, 77, 0))
                    );

                    var host = new OutputStubHost();
                    host.Add(CadDocument.Open(otherDxf));
                    host.Add(CadDocument.Open(ownPdf));
                    host.Add(CadDocument.Open(ownSvg));
                    host.Add(CadDocument.Open(ownJson));
                    host.Add(ownDoc);

                    using (ServeWithOutput(harness, host))
                    {
                        CadApplication app = harness.Connect();
                        CadRemoteDocument dxfDoc = app.Documents.Single(d => d.Name == "own.dxf");
                        CadRemoteDocument pdfDoc = app.Documents.Single(d => d.Name == "own.pdf");
                        CadRemoteDocument svgDoc = app.Documents.Single(d => d.Name == "own.svg");
                        CadRemoteDocument jsonDoc = app.Documents.Single(d => d.Name == "own.json");

                        byte[] dxfBefore = File.ReadAllBytes(ownDxf);
                        byte[] otherBefore = File.ReadAllBytes(otherDxf);
                        byte[] pdfBefore = File.ReadAllBytes(ownPdf);
                        byte[] svgBefore = File.ReadAllBytes(ownSvg);
                        byte[] jsonBefore = File.ReadAllBytes(ownJson);

                        string juncOwn = Path.Combine(junc, "own.dxf");
                        string juncOther = Path.Combine(junc, "other.dxf");

                        foreach (string prefix in new[] { string.Empty, @"\\?\", @"\\.\" })
                        {
                            AssertRefused(() => dxfDoc.SaveCopy(prefix + juncOwn, "dxf", null, true), "own file");
                            AssertRefused(
                                () => dxfDoc.SaveCopy(prefix + juncOther, "dxf", null, true),
                                "open in the app"
                            );
                            AssertRefused(
                                () =>
                                    pdfDoc.PlotPdf(
                                        prefix + Path.Combine(junc, "own.pdf"),
                                        true,
                                        new CadRemotePlotRequest()
                                    ),
                                "own file"
                            );
                            AssertRefused(
                                () =>
                                    pdfDoc.PublishPdf(
                                        prefix + Path.Combine(junc, "own.pdf"),
                                        true,
                                        new[] { new CadRemotePlotRequest() }
                                    ),
                                "own file"
                            );
                            AssertRefused(
                                () =>
                                    svgDoc.ExportSvg(
                                        prefix + Path.Combine(junc, "own.svg"),
                                        true,
                                        new CadRemoteRenderRequest()
                                    ),
                                "own file"
                            );
                            AssertRefused(
                                () =>
                                    jsonDoc.ExportToFile(
                                        "json",
                                        null,
                                        0.001,
                                        prefix + Path.Combine(junc, "own.json"),
                                        true
                                    ),
                                "own file"
                            );
                        }

                        Assert.Equal(dxfBefore, File.ReadAllBytes(ownDxf));
                        Assert.Equal(otherBefore, File.ReadAllBytes(otherDxf));
                        Assert.Equal(pdfBefore, File.ReadAllBytes(ownPdf));
                        Assert.Equal(svgBefore, File.ReadAllBytes(ownSvg));
                        Assert.Equal(jsonBefore, File.ReadAllBytes(ownJson));
                    }
                }
                finally
                {
                    if (Directory.Exists(junc))
                    {
                        Directory.Delete(junc);
                    }
                }
            }
        }

        [Fact]
        public void LocalhostAdminShare_PlainExtendedAndDeviceUnc_IsRefusedForOwnFileAndWritesOtherFile()
        {
            var harness = new Harness();
            using (harness)
            {
                string own = Path.Combine(harness.Folder, "own.dxf");
                CadDocument.From(SampleDatabase()).SaveAs(own);

                Assert.True(own.Length >= 3 && own[1] == ':' && own[2] == '\\');
                string shareTail = own[0] + @"$\" + own.Substring(3);
                string adminPlain = @"\\localhost\" + shareTail;

                if (!File.Exists(adminPlain))
                {
                    _output.WriteLine(
                        "SKIPPED: administrative share " + adminPlain + " is not reachable on this machine."
                    );
                    return;
                }

                string adminExt = @"\\?\UNC\localhost\" + shareTail;
                string adminDev = @"\\.\UNC\localhost\" + shareTail;

                CadDocument doc = CadDocument.Open(own);
                doc.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(88, 88, 0)));

                var host = new TestHost();
                host.Add(doc);
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                byte[] before = File.ReadAllBytes(own);

                foreach (string alias in new[] { adminPlain, adminExt, adminDev })
                {
                    AssertRefused(() => remote.SaveCopy(alias, "dxf", null, true), "own file");
                    Assert.Equal(before, File.ReadAllBytes(own));
                }

                // A legitimate \\?\UNC\localhost\<drive>$\ path to a different file still writes.
                string other = Path.Combine(harness.Folder, "other-unc.dxf");
                string otherExt = @"\\?\UNC\localhost\" + other[0] + @"$\" + other.Substring(3);
                CadRemoteSavedCopy saved = remote.SaveCopy(otherExt, "dxf", null, false);
                Assert.True(File.Exists(other));
                Assert.True(saved.Bytes > 0);
            }
        }

        [Fact]
        public void LockedOutputFile_IsRefusedInWords_NeverInternalError()
        {
            var harness = new Harness();
            using (harness)
            {
                string own = Path.Combine(harness.Folder, "own.dxf");
                CadDocument.From(SampleDatabase()).SaveAs(own);
                var host = new OutputStubHost();
                host.Add(CadDocument.Open(own));

                using (ServeWithOutput(harness, host))
                {
                    CadRemoteDocument remote = harness.Connect().Documents.Single();
                    string lockedDxf = Path.Combine(harness.Folder, "locked.dxf");
                    string lockedPdf = Path.Combine(harness.Folder, "locked.pdf");
                    string lockedJson = Path.Combine(harness.Folder, "locked.json");

                    using (new FileStream(lockedDxf, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                    using (new FileStream(lockedPdf, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                    using (new FileStream(lockedJson, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                    {
                        CadRemoteException dxfErr = Assert.Throws<CadRemoteException>(() =>
                            remote.SaveCopy(lockedDxf, "dxf", null, true)
                        );
                        CadRemoteException pdfErr = Assert.Throws<CadRemoteException>(() =>
                            remote.PlotPdf(lockedPdf, true, new CadRemotePlotRequest())
                        );
                        CadRemoteException jsonErr = Assert.Throws<CadRemoteException>(() =>
                            remote.ExportToFile("json", null, 0.001, lockedJson, true)
                        );

                        Assert.DoesNotContain("could not do the request", dxfErr.Message);
                        Assert.DoesNotContain("own file", dxfErr.Message);
                        Assert.DoesNotContain("could not do the request", pdfErr.Message);
                        Assert.DoesNotContain("own file", pdfErr.Message);
                        Assert.DoesNotContain("could not do the request", jsonErr.Message);
                        Assert.DoesNotContain("own file", jsonErr.Message);
                    }
                }
            }
        }

        private static void RunIcacls(string arguments)
        {
            var start = new ProcessStartInfo
            {
                FileName = "icacls.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using (Process process = Process.Start(start))
            {
                process.WaitForExit(15000);
                Assert.Equal(0, process.ExitCode);
            }
        }

        [Fact]
        public void UnreadableTarget_IsRefusedAsUnknown_NotAsOwnFile_AndUnreadableOtherDrawingDoesNotBlockUnrelatedOverwrite()
        {
            var harness = new Harness();
            string self = Path.Combine(harness.Folder, "self");
            string deniedTarget = Path.Combine(harness.Folder, "denied.dxf");
            string unreadableOther = Path.Combine(harness.Folder, "unreadable-other.dxf");
            string user = Environment.UserName;
            bool deniedAclSet = false;
            bool otherAclSet = false;

            using (harness)
            {
                try
                {
                    string own = Path.Combine(harness.Folder, "own.dxf");
                    string unrelated = Path.Combine(harness.Folder, "unrelated.dxf");
                    string sameNameSub = Path.Combine(harness.Folder, "sub");
                    Directory.CreateDirectory(sameNameSub);
                    string sameNameTarget = Path.Combine(sameNameSub, "unreadable-other.dxf");

                    CadDocument.From(SampleDatabase()).SaveAs(own);
                    CadDocument.From(SampleDatabase()).SaveAs(unreadableOther);
                    File.WriteAllText(deniedTarget, "denied");
                    File.WriteAllText(unrelated, "old-unrelated");
                    File.WriteAllText(sameNameTarget, "keep-same-name");

                    CadDocument ownDoc = CadDocument.Open(own);
                    CadDocument otherDoc = CadDocument.Open(unreadableOther);

                    CreateJunction(self, self);
                    RunIcacls("\"" + deniedTarget + "\" /deny \"" + user + ":(F)\"");
                    deniedAclSet = true;
                    RunIcacls("\"" + unreadableOther + "\" /deny \"" + user + ":(F)\"");
                    otherAclSet = true;

                    var host = new TestHost();
                    host.Add(otherDoc);
                    host.Add(ownDoc);
                    harness.Serve(host);
                    CadRemoteDocument remote = harness.Connect().Documents.Single(d => d.IsActive);

                    // 1. Self-referencing junction target: refused as Unknown, NOT falsely as "own file".
                    CadRemoteException selfErr = Assert.Throws<CadRemoteException>(() =>
                        remote.SaveCopy(Path.Combine(self, "x.dxf"), "dxf", null, true)
                    );
                    Assert.DoesNotContain("could not do the request", selfErr.Message);
                    Assert.DoesNotContain("own file", selfErr.Message);
                    Assert.Contains("Cannot tell whether", selfErr.Message);

                    // 2. Deny-ACL target: refused as Unknown, NOT falsely as "own file".
                    CadRemoteException deniedErr = Assert.Throws<CadRemoteException>(() =>
                        remote.SaveCopy(deniedTarget, "dxf", null, true)
                    );
                    Assert.DoesNotContain("could not do the request", deniedErr.Message);
                    Assert.DoesNotContain("own file", deniedErr.Message);
                    Assert.Contains("Cannot tell whether", deniedErr.Message);

                    // 3. Unreadable other open drawing MUST NOT block overwriting an unrelated existing file.
                    CadRemoteSavedCopy ok = remote.SaveCopy(unrelated, "dxf", null, true);
                    Assert.True(ok.Bytes > 0);
                    Assert.NotEqual("old-unrelated", File.ReadAllText(unrelated));

                    // 4. Unreadable other open drawing DOES refuse an existing file with the same file name as Unknown.
                    CadRemoteException sameNameErr = Assert.Throws<CadRemoteException>(() =>
                        remote.SaveCopy(sameNameTarget, "dxf", null, true)
                    );
                    Assert.DoesNotContain("could not do the request", sameNameErr.Message);
                    Assert.DoesNotContain("That is the file of the drawing", sameNameErr.Message);
                    Assert.Contains("Cannot tell whether", sameNameErr.Message);
                    Assert.Equal("keep-same-name", File.ReadAllText(sameNameTarget));
                }
                finally
                {
                    if (Directory.Exists(self))
                    {
                        Directory.Delete(self);
                    }

                    if (deniedAclSet)
                    {
                        try
                        {
                            RunIcacls("\"" + deniedTarget + "\" /remove:d \"" + user + "\"");
                        }
                        catch (Exception) { }
                    }

                    if (otherAclSet)
                    {
                        try
                        {
                            RunIcacls("\"" + unreadableOther + "\" /remove:d \"" + user + "\"");
                        }
                        catch (Exception) { }
                    }
                }
            }
        }

        [Fact]
        public void ValidExtendedAndDevicePathsToOtherFiles_StillWrite_IncludingLongPaths_AndRespectOverwrite()
        {
            var harness = new Harness();
            using (harness)
            {
                var host = new TestHost();
                host.Add(CadDocument.From(SampleDatabase(), "A-101.dxf"));
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                string extOut = @"\\?\" + Path.Combine(harness.Folder, "ext-out.dxf");
                string devOut = @"\\.\" + Path.Combine(harness.Folder, "dev-out.dxf");

                CadRemoteSavedCopy r1 = remote.SaveCopy(extOut, "dxf", null, false);
                CadRemoteSavedCopy r2 = remote.SaveCopy(devOut, "dxf", null, false);

                Assert.True(File.Exists(extOut));
                Assert.True(File.Exists(devOut));
                Assert.True(r1.Bytes > 0);
                Assert.True(r2.Bytes > 0);

                AssertRefused(() => remote.SaveCopy(extOut, "dxf", null, false), "is there already");
                AssertRefused(() => remote.SaveCopy(devOut, "dxf", null, false), "is there already");

                // A >260-character \\?\ path must still write cleanly and still enforce overwrite and own-file guards.
                string deep = harness.Folder;

                for (int i = 0; i < 6; i++)
                {
                    deep = Path.Combine(deep, "segment_long_folder_name_" + i + "_padding");
                }

                string longOut = @"\\?\" + Path.Combine(deep, "long-out.dxf");
                Assert.True(longOut.Length > 280);

                CadRemoteSavedCopy r3 = remote.SaveCopy(longOut, "dxf", null, false);
                Assert.True(File.Exists(longOut));
                Assert.True(r3.Bytes > 0);
                AssertRefused(() => remote.SaveCopy(longOut, "dxf", null, false), "is there already");
            }
        }

        [Fact]
        public void StripExtendedPrefix_NormalisesDriveAndUncExtendedStringsWithoutTouchingNetwork()
        {
            Assert.Equal(
                @"\\host.invalid\share\plans\own.dxf",
                CadLoadSecurity.StripExtendedPrefix(@"\\?\UNC\host.invalid\share\plans\own.dxf")
            );
            Assert.Equal(
                @"\\HOST.INVALID\SHARE\PLANS\OWN.DXF",
                CadLoadSecurity.StripExtendedPrefix(@"\\?\unc\HOST.INVALID\SHARE\PLANS\OWN.DXF")
            );
            Assert.Equal(@"C:\Plans\own.dxf", CadLoadSecurity.StripExtendedPrefix(@"\\?\C:\Plans\own.dxf"));
            Assert.Equal(@"C:\Plans\own.dxf", CadLoadSecurity.StripExtendedPrefix(@"C:\Plans\own.dxf"));
        }
    }
}
