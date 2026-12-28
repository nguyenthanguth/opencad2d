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
    /// A justified text under a constraint is held by its alignment point, the one point AutoCAD 2021 ties of a text
    /// (accoreconsole, 2026-12-29): a text justified right at (10, 10) takes a coincident line to (10, 10), not to the start
    /// of its baseline at (-13.33, 10).
    /// </summary>
    public sealed class ConstraintJustifiedTextC58Tests
    {
        private static DxfDBText Text(DxfAttachmentPoint justify, double x, double y, double ax, double ay)
        {
            var text = new DxfDBText
            {
                Height = 5,
                TextString = "HELLO",
                Justify = justify,
            };
            text.AlignmentPoint = new GeoPoint3(ax, ay, 0);
            text.Position = new GeoPoint3(x, y, 0);
            return text;
        }

        private static DxfDBText Right() => Text(DxfAttachmentPoint.BaseRight, -13, 10, 10, 10);

        private static DxfLine Line() => new DxfLine(new GeoPoint3(100, 80, 0), new GeoPoint3(130, 110, 0));

        private static CadCommandSession Drawn(out CadDocument document, DxfEntity[] entities, params object[] inputs)
        {
            document = Blank();

            foreach (DxfEntity entity in entities)
            {
                document.Database.ModelSpace.AppendEntity(entity);
            }

            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.PickAperture = 1.0;
            Run(session, inputs);
            return session;
        }

        private static string Constraints(CadDocument document) =>
            string.Join(
                "; ",
                CadConstraints
                    .Open(document, document.ModelSpace)
                    .Set.Geometric.Select(g => g.Kind + " " + string.Join(" ", g.Refs.Select(r => r.Part)))
            );

        private static CadDocument Reopened(CadDocument document)
        {
            var stream = new MemoryStream();
            BigDrawing.SaveState(document.Database, stream);
            stream.Position = 0;
            return CadDocument.From(DxfDatabase.Open(stream), "again.dxf");
        }

        [Fact]
        public void ALineCoincidentWithAJustifiedText_GoesToItsAlignmentPoint()
        {
            Drawn(out CadDocument document, new DxfEntity[] { Right(), Line() }, "GCCOINCIDENT", P(0, 12), P(100, 80));

            Assert.Equal("Coincident Start Start", Constraints(document));
            Near(new GeoPoint3(10, 10, 0), Assert.Single(All<DxfLine>(document.ModelSpace)).StartPoint, 1E-6);
        }

        [Fact]
        public void AJustifiedTextMovedByAConstraint_TakesBothItsPoints()
        {
            Drawn(out CadDocument document, new DxfEntity[] { Right(), Line() }, "GCCOINCIDENT", P(100, 80), P(0, 12));

            DxfDBText text = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Near(new GeoPoint3(100, 80, 0), text.AlignmentPoint, 1E-6);
            Near(new GeoPoint3(77, 80, 0), text.Position, 1E-6);

            Assert.True(document.Undo());
            text = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Near(new GeoPoint3(10, 10, 0), text.AlignmentPoint, 1E-6);
            Near(new GeoPoint3(-13, 10, 0), text.Position, 1E-6);

            Assert.True(document.Redo());
            text = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Near(new GeoPoint3(100, 80, 0), text.AlignmentPoint, 1E-6);
            Near(new GeoPoint3(77, 80, 0), text.Position, 1E-6);
        }

        [Fact]
        public void ATextMovedByItsPoint_KeepsItsAngle()
        {
            var text = new DxfDBText
            {
                Position = new GeoPoint3(10, 10, 0),
                Height = 5,
                TextString = "HELLO",
                Rotation = Math.PI / 6,
            };

            Drawn(out CadDocument document, new DxfEntity[] { text, Line() }, "GCCOINCIDENT", P(100, 80), P(12, 13));

            DxfDBText moved = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Near(new GeoPoint3(100, 80, 0), moved.Position, 1E-6);
            Assert.Equal(Math.PI / 6, moved.Rotation, 6);
        }

        [Fact]
        public void AFitTextMadeLevel_TurnsBothItsPoints()
        {
            DxfDBText fit = Text(DxfAttachmentPoint.BaseFit, 10, 10, 60, 20);
            fit.Rotation = Math.Atan2(10, 50);

            Drawn(out CadDocument document, new DxfEntity[] { fit }, "GCHORIZONTAL", P(12, 11.5));

            DxfDBText text = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Assert.Equal(0.0, text.Rotation, 6);
            Assert.Equal(text.Position.Y, text.AlignmentPoint.Y, 6);
            Assert.Equal(Math.Sqrt(2600), text.Position.DistanceTo(text.AlignmentPoint), 6);
        }

        [Fact]
        public void AJustifiedTextsConstraint_IsReadAgainAsItWasMade()
        {
            Drawn(out CadDocument document, new DxfEntity[] { Right(), Line() }, "GCCOINCIDENT", P(0, 12), P(100, 80));

            CadDocument again = Reopened(document);
            Assert.Equal("Coincident Start Start", Constraints(again));

            CadCommandSession session = Session(again);
            Run(session, "MOVE", new[] { All<DxfDBText>(again.ModelSpace).Single().Handle }, Enter, P(0, 0), P(10, 15));

            Near(new GeoPoint3(20, 25, 0), Assert.Single(All<DxfLine>(again.ModelSpace)).StartPoint, 1E-6);
            Near(new GeoPoint3(20, 25, 0), All<DxfDBText>(again.ModelSpace).Single().AlignmentPoint, 1E-6);
        }

        [Fact]
        public void TheLineOfARightJustifiedTextsWords_EndsAtItsPoint()
        {
            // AutoCAD 2021 holds that point to the end of the line, not to the line between its ends.
            Drawn(out CadDocument document, new DxfEntity[] { Right() }, "GCHORIZONTAL", P(0, 12));

            var stream = new MemoryStream();
            BigDrawing.SaveState(document.Database, stream);
            string written = System.Text.Encoding.UTF8.GetString(stream.ToArray());

            Assert.Equal(
                1,
                written.Split(new[] { "AcPointCoincidenceConstraint" }, StringSplitOptions.None).Length - 1
            );
        }

        [Fact]
        public void AFixedJustifiedText_IsReadAsFixedAtItsAlignmentPoint()
        {
            Drawn(out CadDocument document, new DxfEntity[] { Right() }, "GCFIX", P(0, 12));

            Assert.Equal("Fix Start", Constraints(Reopened(document)));
        }
    }
}
