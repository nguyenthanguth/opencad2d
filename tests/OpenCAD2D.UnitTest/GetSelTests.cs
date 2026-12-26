using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>GETSEL and SSX, the Express Tools commands: the objects of the drawing like the ones picked.</summary>
    public partial class ExpressToolsTests
    {
        private static void SelectionDrawing(CadDocument document, out DxfLine red, out DxfCircle circle)
        {
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
            red = Add(document, Line(0, 0, 10, 0));
            var held = red;
            document.ApplyEdit(
                "props",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, held.Handle, "Layer") },
                s =>
                {
                    held.Layer = "A";
                    held.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
                }
            );
            Add(document, Line(0, 5, 10, 5));
            circle = Add(document, new DxfCircle(new GeoPoint3(30, 0, 0), GeoVector3.ZAxis, 5.0));
        }

        [Fact]
        public void GetSel_TakesTheLayerAndTheType_AsThePreviousSelection()
        {
            CadDocument document = Blank();
            SelectionDrawing(document, out DxfLine red, out DxfCircle circle);
            CadCommandSession session = Session(document);

            Run(session, "GETSEL");
            Assert.Equal("Select an object on the Source layer <*>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Select an object of the Type you want <*>:", session.PromptText);
            Run(session, P(5, 5));

            Assert.False(session.IsRunning);
            Assert.Contains("Collecting all LINE objects in the drawing...", session.History);
            Assert.Contains("2 objects have been placed in the active selection set.", session.History);
            Run(session, "ERASE", "P", Enter);
            Assert.Equal(circle.Handle, All<DxfEntity>(document.ModelSpace).Single().Handle);
        }

        [Fact]
        public void GetSel_ALayerPicked_TakesItsObjectsAlone_AndEsc()
        {
            CadDocument document = Blank();
            SelectionDrawing(document, out DxfLine red, out _);
            CadCommandSession session = Session(document);

            Run(session, "GETSEL", P(5, 0), Enter);
            Assert.Contains("Collecting ALL objects on layer A...", session.History);
            Assert.Contains("1 object has been placed in the active selection set.", session.History);
            Run(session, "GETSEL", P(5, 0), Esc);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Ssx_TakesTheFilterOfAnObject_AndChangesIt()
        {
            CadDocument document = Blank();
            SelectionDrawing(document, out DxfLine red, out DxfCircle circle);
            CadCommandSession session = Session(document);

            Run(session, "SSX");
            Assert.Equal("Select object <None>:", session.PromptText);
            Run(session, P(5, 0));
            Assert.Contains("Current filter: ((0 . \"LINE\") (8 . \"A\") (62 . 1) (210 0.0 0.0 1.0))", session.History);
            Assert.StartsWith("Enter filter option [Block/Color/Entity", session.PromptText);
            Run(session, "Color", Enter, "LA", Enter, Enter);
            Assert.Contains("2 found.", session.History);

            Run(session, "SSX", Enter, "Entity", "CIRCLE", Enter);
            Assert.Contains("1 found.", session.History);
            Run(session, "ERASE", "P", Enter);
            Assert.Equal(2, All<DxfEntity>(document.ModelSpace).Count);
        }

        [Fact]
        public void Ssx_RunsFromAutoLisp()
        {
            CadDocument document = Blank();
            SelectionDrawing(document, out _, out _);
            CadCommandSession session = Session(document);

            Run(session, "(command \"SSX\" \"\" \"E\" \"LINE\" \"LA\" \"0\" \"\")");

            Assert.Contains("1 found.", session.History);
        }
    }
}
