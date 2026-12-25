using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>BSCALE and PSBSCALE, the Express Tools commands: inserts scaled about their own insertion points.</summary>
    public partial class ExpressToolsTests
    {
        private static DxfBlockReference Tagged(CadDocument document)
        {
            var definition = new DxfAttributeDefinition(new GeoPoint3(2, 3, 0), "v", "T", "p", null) { Height = 2.0 };
            DxfBlockTableRecord block = Block(document, "TAGGED", Line(0, 0, 10, 0), definition);
            var insert = new DxfBlockReference(new GeoPoint3(100, 50, 0), block)
            {
                ScaleFactors = new GeoVector3(2, 2, 2),
                Rotation = Math.PI / 6,
            };
            Add(document, insert);
            var attribute = new DxfAttributeReference();
            attribute.SetAttributeFromBlock(definition, insert.BlockTransform);
            document.ApplyEdit("attribute", null, s => insert.AttributeCollection.AppendAttribute(attribute));
            return insert;
        }

        private static DxfAttributeReference Value(DxfBlockReference insert) =>
            insert.AttributeCollection.Cast<DxfAttributeReference>().Single();

        private static void Factors(double x, double y, double z, DxfBlockReference insert) =>
            Near(
                new GeoPoint3(x, y, z),
                new GeoPoint3(insert.ScaleFactors.X, insert.ScaleFactors.Y, insert.ScaleFactors.Z)
            );

        [Fact]
        public void BScale_Relative_MultipliesEachInsertAboutItsOwnPoint_AttributesWithIt()
        {
            CadDocument document = Blank();
            DxfBlockReference tagged = Tagged(document);
            DxfBlockReference mirrored = Add(
                document,
                new DxfBlockReference(new GeoPoint3(200, 50, 0), tagged.BlockTableRecord)
                {
                    ScaleFactors = new GeoVector3(-2, 3, 1),
                }
            );
            GeoPoint3 before = Value(tagged).Position;
            double height = Value(tagged).Height;
            CadCommandSession session = Session(document);

            Run(session, "BSCALE", new[] { tagged.Handle, mirrored.Handle }, Enter);
            Assert.Equal("Specify type of scaling [Absolute/Relative] <Relative>:", session.PromptText);
            Run(session, Enter);
            Assert.StartsWith("X scale factor or [Xyz] <1.", session.PromptText);
            Run(session, "2");
            Assert.StartsWith("Y scale factor <use X scale factor>", session.PromptText);
            Run(session, "3");

            Assert.False(session.IsRunning);
            Factors(4, 6, 4, tagged);
            Factors(-4, 9, 2, mirrored);
            // Measured in AutoCAD 2021: the attribute at (101, 55) on this insert goes to (100.085, 63.317).
            var turn = new GeoVector3(before.X - 100, before.Y - 50, 0);
            double along = turn.X * Math.Cos(Math.PI / 6) + turn.Y * Math.Sin(Math.PI / 6);
            double up = -turn.X * Math.Sin(Math.PI / 6) + turn.Y * Math.Cos(Math.PI / 6);
            Near(
                new GeoPoint3(
                    100 + 2 * along * Math.Cos(Math.PI / 6) - 3 * up * Math.Sin(Math.PI / 6),
                    50 + 2 * along * Math.Sin(Math.PI / 6) + 3 * up * Math.Cos(Math.PI / 6),
                    0
                ),
                Value(tagged).Position
            );
            Assert.Equal(3 * height, Value(tagged).Height, 6);
            Assert.Equal(2.0 / 3.0, Value(tagged).WidthFactor, 6);
            Assert.Equal("BSCALE", document.NextUndo.Name);
            Assert.True(document.Undo());
            Factors(2, 2, 2, (DxfBlockReference)document.FindEntity(tagged.Handle));
            Near(before, Value((DxfBlockReference)document.FindEntity(tagged.Handle)).Position);
            Assert.True(document.Redo());
            Factors(4, 6, 4, (DxfBlockReference)document.FindEntity(tagged.Handle));
            AssertReopens(document);
        }

        [Fact]
        public void BScale_Absolute_SetsTheFactors_WithXyz_AndOffersThemAgain()
        {
            CadDocument document = Blank();
            DxfBlockReference tagged = Tagged(document);
            double height = Value(tagged).Height;
            DxfBlockReference locked = Add(
                document,
                new DxfBlockReference(new GeoPoint3(0, 0, 0), tagged.BlockTableRecord)
            );
            Lock(document, "HELD", locked);
            CadCommandSession session = Session(document);

            Run(session, "BSCALE", new[] { tagged.Handle, locked.Handle }, Enter, "A", "Xyz", "1", "3", "4");

            Factors(1, 3, 4, tagged);
            Factors(1, 1, 1, locked);
            Assert.Equal(1.5 * height, Value(tagged).Height, 6);
            Run(session, "BSCALE", new[] { tagged.Handle }, Enter);
            Assert.Equal("Specify type of scaling [Absolute/Relative] <Absolute>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Absolute X scale or [Xyz] <1.0000>:", session.PromptText);
            Run(session, "-2");
            Assert.Contains("Value must be positive and nonzero.", session.History);
            Run(session, Enter, Enter);
            Factors(1, 1, 1, tagged);
        }

        [Fact]
        public void BScale_RunsFromAutoLisp_AndEscEndsIt()
        {
            CadDocument document = Blank();
            DxfBlockReference tagged = Tagged(document);
            CadCommandSession session = Session(document);

            Run(session, "(command \"BSCALE\" (ssget \"X\") \"\" \"R\" 0.5 \"\")");
            Factors(1, 1, 1, tagged);
            Run(session, "BSCALE", new[] { tagged.Handle }, Enter, "R", Esc);
            Factors(1, 1, 1, tagged);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void PsBScale_KeepsThePaperScale_AndAppliesItForTheViewport()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "ps.dxf");
            DxfBlockReference tagged = Tagged(document);
            double height = Value(tagged).Height;
            CadCommandSession session = Session(document);

            Run(session, "PSBSCALE", new[] { tagged.Handle }, Enter);
            Assert.Equal("Update or set paper space scale for blocks [Set/Update] <Set>:", session.PromptText);
            Run(session, "S", "3", Enter);
            Assert.Contains("** Update not allowed in Model Tab **", session.History);
            Factors(2, 2, 2, tagged);

            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            Assert.True(document.ShowSpace(layout).Succeeded);
            Run(session, "MVIEW", P(20, 20), P(150, 120));
            DxfViewport viewport = layout.Layout.GetViewports().First(v => v.Number != 1 && !v.IsErased);
            document.ApplyEdit(
                "scale",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, viewport.Handle, "Scale") },
                s => viewport.CustomScale = 0.02
            );
            document.WorkThrough(viewport.Handle, "MSPACE");
            session = Session(document);

            Run(session, "PSBSCALE", new[] { tagged.Handle }, Enter, "U");

            Factors(150, 150, 150, (DxfBlockReference)document.FindEntity(tagged.Handle));
            Assert.Equal(75 * height, Value((DxfBlockReference)document.FindEntity(tagged.Handle)).Height, 4);
            Assert.Equal("PSBSCALE", document.NextUndo.Name);
            AssertReopens(document);
        }

        [Fact]
        public void PsTScale_KeepsTheSheetHeight_AndAppliesItForTheViewport_AboutTheBaseNamed()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "pst.dxf");
            DxfDBText text = Add(
                document,
                new DxfDBText
                {
                    Position = new GeoPoint3(10, 20, 0),
                    TextString = "Plate",
                    Height = 4.0,
                }
            );
            CadCommandSession session = Session(document);

            Run(session, "PSTSCALE", new[] { text.Handle }, Enter);
            Assert.Equal("Update or set paper space text height [Set/Update] <Set>:", session.PromptText);
            Run(session, "S", "3", "Existing");
            Assert.Contains("** Update not allowed in Model Tab **", session.History);
            Assert.Equal(4.0, text.Height);

            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            Assert.True(document.ShowSpace(layout).Succeeded);
            Run(session, "MVIEW", P(20, 20), P(150, 120));
            DxfViewport viewport = layout.Layout.GetViewports().First(v => v.Number != 1 && !v.IsErased);
            document.ApplyEdit(
                "scale",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, viewport.Handle, "Scale") },
                s => viewport.CustomScale = 0.02
            );
            document.WorkThrough(viewport.Handle, "MSPACE");
            session = Session(document);

            Run(session, "PSTSCALE", new[] { text.Handle }, Enter, "U", "Existing");

            var scaled = (DxfDBText)document.FindEntity(text.Handle);
            Assert.Equal(150.0, scaled.Height, 6);
            Near(new GeoPoint3(10, 20, 0), scaled.Position);
            Assert.Equal("PSTSCALE", document.NextUndo.Name);
            // The height on the sheet is kept: a second update changes nothing.
            Run(session, "PSTSCALE", new[] { text.Handle }, Enter, "U", "Existing");
            Assert.Equal(150.0, ((DxfDBText)document.FindEntity(text.Handle)).Height, 6);
            AssertReopens(document);
        }
    }
}
