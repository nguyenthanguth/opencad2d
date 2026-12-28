using System;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The commands that read a file on a share that is gone: they wait a moment and say so, not the 20 seconds Windows takes
    /// to give up. The share is a folder of the test that the probe is told to take for a server, never a real one.
    /// </summary>
    // The probe is one for the whole process: the classes that stand in for its servers run one at a time.
    [Collection("Share probe")]
    public sealed class DeadShareC53Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c53-" + Guid.NewGuid().ToString("N"));
        private readonly string _share;
        private readonly ManualResetEventSlim _answer = new ManualResetEventSlim(false);
        private readonly Func<string, string> _serverOf = CadShareProbe.Shared.ServerOf;
        private readonly Func<string, bool> _reach = CadShareProbe.Shared.Reach;
        private int _slow = 60000;

        public DeadShareC53Tests()
        {
            _share = Path.Combine(_folder, "share");
            Directory.CreateDirectory(_share);
        }

        public void Dispose()
        {
            _answer.Set();
            CadShareProbe.Shared.ServerOf = _serverOf;
            CadShareProbe.Shared.Reach = _reach;
            Directory.Delete(_folder, true);
        }

        // From here the folder is a server's that does not answer before so long.
        private void Silence(int answersAfter = 60000) => Silence(new[] { _share }, answersAfter);

        // As above, for several folders, each a server of its own.
        private void Silence(string[] shares, int answersAfter = 60000)
        {
            _slow = answersAfter;
            Func<string, string> serverOf = _serverOf;
            Func<string, bool> reach = _reach;
            CadShareProbe.Shared.ServerOf = path =>
                shares.FirstOrDefault(s => path.StartsWith(s, StringComparison.OrdinalIgnoreCase)) ?? serverOf(path);
            CadShareProbe.Shared.Reach = server =>
            {
                if (!shares.Contains(server))
                {
                    return reach(server);
                }

                _answer.Wait(_slow);
                return true;
            };
        }

        // A table that plots every colour red.
        private static void RedTable(string folder, string name)
        {
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();

            foreach (CadPlotStyle style in sheet.Styles)
            {
                style.Rgb = 0xFF0000;
            }

            sheet.Save(Path.Combine(folder, name));
        }

        // A drawing saved in a folder of its own, with a plot style folder of its own.
        private CadDocument Drawing(out string beside, out string styles)
        {
            beside = Path.Combine(_folder, "drawings");
            styles = Path.Combine(_folder, "styles");
            Directory.CreateDirectory(beside);
            CadPlotStyleFolder.EnsureBuiltIns(styles);
            CadDocument document = Blank();
            document.SaveAs(Path.Combine(beside, "plan.dxf"));
            document.PlotStyleFolder = styles;
            return document;
        }

        [Fact]
        public void ATableBesideTheDrawing_IsUsedAndSaidSo_WhereThePlotStyleFolderIsSilent()
        {
            CadDocument document = Drawing(out string beside, out string styles);
            RedTable(beside, "site.ctb");
            Silence(new[] { styles });

            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(document, "site.ctb");

            Assert.Equal(0xFF0000, resolver.PlottedColor(0x0000FF));
            Assert.Equal(
                "The plot style table site.ctb is not read: The server "
                    + styles
                    + " has not answered yet. The table of that name beside the drawing is used.",
                resolver.Warning
            );
        }

        [Fact]
        public void ADrawingsFolderThatIsSilent_IsSaidWhereThePlotStyleFolderLacksTheTable()
        {
            CadDocument document = Drawing(out string beside, out string styles);
            RedTable(beside, "site.ctb");
            RedTable(styles, "mine.ctb");
            Silence(new[] { beside });

            // The table of the plot style folder is read, and the drawing's folder not asked about.
            Assert.Null(CadPlotStyleResolver.Create(document, "mine.ctb").Warning);
            Assert.Equal(
                "The plot style table site.ctb is not read: The server "
                    + beside
                    + " has not answered yet. The plot is made without it.",
                CadPlotStyleResolver.Create(document, "site.ctb").Warning
            );
            Assert.Null(CadPlotStyleResolver.Create(document, "monochrome.ctb").Warning);
        }

        [Fact]
        public void BothFoldersSilent_AreSaidByTheFirstAsked()
        {
            CadDocument document = Drawing(out string beside, out string styles);
            RedTable(beside, "site.ctb");
            Silence(new[] { beside, styles });

            Assert.Equal(
                "The plot style table site.ctb is not read: The server "
                    + styles
                    + " has not answered yet. The plot is made without it.",
                CadPlotStyleResolver.Create(document, "site.ctb").Warning
            );
            Assert.EndsWith(
                " The built-in table of that name is used.",
                CadPlotStyleResolver.Create(document, "monochrome.ctb").Warning
            );
        }

        [Fact]
        public void QsaveOfADrawingWhoseShareIsSilent_SaysSoAndWritesNothing()
        {
            string file = Path.Combine(_share, "a.dwg");
            CadDocument document = Blank();
            document.SaveAs(file);
            byte[] before = File.ReadAllBytes(file);
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Silence();

            Run(session, "QSAVE");

            Assert.Contains("Cannot save " + file + ": The server ", Said(session));
            Assert.Equal(before, File.ReadAllBytes(file));
        }

        [Fact]
        public void HatchPatternFoldersOfASilentShare_AreNotHandedToTheLibrary()
        {
            CadDocument document = Blank();
            document.SupportFolders = new[] { _share };
            Assert.Contains(_share, document.PatternSearchPath.Split(';'));
            Silence();

            Assert.DoesNotContain(_share, document.PatternSearchPath.Split(';'));
        }

        private static string Said(CadCommandSession session) =>
            string.Join("\n", session.History.Select(h => h.ToString()));

        private string Linetypes()
        {
            string path = Path.Combine(_share, "c53.lin");
            File.WriteAllText(path, "*C53DASH,c53\r\nA,.5,-.25\r\n");
            return path;
        }

        [Fact]
        public void LinetypeLoad_OfAFileOnASilentShare_SaysSo()
        {
            string lin = Linetypes();
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Silence();

            Run(session, "-LINETYPE", "L", "C53DASH", lin, Enter);

            Assert.DoesNotContain(document.Database.LinetypeTable, l => l.Name == "C53DASH");
            Assert.Contains("Can't find file.", Said(session));
            Assert.Contains("has not answered yet.", Said(session));
        }

        [Fact]
        public void LinetypeLoad_OfAFileOnASlowShare_ReadsIt()
        {
            string lin = Linetypes();
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Silence(1000);

            Run(session, "-LINETYPE", "L", "C53DASH", lin, Enter);

            Assert.Contains(document.Database.LinetypeTable, l => l.Name == "C53DASH");
        }

        [Fact]
        public void PlotStyleTables_OfASilentShare_AreNotWaitedFor()
        {
            CadPlotStyleFolder.EnsureBuiltIns(_share);
            File.Copy(Path.Combine(_share, "monochrome.ctb"), Path.Combine(_share, "mine.ctb"));
            Silence();

            Assert.Empty(CadPlotStyleFolder.Names(_share, false));
            Assert.Null(CadPlotStyleFolder.Load(_share, "mine.ctb"));
            Assert.Null(CadPlotStyleFolder.Load(null, Path.Combine(_share, "mine.ctb")));

            // A table the presenter makes stands in for its file.
            Assert.NotNull(CadPlotStyleFolder.Load(_share, "monochrome.ctb"));
        }

        [Fact]
        public void APlotWithATableOfASilentShare_SaysWhatItUsesInstead()
        {
            CadDocument document = Blank();
            document.PlotStyleFolder = _share;
            CadPlotStyleFolder.EnsureBuiltIns(_share);
            Silence();

            Assert.Contains(
                "has not answered yet. The plot is made without it.",
                CadPlotStyleResolver.Create(document, "mine.ctb").Warning
            );
            Assert.Contains(
                "has not answered yet. The built-in table of that name is used.",
                CadPlotStyleResolver.Create(document, "monochrome.ctb").Warning
            );
            Assert.Null(CadPlotStyleResolver.Create(document, string.Empty).Warning);
        }

        [Fact]
        public void SaveOfANameOnASilentShare_SaysSoAndWritesNothing()
        {
            string file = Path.Combine(_share, "a.dwg");
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Silence();

            Run(session, "SAVE", file);

            Assert.Contains("Cannot save " + file + ": The server ", Said(session));
            Assert.False(File.Exists(file));
        }

        [Fact]
        public void AnExternalReferenceOnASilentShare_IsNotFound()
        {
            string child = Path.Combine(_share, "child.dxf");
            var source = new DxfDatabase("AC1027");
            source.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
            source.Save(child);
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-XREF", "A", child, P(0, 0), "1", "1", "0");
            Assert.NotNull(Assert.Single(document.Xrefs.GetReferences()).FoundAt);
            Silence();

            CadExternalReference row = Assert.Single(document.Xrefs.GetReferences());

            Assert.Null(row.FoundAt);
            Assert.Equal(CadReferenceStatus.NotFound, row.Status);
        }

        [Fact]
        public void ASheetsDrawingOnASilentShare_IsNotWaitedFor()
        {
            File.WriteAllText(Path.Combine(_share, "A-101.dwg"), "x");
            CadFileReference reference = CadFileReference.FromPath(
                Path.Combine(_share, "A-101.dwg"),
                Path.Combine(_folder, "set")
            );
            Assert.NotNull(reference.Resolve(Path.Combine(_folder, "set")));
            Silence();

            Assert.Null(reference.Resolve(Path.Combine(_folder, "set")));
        }

        [Fact]
        public void AServerFoundSilent_IsWaitedForHalfASecondTheNextTime()
        {
            var probe = new CadShareProbe(TimeSpan.MaxValue) { ServerOf = p => "server" };
            int asked = 0;
            probe.Reach = s =>
            {
                // The first answer is that nothing is there, after the caller gave up; then nothing at all.
                if (Interlocked.Increment(ref asked) == 1)
                {
                    Thread.Sleep(200);
                    return false;
                }

                _answer.Wait(60000);
                return false;
            };

            Assert.False(probe.Answers("a", 1));
            Assert.True(SpinWait.SpinUntil(() => !probe.Answers("b", 3000) && asked == 2, 30000));
        }
    }
}
