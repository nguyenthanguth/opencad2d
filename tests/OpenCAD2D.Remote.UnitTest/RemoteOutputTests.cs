using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// The requests that make a file in the app or answer a number for the drawing as it stands: a copy, an audit, a timing and an
    /// export to a file, which the engine does itself; and the pictures and plots that need a host which can draw, which a host
    /// without one refuses in words.
    /// </summary>
    public class RemoteOutputTests
    {
        private static (Harness harness, CadDocument document, CadRemoteDocument remote) Start()
        {
            var harness = new Harness();
            var host = new TestHost();
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 0)));
            CadDocument document = CadDocument.From(db, "A-101.dxf");
            host.Add(document);
            harness.Serve(host);
            return (harness, document, harness.Connect().Documents.Single());
        }

        [Fact]
        public void AHostThatCannotDraw_RefusesAPictureAPlotAndAnSvgInWords_AndTheRestOfTheAppWorks()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                string file = Path.Combine(harness.Folder, "a.pdf");

                CadRemoteException picture = Assert.Throws<CadRemoteException>(() =>
                    remote.RenderPng(new CadRemoteRenderRequest())
                );
                Assert.Contains("cannot draw from outside", picture.Message);
                Assert.Contains(
                    "cannot draw from outside",
                    Assert
                        .Throws<CadRemoteException>(() => remote.PlotPdf(file, false, new CadRemotePlotRequest()))
                        .Message
                );
                Assert.Contains(
                    "cannot draw from outside",
                    Assert
                        .Throws<CadRemoteException>(() =>
                            remote.PublishPdf(file, false, new[] { new CadRemotePlotRequest() })
                        )
                        .Message
                );
                Assert.Contains(
                    "cannot draw from outside",
                    Assert
                        .Throws<CadRemoteException>(() =>
                            remote.ExportSvg(Path.Combine(harness.Folder, "a.svg"), false, new CadRemoteRenderRequest())
                        )
                        .Message
                );
                Assert.False(File.Exists(file));
                Assert.Equal(2, remote.GetObjects(new CadObjectFilter()).Count);
            }
        }

        [Fact]
        public void ACopy_IsWrittenByTheApp_AsADxfAndADwg_AndTheDrawingStaysAsItWas()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                string dxf = Path.Combine(harness.Folder, "copy.dxf");
                string dwg = Path.Combine(harness.Folder, "copy.dwg");

                CadRemoteSavedCopy asDxf = remote.SaveCopy(dxf, "dxf", "AC1027", false);
                CadRemoteSavedCopy asDwg = remote.SaveCopy(dwg, "dwg", "AC1024", false);

                Assert.Equal(dxf, asDxf.Path);
                Assert.Equal(new FileInfo(dxf).Length, asDxf.Bytes);
                Assert.Equal(new FileInfo(dwg).Length, asDwg.Bytes);
                Assert.Equal("AC1024", Encoding.ASCII.GetString(File.ReadAllBytes(dwg), 0, 6));
                Assert.Equal(2, CadDocument.Open(dxf).ModelSpace.Block.Count(e => !e.IsErased));
                Assert.Equal(2, CadDocument.Open(dwg).ModelSpace.Block.Count(e => !e.IsErased));
                Assert.False(document.HasFile);
                Assert.Equal("A-101.dxf", document.Title);
            }
        }

        [Fact]
        public void ACopy_IsRefusedForAFileThatIsThereARelativePathAnotherExtensionOrAFormatNobodyKnows()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                string taken = Path.Combine(harness.Folder, "taken.dxf");
                File.WriteAllText(taken, "keep");

                Assert.Contains(
                    "is there already",
                    Assert.Throws<CadRemoteException>(() => remote.SaveCopy(taken, "dxf", null, false)).Message
                );
                Assert.Equal("keep", File.ReadAllText(taken));
                Assert.Contains(
                    "full path",
                    Assert.Throws<CadRemoteException>(() => remote.SaveCopy("copy.dxf", "dxf", null, false)).Message
                );
                Assert.Contains(
                    ".dxf",
                    Assert
                        .Throws<CadRemoteException>(() =>
                            remote.SaveCopy(Path.Combine(harness.Folder, "copy.dwg"), "dxf", null, false)
                        )
                        .Message
                );
                Assert.Contains(
                    "dxf or dwg",
                    Assert
                        .Throws<CadRemoteException>(() =>
                            remote.SaveCopy(Path.Combine(harness.Folder, "copy.svg"), "svg", null, false)
                        )
                        .Message
                );
                Assert.Equal(
                    1,
                    Directory.GetFiles(harness.Folder, "*.*").Count(f => !f.EndsWith(".json", StringComparison.Ordinal))
                );

                remote.SaveCopy(taken, "dxf", null, true);
                Assert.NotEqual("keep", File.ReadAllText(taken));
            }
        }

        [Fact]
        public void TheOpenDrawingsOwnFile_IsNeverWrittenByACopyWhateverOverwriteSays()
        {
            var harness = new Harness();
            using (harness)
            {
                string own = Path.Combine(harness.Folder, "own.dxf");
                var db = new DxfDatabase("AC1027");
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                CadDocument.From(db).SaveAs(own);
                var host = new TestHost();
                host.Add(CadDocument.Open(own));
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                byte[] before = File.ReadAllBytes(own);

                Assert.Contains(
                    "own file",
                    Assert.Throws<CadRemoteException>(() => remote.SaveCopy(own, "dxf", null, true)).Message
                );
                Assert.Equal(before, File.ReadAllBytes(own));
            }
        }

        [Fact]
        public void AnAudit_OfASoundDrawing_FindsNothing_AndWritesNothingIntoIt()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                string before = Path.Combine(harness.Folder, "before.dxf");
                string after = Path.Combine(harness.Folder, "after.dxf");
                remote.SaveCopy(before, "dxf", null, false);

                CadRemoteAuditReport report = remote.Audit();

                remote.SaveCopy(after, "dxf", null, false);
                Assert.Equal(0, report.Found);
                Assert.Empty(report.Kinds);
                Assert.Empty(report.Messages);
                Assert.Equal(File.ReadAllBytes(before), File.ReadAllBytes(after));
                Assert.False(document.IsModified);
            }
        }

        [Fact]
        public void AnAudit_OfADrawingWithAnInsertOfNoBlock_CountsItByKind_WithItsSentence_AsTheCoreDoes()
        {
            var harness = new Harness();
            using (harness)
            {
                var db = new DxfDatabase("AC1027");
                var block = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
                db.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));

                // The INSERT names a block the drawing has not.
                string text = Regex.Replace(
                    db.ToText(),
                    @"(\r?\n  0\r?\nINSERT\r?\n.*?\r?\n  2\r?\n)DOOR",
                    "$1NOPE",
                    RegexOptions.Singleline
                );
                CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "A-102.dxf");
                DxfRepairReport expected = document.Database.Audit(false);
                var host = new TestHost();
                host.Add(document);
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                CadRemoteAuditReport report = remote.Audit();

                Assert.True(expected.Count >= 1, "The drawing was meant to have an error.");
                Assert.Equal(expected.Count, report.Found);
                Assert.Equal(report.Found, report.Kinds.Values.Sum());
                Assert.Equal(report.Kinds.Keys.OrderBy(k => k, StringComparer.Ordinal), report.Kinds.Keys);
                Assert.Equal(expected.Repairs.Take(20).Select(r => r.Message), report.Messages);
                Assert.Equal(
                    expected
                        .Repairs.GroupBy(r => r.Kind.ToString())
                        .OrderBy(g => g.Key, StringComparer.Ordinal)
                        .Select(g => g.Key + "=" + g.Count()),
                    report.Kinds.Select(k => k.Key + "=" + k.Value)
                );
            }
        }

        [Fact]
        public void ARegenIsTimedInTheApp_OneNumberARun_AndAnythingElseOrTooManyRunsIsRefused()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                double[] times = remote.Timings("regen", null, 3);

                Assert.Equal(3, times.Length);
                Assert.All(times, t => Assert.True(t >= 0.0));
                Assert.Contains(
                    "regen or render",
                    Assert.Throws<CadRemoteException>(() => remote.Timings("open", null, 1)).Message
                );
                Assert.Contains(
                    "1 to 20",
                    Assert.Throws<CadRemoteException>(() => remote.Timings("regen", null, 21)).Message
                );
                Assert.Contains(
                    "1 to 20",
                    Assert.Throws<CadRemoteException>(() => remote.Timings("regen", null, 0)).Message
                );
                Assert.Contains(
                    "cannot draw from outside",
                    Assert.Throws<CadRemoteException>(() => remote.Timings("render", null, 1)).Message
                );
            }
        }

        [Fact]
        public void TheExport_WrittenByTheApp_IsTheTextTheCoreWrites_AndTheAnswerHoldsNoText()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                string json = Path.Combine(harness.Folder, "drawing.json");
                string graph = Path.Combine(harness.Folder, "graph.json");

                CadRemoteFileResult written = remote.ExportToFile("json", null, 0.001, json, false);
                CadRemoteFileResult graphed = remote.ExportToFile("graph", "Model", 0.001, graph, false);

                Assert.Equal(json, written.Path);
                Assert.Equal(CadDrawingJson.Write(document, null), File.ReadAllText(json, new UTF8Encoding(false)));
                Assert.Equal(new FileInfo(json).Length, written.Bytes);
                Assert.Equal(
                    CadDrawingGraph.Build(document, "Model", 0.001).ToJson(),
                    File.ReadAllText(graph, new UTF8Encoding(false))
                );
                Assert.Equal(new FileInfo(graph).Length, graphed.Bytes);
                Assert.Equal(new byte[] { (byte)'{' }, File.ReadAllBytes(json).Take(1).ToArray());

                // The answer is the path and the bytes: the text is not in it.
                string raw = Path.Combine(harness.Folder, "raw.json");
                JsonObject answer = harness
                    .Connect()
                    .Connection.Request(
                        new JsonObject()
                            .Set("op", RemoteOps.Export)
                            .Set("doc", (long)remote.Id)
                            .Set("what", "json")
                            .Set("path", raw)
                    );
                Assert.Null(answer.Get("text"));
                Assert.Equal(raw, answer.GetString("path"));
                Assert.True(RemoteJson.Write(answer).Length < 300);
                Assert.Contains(
                    "is there already",
                    Assert
                        .Throws<CadRemoteException>(() => remote.ExportToFile("json", null, 0.001, json, false))
                        .Message
                );
                Assert.Contains(
                    ".json",
                    Assert
                        .Throws<CadRemoteException>(() =>
                            remote.ExportToFile("json", null, 0.001, Path.Combine(harness.Folder, "a.txt"), false)
                        )
                        .Message
                );
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetShortPathNameW")]
        private static extern uint GetShortPathName(string longPath, StringBuilder shortPath, uint size);

        private static string Short(string path)
        {
            var text = new StringBuilder(520);
            return GetShortPathName(path, text, (uint)text.Capacity) > 0 ? text.ToString() : path;
        }

        [Fact]
        public void AnAuditThatFixesNothing_LeavesAnEntityOfANumberNotFiniteInTheLiveDrawing()
        {
            var harness = new Harness();
            using (harness)
            {
                var db = new DxfDatabase("AC1027");
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(10, 10, 0)));

                // The start of the first LINE has no number: group 10 is NaN.
                string text = new Regex(
                    @"(\r?\n  0\r?\nLINE\r?\n.*?\r?\n 10\r?\n)[^\r\n]+",
                    RegexOptions.Singleline
                ).Replace(db.ToText(), "${1}NaN", 1);
                CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "A-103.dxf");
                string before = document.Database.ToText();
                int entities = document.ModelSpace.Block.Count(e => !e.IsErased);
                var host = new TestHost();
                host.Add(document);
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                CadRemoteAuditReport report = remote.Audit();

                Assert.Equal(new[] { "NonFiniteNumber" }, report.Kinds.Keys.ToArray());
                Assert.Equal(1, report.Found);
                Assert.Equal(before, document.Database.ToText());
                Assert.Equal(entities, document.ModelSpace.Block.Count(e => !e.IsErased));
                Assert.False(document.IsModified);
            }
        }

        /// <summary>An app that answers the hello (with the features a test gives it, or none) and one drawing, and writes down the ops it is asked.</summary>
        private sealed class FakeApp : IDisposable
        {
            private readonly NamedPipeServerStream _pipe;
            private readonly Thread _serve;
            private readonly System.Collections.Concurrent.ConcurrentQueue<string> _ops =
                new System.Collections.Concurrent.ConcurrentQueue<string>();

            public FakeApp(object features, JsonObject exportAnswer)
            {
                Name = "OpenCAD2D.4243.fake" + Guid.NewGuid().ToString("N").Substring(0, 8);
                _pipe = new NamedPipeServerStream(Name, PipeDirection.InOut, 1);
                _serve = new Thread(() => Serve(features, exportAnswer)) { IsBackground = true };
                _serve.Start();
            }

            public string Name { get; }

            public string[] Ops => _ops.ToArray();

            private void Serve(object features, JsonObject exportAnswer)
            {
                try
                {
                    _pipe.WaitForConnection();
                    JsonObject request;

                    while ((request = RemoteFrames.Read(_pipe)) != null)
                    {
                        string op = request.GetString("op");
                        _ops.Enqueue(op);
                        var answer = new JsonObject().Set("id", request.GetLong("id")).Set("ok", true);

                        if (op == RemoteOps.Hello)
                        {
                            answer
                                .Set("protocol", (long)RemoteOps.Version)
                                .Set("processId", 4243L)
                                .Set("title", "Fake");

                            if (features != null)
                            {
                                answer.Set("features", features);
                            }
                        }
                        else if (op == RemoteOps.Documents)
                        {
                            answer.Set(
                                "documents",
                                new JsonArray(
                                    new object[]
                                    {
                                        new JsonObject()
                                            .Set("id", 1L)
                                            .Set("name", "A.dxf")
                                            .Set("path", string.Empty)
                                            .Set("active", true)
                                            .Set("modified", false),
                                    }
                                )
                            );
                        }
                        else if (op == RemoteOps.Export)
                        {
                            foreach (KeyValuePair<string, object> member in exportAnswer.Members)
                            {
                                answer.Set(member.Key, member.Value);
                            }
                        }

                        RemoteFrames.Write(_pipe, answer);
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException) { }
            }

            public void Dispose()
            {
                _pipe.Dispose();
                _serve.Join(2000);
            }
        }

        [Fact]
        public void AnExportToAFile_IsNotSentToAnAppThatDoesNotWriteOne_AndAnAnswerWithNoPathIsRefused()
        {
            using (var old = new FakeApp(null, new JsonObject().Set("text", "{}")))
            using (var app = new CadApplication(old.Name, "token"))
            {
                CadRemoteDocument remote = app.Documents.Single();

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    remote.ExportToFile("json", null, 0.001, @"C:\plans\a.json", false)
                );

                Assert.Contains("does not write an export to a file", refused.Message);
                Assert.DoesNotContain(RemoteOps.Export, old.Ops);
            }

            using (
                var odd = new FakeApp(new JsonArray(new object[] { "exportPath" }), new JsonObject().Set("text", "{}"))
            )
            using (var app = new CadApplication(odd.Name, "token"))
            {
                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    app.Documents.Single().ExportToFile("json", null, 0.001, @"C:\plans\a.json", false)
                );

                Assert.Contains("has no path", refused.Message);
            }
        }

        [Fact]
        public void APublishWithASheetOfAScaleAndFitOrAPaperNobodyKnows_IsRefusedNamingTheSheet_BeforeAnythingIsWritten()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                string folder = Path.Combine(harness.Folder, "later");
                string file = Path.Combine(folder, "a.pdf");

                CadRemoteException both = Assert.Throws<CadRemoteException>(() =>
                    remote.PublishPdf(
                        file,
                        false,
                        new[]
                        {
                            new CadRemotePlotRequest { Scale = "1:10" },
                            new CadRemotePlotRequest { Scale = "1:10", Fit = true },
                        }
                    )
                );
                CadRemoteException paper = Assert.Throws<CadRemoteException>(() =>
                    remote.PublishPdf(
                        file,
                        false,
                        new[]
                        {
                            new CadRemotePlotRequest(),
                            new CadRemotePlotRequest { Paper = "Foolscap" },
                        }
                    )
                );
                CadRemoteException layout = Assert.Throws<CadRemoteException>(() =>
                    remote.PublishPdf(
                        file,
                        false,
                        new[]
                        {
                            new CadRemotePlotRequest(),
                            new CadRemotePlotRequest { Layout = "Nowhere" },
                        }
                    )
                );
                CadRemoteException single = Assert.Throws<CadRemoteException>(() =>
                    remote.PlotPdf(file, false, new CadRemotePlotRequest { Scale = "1:10", Fit = true })
                );

                Assert.StartsWith("Sheet 2: ", both.Message);
                Assert.Contains("scale or fit", both.Message);
                Assert.StartsWith("Sheet 2: ", paper.Message);
                Assert.DoesNotContain("cannot draw", paper.Message);
                Assert.StartsWith("Sheet 2: ", layout.Message);
                Assert.Contains("Nowhere", layout.Message);
                Assert.Contains("scale or fit", single.Message);
                Assert.False(Directory.Exists(folder));
            }
        }

        [Fact]
        public void AnExportToAFileOfALayoutTheDrawingLacks_IsRefusedAndLeavesNoFolderBehind()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                string folder = Path.Combine(harness.Folder, "exports");

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    remote.ExportToFile("json", "Nowhere", 0.001, Path.Combine(folder, "a.json"), false)
                );
                CadRemoteException svg = Assert.Throws<CadRemoteException>(() =>
                    remote.ExportSvg(
                        Path.Combine(folder, "a.svg"),
                        false,
                        new CadRemoteRenderRequest { Layout = "Nowhere" }
                    )
                );

                Assert.Contains("no layout named Nowhere", refused.Message);
                Assert.Contains("no layout named Nowhere", svg.Message);
                Assert.False(Directory.Exists(folder));
            }
        }

        [Fact]
        public void TheFileOfTheDrawingOrOfAnotherOpenInTheApp_IsNeverWritten_ByAnyNameOfIt()
        {
            var harness = new Harness();
            using (harness)
            {
                string folder = Path.Combine(harness.Folder, "A long folder name for plans");
                Directory.CreateDirectory(folder);
                string[] files =
                {
                    Path.Combine(folder, "first drawing of the plate.dxf"),
                    Path.Combine(folder, "second drawing of the plate.dxf"),
                };
                var host = new TestHost();

                foreach (string file in files)
                {
                    var db = new DxfDatabase("AC1027");
                    db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                    CadDocument.From(db).SaveAs(file);
                }

                host.Add(CadDocument.Open(files[0]));
                host.Add(CadDocument.Open(files[1]));
                harness.Serve(host);
                CadRemoteDocument second = harness.Connect().Documents.Single(d => d.IsActive);
                byte[] before0 = File.ReadAllBytes(files[0]);
                byte[] before1 = File.ReadAllBytes(files[1]);
                string shortOwn = Short(files[1]);
                string shortOther = Short(files[0]);

                Assert.Contains(
                    "own file",
                    Assert.Throws<CadRemoteException>(() => second.SaveCopy(shortOwn, "dxf", null, true)).Message
                );
                Assert.Contains(
                    "open in the app",
                    Assert.Throws<CadRemoteException>(() => second.SaveCopy(files[0], "dxf", null, true)).Message
                );
                Assert.Contains(
                    "open in the app",
                    Assert.Throws<CadRemoteException>(() => second.SaveCopy(shortOther, "dxf", null, true)).Message
                );
                Assert.Equal(before0, File.ReadAllBytes(files[0]));
                Assert.Equal(before1, File.ReadAllBytes(files[1]));
            }
        }

        [Fact]
        public void TheOutputWords_AreAnnouncedByTheApp()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                System.Collections.Generic.IReadOnlyCollection<string> words = harness.Connect().Features;

                Assert.Superset(
                    new System.Collections.Generic.HashSet<string>(
                        new[]
                        {
                            "renderPng",
                            "plotPdf",
                            "publishPdf",
                            "exportSvg",
                            "saveCopy",
                            "audit",
                            "timings",
                            "exportPath",
                        }
                    ),
                    new System.Collections.Generic.HashSet<string>(words)
                );
            }
        }
    }
}
