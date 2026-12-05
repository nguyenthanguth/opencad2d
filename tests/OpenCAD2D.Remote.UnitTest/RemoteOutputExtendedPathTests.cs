using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// Extended-length (<c>\\?\</c>) and Win32 device (<c>\\.\</c>) paths on every Remote request that writes a file: the open
    /// drawing's own file (and another open drawing's file) is never overwritten through any spelling of its path, valid
    /// extended paths to other files still work, and invalid <c>\\?\</c> forms are refused in words instead of an internal error.
    /// </summary>
    public class RemoteOutputExtendedPathTests
    {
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
                    @"\\?\UNC\nosuchsrv\share\x.dxf",
                    @"\\?\UNC\nosuchsrv\x.dxf",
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
                    remote.ExportToFile("json", null, 0.001, @"\\?\UNC\nosuchsrv\share\x.json", true)
                );
                Assert.DoesNotContain("could not do the request", exportRefused.Message);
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
        public void CanonicalPath_NormalisesPlainExtendedDeviceAndUncExtendedSpellingsToOneForm()
        {
            string plainUnc = @"\\server\share\plans\own.dxf";
            string[] uncVariants =
            {
                @"\\?\UNC\server\share\plans\own.dxf",
                @"\\?\unc\SERVER\SHARE\PLANS\OWN.DXF",
                @"\\.\UNC\server\share\plans\own.dxf",
                @"//./unc/server/share/plans/sub/../own.dxf",
            };

            string expectedUnc = CadRemoteServer.CanonicalPath(plainUnc);

            foreach (string variant in uncVariants)
            {
                Assert.Equal(expectedUnc, CadRemoteServer.CanonicalPath(variant), StringComparer.OrdinalIgnoreCase);
            }

            string plainDrive = @"C:\Plans\own.dxf";
            string[] driveVariants =
            {
                @"\\?\C:\Plans\own.dxf",
                @"\\?\c:\PLANS\OWN.DXF",
                @"\\.\C:\Plans\own.dxf",
                @"\\.\c:/Plans/sub/../own.dxf",
                @"//./C:/Plans/own.dxf",
            };

            string expectedDrive = CadRemoteServer.CanonicalPath(plainDrive);

            foreach (string variant in driveVariants)
            {
                Assert.Equal(expectedDrive, CadRemoteServer.CanonicalPath(variant), StringComparer.OrdinalIgnoreCase);
            }
        }
    }
}
