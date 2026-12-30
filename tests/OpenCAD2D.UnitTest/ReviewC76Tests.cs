using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Review of C76: a drawing read from a DXF with no TABLES section is edited or refuses in words, and what a dialog's OK is
    /// run through tells nothing and writes nothing where the dialog changed nothing.
    /// </summary>
    public class ReviewC76Tests
    {
        private const string NoTables =
            "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1032\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n"
            + "0\nLINE\n5\n100\n8\n0\n10\n0\n20\n0\n11\n10\n21\n0\n0\nTEXT\n5\n101\n8\nWalls\n10\n0\n20\n5\n40\n2.5\n1\nhello\n"
            + "0\nENDSEC\n0\nEOF\n";

        private static CadDocument Bare(string text = NoTables)
        {
            string path = Path.Combine(Path.GetTempPath(), "gh-bare-" + System.Guid.NewGuid().ToString("N") + ".dxf");
            File.WriteAllText(path, text, Encoding.ASCII);

            try
            {
                return CadDocument.Open(path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static DxfLine Line(CadDocument document) => document.Database.ModelSpace.OfType<DxfLine>().First();

        [Fact]
        public void ADrawingWithNoTables_TakesAGripDrag_AndUndoesIt()
        {
            CadDocument document = Bare();

            CadEditResult result = CadGrips.Drag(document, Line(document).Handle, 1, P(20, 0));

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal(20.0, Line(document).EndPoint.X, 6);
            Assert.True(document.Undo());
            Assert.Equal(10.0, Line(document).EndPoint.X, 6);
            Assert.True(document.Redo());
            Assert.Equal(20.0, Line(document).EndPoint.X, 6);
        }

        [Theory]
        [InlineData(NoTables)]
        [InlineData(
            "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1032\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n"
        )]
        public void ADrawingWithNoTables_TakesAGripDragOfALineDrawnInIt(string text)
        {
            CadDocument document = Bare(text);
            CadCommandSession session = Session(document);
            session.Feed("LINE");
            session.Feed("0,30");
            session.Feed("10,30");
            session.Enter();
            string handle = document.Database.ModelSpace.OfType<DxfLine>().Last().Handle;

            Assert.NotEmpty(handle ?? string.Empty);
            CadEditResult result = document.GripDrag(handle, 0, P(3, 33));

            Assert.True(result.Succeeded, result.Message);

            while (document.CanUndo)
            {
                Assert.True(document.Undo());
            }

            while (document.CanRedo)
            {
                Assert.True(document.Redo());
            }
        }

        [Theory]
        [InlineData("-LAYER|M|New||")]
        [InlineData("-LAYER|C|1|Walls||")]
        [InlineData("-STYLE|Notes|txt|0|1|0|N|N|N")]
        [InlineData("DIMLINEAR|0,0|10,0|5,5")]
        [InlineData("TEXT|0,0|2.5|0|abc|")]
        [InlineData("MOVE|ALL||0,0|5,5")]
        [InlineData("ERASE|ALL|")]
        [InlineData("-BLOCK|B|0,0|ALL|")]
        [InlineData("LINE|0,0|5,5|")]
        [InlineData("-HATCH|2,2|")]
        public void ADrawingWithNoTables_TakesACommand_WithNoFault(string typed)
        {
            CadDocument document = Bare();
            CadCommandSession session = Session(document);

            foreach (string line in typed.Split('|'))
            {
                if (line.Length == 0)
                {
                    session.Enter();
                }
                else
                {
                    session.Feed(line);
                }
            }

            session.Escape();
            string all = string.Join("\n", session.History);
            Assert.DoesNotContain("Object reference", all);
            Assert.DoesNotContain("Exception", all);

            while (document.CanUndo)
            {
                Assert.True(document.Undo());
            }

            while (document.CanRedo)
            {
                Assert.True(document.Redo());
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("(setvar \"CTAB\" \"Layout1\")")]
        [InlineData("UCS|Z|30")]
        [InlineData("LINE|0,0|10,10|")]
        [InlineData("-UNITS|2|3|1|2|0|N")]
        public void TellingVariables_WithNothingChanged_TellsNothing_AndWritesNothing(string typed)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            foreach (string line in typed.Split('|'))
            {
                if (line.Length == 0)
                {
                    session.Enter();
                }
                else
                {
                    session.Feed(line);
                }
            }

            var told = new List<string>();
            session.SystemVariableChanged += (sender, name) => told.Add(name);
            string before = Text(document);
            bool modified = document.IsModified;

            document.TellingVariables(() => { });

            Assert.Empty(told);
            Assert.Equal(before, Text(document));
            Assert.Equal(modified, document.IsModified);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnInvertedClipOfAnXref_FollowsWhatTheDrawingHoldsWhenItIsReadAnew(bool unloadedAtTheClip)
        {
            // AutoCAD 2021: a circle added at (3000, 2500) to the drawing attached at (100, 50); the host opened again, the box
            // of the keyhole went from (49.75, 9.75)-(1155.25, 895.25) to (-50.25, -75.25)-(3255.25, 2680.25).
            string folder = Path.Combine(Path.GetTempPath(), "gh-rc76-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string far = Path.Combine(folder, "far.dwg");
                DxfDatabase first = CadTemplate.CreateMetric();
                first.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));
                first.Save(far);
                CadDocument host = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder, "host.dwg"));
                CadCommandSession session = Session(host);
                session.Tolerance = Tolerance.Default;
                Run(session, "-XREF", "A", far, P(100, 50), "1", "1", "0");
                string handle = host.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;

                if (unloadedAtTheClip)
                {
                    Run(session, "-XREF", "U", "far");
                }

                Run(session, "XCLIP", new[] { handle }, Enter, "N", "I", "R", P(90, 40), P(140, 90));
                first.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(3000, 2500, 0), GeoVector3.ZAxis, 5));
                first.Save(far);

                Run(session, "-XREF", "R", "far");

                PickIndex index = host.GetPickIndex(host.ModelSpace);
                Assert.Contains(handle, index.Pick(3105, 2550, 1.0));
                Assert.DoesNotContain(handle, index.Pick(105, 55, 1.0));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ASaveThatCannotWrite_TellsBeginAndAbortOnce()
        {
            string path = Path.Combine(Path.GetTempPath(), "gh-locked-" + System.Guid.NewGuid().ToString("N") + ".dwg");
            File.WriteAllText(path, "held");
            CadDocument document = Blank();
            var told = new List<string>();
            document.BeginSave += (sender, e) => told.Add("begin");
            document.SaveComplete += (sender, e) => told.Add("saved");
            document.AbortSave += (sender, e) => told.Add("aborted");

            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    Assert.ThrowsAny<System.Exception>(() =>
                        document.SaveAs(path, "AC1032", (System.IProgress<double>)null)
                    );
                }

                Assert.Equal(new[] { "begin", "aborted" }, told);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Theory]
        [InlineData("(setvar \"CTAB\" \"Layout1\")")]
        [InlineData("-LAYOUT|N|Two|(setvar \"CTAB\" \"Two\")")]
        [InlineData("LINE|0,0|1,1||-LAYOUT|N|Two|(setvar \"CTAB\" \"Two\")")]
        [InlineData("LINE|0,0|1,1||-LAYOUT|N|Two|CTAB|Two|CTAB|Model|CTAB|Layout1")]
        public void UToTheStartFromALayout_GivesTheFirstDrawing_AndRedoTheLast(string typed)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            string start = Text(document);

            foreach (string line in typed.Split('|'))
            {
                if (line.Length == 0)
                {
                    session.Enter();
                }
                else
                {
                    session.Feed(line);
                }
            }

            string end = Text(document);
            int undone = 0;

            while (document.CanUndo)
            {
                Assert.True(document.Undo());
                undone++;
            }

            Assert.Equal(start, Text(document));

            for (int i = 0; i < undone; i++)
            {
                Assert.True(document.Redo());
            }

            Assert.Equal(end, Text(document));
        }

        [Fact]
        public void XclipInvert_OfAnXrefTwoBlocksDeep_ReachesRoundWhatTheDrawingHolds()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-rc76b-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string far = Path.Combine(folder, "far.dwg");
                DxfDatabase held = CadTemplate.CreateMetric();
                held.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(1000, 800, 0), GeoVector3.ZAxis, 5));
                held.Save(far);
                CadDocument host = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder, "host.dwg"));
                CadCommandSession session = Session(host);
                session.Tolerance = Tolerance.Default;
                Run(session, "-XREF", "A", far, P(100, 50), "1", "1", "0");

                foreach (string name in new[] { "inner", "outer" })
                {
                    string only = host.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
                    Run(session, "-BLOCK", name, P(0, 0), new[] { only }, Enter);
                    Run(session, "-INSERT", name, P(0, 0), "1", "1", "0");
                }

                string handle = host.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
                Run(session, "XCLIP", new[] { handle }, Enter, "N", "I", "R", P(90, 40), P(140, 90));

                DxfSpatialFilter filter = ((DxfBlockReference)host.FindEntity(handle)).SpatialFilter;
                Assert.True(filter.Points.Max(p => p.X) >= 1105, "reaches x " + filter.Points.Max(p => p.X));
                Assert.Contains(handle, host.GetPickIndex(host.ModelSpace).Pick(1105, 850, 1.0));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        private static string Text(CadDocument document)
        {
            var bytes = new MemoryStream();
            document.Database.Save(bytes);
            string[] lines = Encoding.UTF8.GetString(bytes.ToArray()).Replace("\r", "").Split('\n');

            for (int i = 0; i + 2 < lines.Length; i++)
            {
                if (
                    lines[i].Trim().StartsWith("$TD")
                    || lines[i].Trim() is "$VERSIONGUID" or "$FINGERPRINTGUID" or "$HANDSEED"
                )
                {
                    lines[i + 2] = string.Empty;
                }
            }

            return string.Join("\n", lines);
        }
    }
}
