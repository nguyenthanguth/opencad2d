using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The 2D constraints of objects copied by the commands that copy them into a block or another drawing, as AutoCAD 2021
    /// brings them: the group cut to what is copied, the variables of its dimensions and the constraint dimensions.
    /// </summary>
    public partial class ConstraintsCarriedByCopiesTests
    {
        // A line 50 long under a horizontal constraint and a length d1, its dimension below it.
        private static CadDocument Constrained(out string line)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(50, 0), Enter);
            line = Assert.Single(document.ModelSpace.Block.OfType<DxfLine>()).Handle;
            Run(session, "GCHORIZONTAL", P(10, 0));
            Run(session, "DCHORIZONTAL", P(0, 0), P(50, 0), P(25, -10), Enter);
            CadConstraintSet set = Set(document, "*Model_Space");
            Assert.Single(set.Geometric);
            Assert.Single(set.Dimensional);
            return document;
        }

        private static CadConstraintSet Set(CadDocument document, string block)
        {
            DxfBlockTableRecord record = document.Database.BlockTable[block];
            return CadConstraintStore.Read(document.Database, record, h =>
                record.FirstOrDefault(e =>
                    !e.IsErased && string.Equals(e.Handle, h, StringComparison.OrdinalIgnoreCase)
                )
            );
        }

        // The line of a block and its constraint dimension stand on the same geometry, the dimension its text where it was made, 8.125 below the start.
        private static void AssertCarried(CadDocument document, string block, GeoPoint2 start)
        {
            CadConstraintSet set = Set(document, block);
            Assert.Single(set.Geometric);
            Assert.Single(set.Dimensional);
            DxfBlockTableRecord record = document.Database.BlockTable[block];
            DxfLine line = Assert.Single(record.OfType<DxfLine>(), l => !l.IsErased);
            Assert.True(
                line.StartPoint.IsEqualTo(new GeoPoint3(start.X, start.Y, 0), Tolerance.Default),
                line.StartPoint.ToString()
            );
            DxfDimension dimension = Assert.Single(record.OfType<DxfDimension>(), d => !d.IsErased);
            Assert.Equal(start.Y - 8.125, dimension.TextPosition.Y, 6);
            Assert.Equal(start.X + 25, dimension.TextPosition.X, 6);
        }

        private static void AssertNone(CadDocument document)
        {
            CadConstraintSet set = Set(document, "*Model_Space");
            Assert.Empty(set.Geometric);
            Assert.Empty(set.Dimensional);
        }

        private static string File_(string name) =>
            Path.Combine(Path.GetTempPath(), name + "-" + Guid.NewGuid().ToString("N") + ".dxf");

        [Fact]
        public void BlockOfAConstrainedLine_CarriesItsConstraintsAndDimension_AndUndoTakesThemBack()
        {
            CadDocument document = Constrained(out string line);
            CadCommandSession session = Session(document);

            Run(session, "-BLOCK", "B", P(10, 10), new[] { line }, Enter);

            AssertCarried(document, "B", P(-10, -10));
            AssertNone(document);
            Assert.DoesNotContain(document.ModelSpace.Block.OfType<DxfDimension>(), d => !d.IsErased);

            Run(session, "UNDO", "1");
            Assert.False(document.Database.BlockTable.Has("B"));
            Assert.Single(Set(document, "*Model_Space").Dimensional);

            Run(session, "REDO");
            AssertCarried(document, "B", P(-10, -10));

            // As AutoCAD 2018 writes them; the presenter reads no constraint group of an earlier layout.
            foreach (string extension in new[] { ".dxf", ".dwg" })
            {
                string path = Path.ChangeExtension(File_("block-constraints"), extension);

                try
                {
                    Assert.Equal(
                        string.Empty,
                        CadDrawingFile.Save(DxfDatabase.Parse(document.Database.ToText()), path, "AC1032", null, null)
                    );
                    AssertCarried(CadDocument.From(CadDrawingFile.Open(path), "saved"), "B", P(-10, -10));
                }
                finally
                {
                    File.Delete(path);
                }
            }
        }

        [Fact]
        public void PasteClip_BringsTheConstraints_MovedWithTheCopies()
        {
            CadDocument document = Constrained(out string line);
            var clipboard = new CadMemoryClipboard();
            CadCommandSession session = Session(document);
            session.Clipboard = clipboard;

            Run(session, "COPYBASE", P(0, 0), new[] { line }, Enter, "PASTECLIP", P(100, 50));

            CadConstraintSet set = Set(document, "*Model_Space");
            Assert.Equal(2, set.Geometric.Count);
            Assert.Equal(new[] { "d1", "d2" }, set.Dimensional.Select(d => d.Name).OrderBy(n => n));
            Assert.Equal(2, document.ModelSpace.Block.OfType<DxfDimension>().Count(d => !d.IsErased));
            Assert.Contains(document.ModelSpace.Block.OfType<DxfDimension>(), d =>
                Math.Abs(d.TextPosition.X - 125) < 1e-6 && Math.Abs(d.TextPosition.Y - 41.875) < 1e-6
            );

            Run(session, "UNDO", "1");
            Assert.Single(Set(document, "*Model_Space").Dimensional);
            Assert.Single(document.ModelSpace.Block.OfType<DxfDimension>(), d => !d.IsErased);

            CadDocument other = Blank();
            CadCommandSession second = Session(other);
            second.Clipboard = clipboard;
            Run(second, "PASTECLIP", P(5, 5));
            AssertCarried(other, "*Model_Space", P(5, 5));
        }

        [Fact]
        public void PasteBlock_CarriesTheConstraintsIntoTheBlock()
        {
            CadDocument document = Constrained(out string line);
            CadCommandSession session = Session(document);
            session.Clipboard = new CadMemoryClipboard();

            Run(session, "COPYBASE", P(0, 0), new[] { line }, Enter, "PASTEBLOCK", P(100, 50));

            DxfBlockReference insert = Assert.Single(document.ModelSpace.Block.OfType<DxfBlockReference>());
            AssertCarried(document, insert.BlockTableRecord.Name, P(0, 0));
        }

        [Fact]
        public void WblockAndInsertOfTheFile_CarryTheConstraints()
        {
            CadDocument source = Constrained(out string line);
            string file = File_("wblock-constraints");

            try
            {
                Run(Session(source), "-WBLOCK", file, Enter, P(10, 10), new[] { line }, Enter);
                AssertCarried(CadDocument.From(DxfDatabase.Open(file), "written.dxf"), "*Model_Space", P(-10, -10));

                CadDocument host = Blank();
                Run(Session(host), "-INSERT", file, P(0, 0), "1", "1", "0");
                DxfBlockReference insert = Assert.Single(host.ModelSpace.Block.OfType<DxfBlockReference>());
                AssertCarried(host, insert.BlockTableRecord.Name, P(-10, -10));
            }
            finally
            {
                File.Delete(file);
            }
        }

        // AutoCAD 2021's WBLOCK command writes the parameters the expressions read into the file beside the constraints.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void WblockOfObjectsOrOfABlock_BringsTheParametersTheExpressionsRead(bool byName)
        {
            CadDocument source = Constrained(out string line);
            Run(Session(source), "-PARAMETERS", "New", "Wide", "7", "eXit");
            Run(Session(source), "-PARAMETERS", "New", "Deep", "Wide*2", "eXit");
            Run(Session(source), "-PARAMETERS", "New", "Unread", "3", "eXit");
            Run(Session(source), "-PARAMETERS", "Edit", "d1", "Deep*4");
            string file = File_("wblock-parameters");

            try
            {
                if (byName)
                {
                    Run(Session(source), "-BLOCK", "B", P(0, 0), new[] { line }, Enter);
                    Run(Session(source), "-WBLOCK", file, "B");
                }
                else
                {
                    Run(Session(source), "-WBLOCK", file, Enter, P(0, 0), new[] { line }, Enter);
                }

                CadDocument written = CadDocument.From(DxfDatabase.Open(file), "written.dxf");
                CadConstraintSet set = Set(written, "*Model_Space");

                Assert.Equal(
                    "Deep=Wide*2;Wide=7;d1=Deep*4",
                    string.Join(
                        ";",
                        set.Parameters.Select(p => p.Name + "=" + p.Expression).OrderBy(p => p, StringComparer.Ordinal)
                    )
                );
                Assert.Equal(56.0, Assert.Single(written.ModelSpace.Block.OfType<DxfLine>()).Length, 6);

                // A parameter set in the file written moves its line.
                Run(Session(written), "-PARAMETERS", "Edit", "Wide", "9");
                Assert.Equal(72.0, Assert.Single(written.ModelSpace.Block.OfType<DxfLine>()).Length, 6);
            }
            finally
            {
                File.Delete(file);
            }
        }

        // AutoCAD 2021's XBIND of a block brings the block's constraints, its expressions and the parameters they read.
        [Fact]
        public void XbindOfABlock_BringsItsConstraintsAndParameters()
        {
            CadDocument source = Constrained(out string line);
            Run(Session(source), "-PARAMETERS", "New", "Wide", "7", "eXit");
            Run(Session(source), "-PARAMETERS", "Edit", "d1", "Wide*8");
            Run(Session(source), "-BLOCK", "B", P(0, 0), new[] { line }, Enter);
            string folder = Path.Combine(Path.GetTempPath(), "xbind-constraints-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "grid.dxf");
                source.Database.Save(file);
                CadDocument host = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder, "host.dxf"));
                CadCommandSession session = Session(host);
                Run(session, "-XREF", "A", file, P(0, 0), "1", "1", "0");

                Run(session, "-XBIND", "B", "grid|B");

                CadConstraintSet set = Set(host, "grid$0$B");
                Assert.Single(set.Geometric);
                Assert.Single(set.Dimensional);
                Assert.Equal("Wide*8", set.Parameter("d1").Expression);
                Assert.Equal(7.0, set.Parameter("Wide").Value, 9);
                Assert.True(host.Undo());
                Assert.False(host.Database.BlockTable.Has("grid$0$B"));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void BsaveAs_CarriesTheConstraintsOfTheBlock()
        {
            CadDocument document = Constrained(out string line);
            CadCommandSession session = Session(document);
            Run(session, "-BLOCK", "B", P(0, 0), new[] { line }, Enter);

            Run(session, "-BEDIT", "B", "BSAVEAS", "C", "BCLOSE");

            AssertCarried(document, "C", P(0, 0));
        }

        [Fact]
        public void ABlockDefinitionCopiedBetweenDrawings_BringsItsConstraints()
        {
            CadDocument source = Constrained(out string line);
            Run(Session(source), "-BLOCK", "B", P(0, 0), new[] { line }, Enter);
            CadDocument target = Blank();

            Assert.True(CadSymbolCopy.BlockDefinition(target.Database, source.Database, "B"));

            AssertCarried(target, "B", P(0, 0));
        }

        [Fact]
        public void EntmodToAnotherSpace_LeavesTheConstraintsAndTheirDimensionBehind()
        {
            CadDocument document = Constrained(out string line);
            CadCommandSession session = Session(document);

            Run(session, "(entmod (list (cons -1 (handent \"" + line + "\")) '(67 . 1) '(410 . \"Layout1\")))");

            // AutoCAD 2021 keeps the line's handle and leaves the dimension and the constraints in model space.
            Assert.False(document.FindSpace(line).IsModel);
            Assert.Single(document.ModelSpace.Block.OfType<DxfDimension>(), d => !d.IsErased);
            Assert.DoesNotContain(document.Database.PaperSpace.OfType<DxfDimension>(), d => !d.IsErased);
        }

        [Fact]
        public void BlockOfAConstraintDimensionAlone_CopiesNothingOfIt()
        {
            CadDocument document = Constrained(out _);
            CadCommandSession session = Session(document);
            string dimension = Assert.Single(document.ModelSpace.Block.OfType<DxfDimension>()).Handle;

            Run(session, "-BLOCK", "B", P(0, 0), new[] { dimension }, Enter);

            Assert.True(document.Database.BlockTable.Has("B"));
            Assert.Empty(document.Database.BlockTable["B"]);
        }

        // An annotational length: a dynamic one is on a layer REFEDIT cannot give a name of its own, and is refused.
        [Theory]
        [InlineData("S", 5.0)]
        [InlineData("D", 0.0)]
        public void RefeditOfAnExternalReference_KeepsItsConstraints(string close, double moved)
        {
            string folder = Path.Combine(Path.GetTempPath(), "refedit-constraints-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument site = Blank();
                CadCommandSession drawn = Session(site);
                Run(drawn, "CCONSTRAINTFORM", "1");
                Run(drawn, "LINE", P(0, 0), P(50, 0), Enter);
                Run(drawn, "GCHORIZONTAL", P(10, 0));
                Run(drawn, "DCHORIZONTAL", P(0, 0), P(50, 0), P(25, -10), Enter);
                Run(drawn, "-PARAMETERS", "New", "Spare", "7", "eXit");
                Assert.Equal(2, Set(site, "*Model_Space").Parameters.Count);
                site.Database.Save(Path.Combine(folder, "site.dxf"));

                DxfDatabase host = CadTemplate.CreateMetric();
                DxfBlockTableRecord xref = host.AttachXref(".\\site.dxf", "SITE");
                host.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 0, 0), xref));
                host.Save(Path.Combine(folder, "host.dxf"));
                CadDocument document = CadDocument.Open(Path.Combine(folder, "host.dxf"));
                CadCommandSession session = Session(document);
                session.Tolerance = Tolerance.Default;

                Run(session, "REFEDIT", P(1025, 0), Enter);

                Assert.Single(Set(document, "*Model_Space").Geometric);
                Assert.Single(Set(document, "*Model_Space").Dimensional);
                string line = Assert.Single(document.ModelSpace.Block.OfType<DxfLine>()).Handle;
                Run(session, "MOVE", new[] { line }, Enter, P(0, 0), P(0, 5));
                Run(session, "REFCLOSE", close);

                AssertNone(document);
                CadDocument file = CadDocument.From(DxfDatabase.Open(Path.Combine(folder, "site.dxf")), "site");
                CadConstraintSet set = Set(file, "*Model_Space");
                Assert.Single(set.Geometric);
                Assert.Equal("d1", Assert.Single(set.Dimensional).Name);
                Assert.Equal(new[] { "d1", "Spare" }, set.Parameters.Select(p => p.Name).OrderBy(n => n));
                DxfLine saved = Assert.Single(file.ModelSpace.Block.OfType<DxfLine>(), l => !l.IsErased);
                Assert.Equal(moved, saved.StartPoint.Y, 6);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
