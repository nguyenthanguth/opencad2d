using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXPLODE of a block reference brings the 2D constraints of the block into the space, as AutoCAD 2021's does: measured
    /// on blocks of a line with a length, inserted turned, mirrored, scaled evenly and unevenly.
    /// </summary>
    public class ExplodeConstraintsTests
    {
        // A block "B" of a line 56 long under a horizontal constraint and a length d1 = wide*8 of a user parameter wide 7,
        // and a second line fixed at its start; the space has a parameter wide of its own, 7 or the value given.
        internal static CadDocument Blocked(string spaceWide = null)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(56, 0), Enter);
            Run(session, "LINE", P(0, 20), P(80, 20), Enter);
            Run(session, "GCHORIZONTAL", P(10, 0));
            Run(session, "GCFIX", P(0, 20));
            Run(session, "DCHORIZONTAL", P(0, 0), P(56, 0), P(25, -10), Enter);
            Run(session, "-PARAMETERS", "New", "wide", "7");
            Run(session, "-PARAMETERS", "Edit", "d1", "wide*8");
            string[] all = document.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();
            Run(session, "-BLOCK", "B", P(0, 0), all, Enter);

            if (spaceWide != null)
            {
                Run(session, "-PARAMETERS", "Edit", "wide", spaceWide);
            }

            // The block's length reads a user parameter of the block's own, as AutoCAD 2021's BLOCK leaves one.
            CadConstraintSet block = Set(document, "B");
            Assert.Equal(2, block.Geometric.Count);
            Assert.Equal("wide*8", block.Parameter("d1").Expression);
            Assert.Equal(7.0, block.Parameter("wide").Value, 9);
            Assert.Single(block.Dimensional);
            return document;
        }

        [Fact]
        public void TwoParametersOfOneName_InADamagedDrawing_TheLengthTakesTheFirstOfThem()
        {
            CadDocument document = Blocked();
            DxfBlockTableRecord record = document.Database.BlockTable["B"];
            CadConstraintSet set = Set(document, "B");
            set.Parameters.Add(new CadParameter("D1", "1234", 1234.0, true));
            DxfEntity Of(string handle) => record.FirstOrDefault(e => !e.IsErased && e.Handle == handle);
            var shapes = set.Handles().ToDictionary(h => h, h => CadConstraintShapes.Of(Of(h)));

            CadConstraintStore.Write(document.Database, record, set, shapes, Of);

            // The length's value dependency holds the value of d1, listed first, and not the 1234 of the one after it.
            string[] records = document
                .Database.ToText()
                .Replace("\r", string.Empty)
                .Split(new[] { "\n  0\n" }, StringSplitOptions.None);
            Assert.DoesNotContain(records, r =>
                r.StartsWith("ACDBASSOCVALUEDEPENDENCY\n", StringComparison.Ordinal) && r.Contains("\n1234")
            );
        }

        [Fact]
        public void AVariableListedTwiceByADamagedNetwork_IsClearedWithoutAnError()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(56, 0), Enter);
            Run(session, "DCHORIZONTAL", P(0, 0), P(56, 0), P(25, -10), Enter);
            List<string> lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n').ToList();
            int variable = lines.LastIndexOf("ACDBASSOCVARIABLE");
            string handle = lines[lines.FindIndex(variable, l => l.Trim() == "5") + 1];
            int listed = Enumerable
                .Range(1, lines.Count - 1)
                .First(i => lines[i] == handle && lines[i - 1].Trim() == "360");
            int network = lines.FindLastIndex(listed, l => l == "AcDbAssocNetwork");
            int count = network + 4;
            lines[count] = (int.Parse(lines[count], CultureInfo.InvariantCulture) + 1).ToString(
                CultureInfo.InvariantCulture
            );
            lines.InsertRange(listed + 1, new[] { "360", handle });
            CadDocument damaged = CadDocument.From(DxfDatabase.Parse(string.Join("\r\n", lines)), "twice.dxf");
            DxfBlockTableRecord space = damaged.ModelSpace.Block;

            CadConstraintStore.Clear(damaged.Database, space, damaged.FindEntity);

            Assert.Empty(CadConstraintStore.Read(damaged.Database, space, damaged.FindEntity).Parameters);
        }

        internal static CadConstraintSet Set(CadDocument document, string block)
        {
            DxfBlockTableRecord record = document.Database.BlockTable[block];
            return CadConstraintStore.Read(document.Database, record, h =>
                record.FirstOrDefault(e => !e.IsErased && e.Handle == h)
            );
        }

        private static CadCommandSession Explode(CadDocument document, double x, double y, double turn)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(
                session,
                "-INSERT",
                "B",
                "X",
                x.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "Y",
                y.ToString(System.Globalization.CultureInfo.InvariantCulture),
                P(100, 100),
                turn.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
            string insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Last(e => !e.IsErased).Handle;
            Run(session, "EXPLODE", new[] { insert }, Enter);
            return session;
        }

        private static DxfLine[] Lines(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfLine>().Where(l => !l.IsErased).ToArray();

        // The one length of the space: on the first line exploded, its dimension showing it.
        private static CadDimConstraint Length(CadDocument document, CadConstraintSet set, DxfLine line)
        {
            CadDimConstraint length = Assert.Single(set.Dimensional);
            Assert.All(length.Refs, r => Assert.Equal(line.Handle, r.Handle));
            DxfDimension dimension = Assert.Single(document.ModelSpace.Block.OfType<DxfDimension>(), d => !d.IsErased);
            Assert.Equal(dimension.Handle, length.DimensionHandle);
            Assert.Contains(length.Name + "=", dimension.DimensionText);
            return length;
        }

        [Theory]
        [InlineData(1, 0, false)]
        [InlineData(1, 90, true)]
        [InlineData(1, 180, false)]
        [InlineData(-1, 0, false)]
        public void ExplodeOfABlockWithALength_BringsItsConstraints(int x, int turn, bool vertical)
        {
            CadDimKind kind = vertical ? CadDimKind.Vertical : CadDimKind.Horizontal;
            CadDocument document = Blocked();

            Explode(document, x, 1, turn);

            CadConstraintSet set = Set(document, "*Model_Space");
            DxfLine line = Lines(document)[0];
            CadGeoConstraint held = Assert.Single(set.Geometric);
            Assert.Equal(vertical ? CadGeoKind.Vertical : CadGeoKind.Horizontal, held.Kind);
            Assert.Equal(line.Handle, Assert.Single(held.Refs).Handle);
            CadDimConstraint length = Length(document, set, line);
            Assert.Equal(kind, length.Kind);
            Assert.Equal("d1", length.Name);
            Assert.Equal("wide*8", set.Parameter("d1").Expression);
            Assert.Equal(56.0, set.Parameter("d1").Value, 9);
            Assert.Equal(7.0, set.Parameter("wide").Value, 9);
            // The geometry stays as it was drawn: what was brought is met.
            Assert.Equal(56.0, line.Length, 9);
        }

        // CONSTRAINTNAMEFORMAT of the drawing, not what the block's dimension shows, which is its value alone: AutoCAD 2021
        // writes d1, 56 and d1=56 under 0, 1 and 2.
        [Theory]
        [InlineData("0", "d1")]
        [InlineData("1", "56")]
        [InlineData("2", "d1=wide*8")]
        public void TheLengthBrought_IsShownAsTheDrawingNamesItsConstraints(string format, string shown)
        {
            CadDocument document = Blocked();
            Run(Session(document), "CONSTRAINTNAMEFORMAT", format);

            Explode(document, 1, 1, 0);

            DxfDimension length = Assert.Single(document.ModelSpace.Block.OfType<DxfDimension>(), d => !d.IsErased);
            Assert.Equal(shown, length.DimensionText);
        }

        [Fact]
        public void NamesTheSpaceHas_AreNumberedOn()
        {
            CadDocument document = Blocked("100");

            Explode(document, 1, 1, 0);
            Explode(document, 1, 1, 0);

            CadConstraintSet set = Set(document, "*Model_Space");
            Assert.Equal(new[] { "d1", "d2" }, set.Dimensional.Select(d => d.Name));
            Assert.Equal("wide1*8", set.Parameter("d1").Expression);
            Assert.Equal("wide2*8", set.Parameter("d2").Expression);
            Assert.Equal(7.0, set.Parameter("wide1").Value, 9);
            Assert.Equal(100.0, set.Parameter("wide").Value, 9);
        }

        [Fact]
        public void ExplodeScaledEvenly_KeepsTheLengthAsAUserParameterAlone()
        {
            CadDocument document = Blocked();

            Explode(document, 2, 2, 0);

            CadConstraintSet set = Set(document, "*Model_Space");
            Assert.Single(set.Geometric);
            Assert.Empty(set.Dimensional);
            CadParameter kept = set.Parameter("d1");
            Assert.True(kept.IsUser);
            Assert.Equal("wide*8", kept.Expression);
            Assert.DoesNotContain(document.ModelSpace.Block.OfType<DxfDimension>(), d => !d.IsErased);
            Assert.Equal(112.0, Lines(document)[0].Length, 9);
        }

        [Fact]
        public void ExplodeScaledUnevenly_BringsNoConstraint()
        {
            CadDocument document = Blocked();

            Explode(document, 2, 1, 0);

            CadConstraintSet set = Set(document, "*Model_Space");
            Assert.Empty(set.Geometric);
            Assert.Empty(set.Dimensional);
        }

        [Fact]
        public void InsertWithAStar_BringsTheConstraintsAsExplodeDoes()
        {
            CadDocument document = Blocked();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "-INSERT", "*B", P(100, 100), "1", "0");

            CadConstraintSet set = Set(document, "*Model_Space");
            Assert.Single(set.Geometric);
            Length(document, set, Lines(document)[0]);
        }

        [Fact]
        public void TurnedToASlant_TheHorizontalOnesStayBehind()
        {
            CadDocument document = Blocked();

            Explode(document, 1, 1, 30);

            CadConstraintSet set = Set(document, "*Model_Space");
            Assert.Empty(set.Geometric);
            Assert.Empty(set.Dimensional);
            Assert.Single(document.ModelSpace.Block.OfType<DxfDimension>(), d => !d.IsErased);
        }

        // BURST explodes as EXPLODE does: a block with an attribute brings its constraints too, the attribute's text beside them.
        [Fact]
        public void BurstOfABlockWithAnAttribute_BringsItsConstraintsAsExplodeDoes()
        {
            CadDocument document = Blocked();
            document
                .Database.BlockTable["B"]
                .AppendEntity(
                    new DxfAttributeDefinition
                    {
                        Tag = "MARK",
                        Prompt = "Mark?",
                        TextString = "A1",
                        Position = new GeoPoint3(0, 30, 0),
                        Height = 5.0,
                    }
                );
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-INSERT", "B", P(100, 100), "1", "1", "0", "Z9");
            string insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Last(e => !e.IsErased).Handle;

            Run(session, "BURST", new[] { insert }, Enter);

            Assert.Single(document.ModelSpace.Block.OfType<DxfDBText>(), t => !t.IsErased && t.TextString == "Z9");
            CadConstraintSet set = Set(document, "*Model_Space");
            Assert.Single(set.Geometric);
            CadDimConstraint length = Length(document, set, Lines(document)[0]);
            Assert.Equal("d1", length.Name);
            Assert.Equal("wide*8", set.Parameter("d1").Expression);
        }

        [Fact]
        public void UndoAndRedo_TakeTheConstraintsWithThePieces()
        {
            CadDocument document = Blocked();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-INSERT", "B", P(100, 100), Enter, Enter, Enter);
            string insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Last(e => !e.IsErased).Handle;
            string before = document.Database.ToText();

            Run(session, "EXPLODE", new[] { insert }, Enter);
            string after = document.Database.ToText();

            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
            Assert.True(document.Redo());
            Assert.Equal(after, document.Database.ToText());
        }

        [Fact]
        public void SeveralReferencesExplodedAtOnce_AreNamedInTheOrderTheyStandInTheDrawing()
        {
            CadDocument document = Blocked();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-INSERT", "B", P(0, 100), Enter, Enter, Enter);
            Run(session, "-INSERT", "B", P(100, 100), Enter, Enter, Enter);
            Run(session, "-INSERT", "B", P(200, 100), Enter, Enter, Enter);
            string[] placed = document
                .ModelSpace.Block.OfType<DxfBlockReference>()
                .Where(e => !e.IsErased)
                .Select(e => e.Handle)
                .ToArray();
            string[] inserts = placed.Skip(placed.Length - 3).ToArray();

            Run(session, "EXPLODE", new[] { inserts[1], inserts[2], inserts[0] }, Enter);

            // As AutoCAD 2021 names them: d1 at 0, d2 at 100, d3 at 200, all on the one parameter wide.
            CadConstraintSet set = Set(document, "*Model_Space");
            Assert.Equal(
                new[] { "d1 0", "d2 100", "d3 200" },
                set.Dimensional.Select(d =>
                        d.Name + " " + ((DxfLine)Lines(document).First(l => l.Handle == d.Refs[0].Handle)).StartPoint.X
                    )
                    .OrderBy(t => t, StringComparer.Ordinal)
            );
            Assert.Equal(new[] { "wide" }, set.Parameters.Where(p => p.Name.StartsWith("wide")).Select(p => p.Name));
        }

        [Fact]
        public void ABlockWithAConstraintParameter_BringsItsGeometricConstraints()
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "PLATE" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            CadDocument document = CadDocument.From(db, "plate.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-BEDIT", "PLATE");
            Run(session, "GCHORIZONTAL", P(10, 0));
            Run(session, "BCPARAMETER", "Horizontal", P(0, 0), P(100, 0), "50,-20", Enter, "Width=100");
            Run(session, "BSAVE");
            Run(session, "BCLOSE");
            Run(session, "-INSERT", "PLATE", P(0, 100), Enter, Enter, Enter);
            string insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Single(e => !e.IsErased).Handle;

            Run(session, "EXPLODE", new[] { insert }, Enter);

            // As AutoCAD 2021 leaves it: the horizontal of the line, no length and no variable.
            CadConstraintSet set = Set(document, "*Model_Space");
            CadGeoConstraint held = Assert.Single(set.Geometric);
            Assert.Equal(CadGeoKind.Horizontal, held.Kind);
            Assert.Equal(Assert.Single(Lines(document)).Handle, Assert.Single(held.Refs).Handle);
            Assert.Empty(set.Dimensional);
            Assert.Empty(set.Parameters);
        }
    }
}
