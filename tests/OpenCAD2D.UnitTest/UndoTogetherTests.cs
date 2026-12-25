using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>UNDO and REDO of many steps at once read the drawing once, after the last step.</summary>
    public sealed class UndoTogetherTests
    {
        private static CadDocument Lines(out CadCommandSession session)
        {
            var database = new DxfDatabase("AC1027");
            CadDocument document = CadDocument.From(database, "steps.dxf");
            session = Session(document);
            Run(session, "OSMODE", "0");

            for (int i = 0; i < 10; i++)
            {
                Run(session, "LINE", P(0, i * 10), P(100, i * 10), Enter);
            }

            return document;
        }

        [Fact]
        public void UndoAndRedoOfTenSteps_TellTheDrawingChangedOnceEach()
        {
            CadDocument document = Lines(out CadCommandSession session);
            int changes = 0;
            document.Changed += (sender, e) => changes++;

            Run(session, "UNDO", "10");

            Assert.Equal(1, changes);
            Assert.Empty(document.Database.ModelSpace.OfType<DxfLine>());

            changes = 0;
            Run(session, "REDO");

            Assert.Equal(1, changes);
            Assert.Equal(10, document.Database.ModelSpace.OfType<DxfLine>().Count());
        }

        [Fact]
        public void ADescriptionOfALayer_DrawsNothingAgain()
        {
            CadDocument document = Lines(out _);
            CadLayerEditor.Add(document, "A");
            var shown = document.GetDisplay(document.ModelSpace);

            CadLayerEditor.SetDescription(document, "A", "walls");

            Assert.Same(shown, document.GetDisplay(document.ModelSpace));
        }
    }
}
