using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The snaps of a layout against those of the model space a viewport shows (fix3-fb3a, CMD-25): the nearest point of a line
    /// of the paper is the snap AutoCAD takes only where none other lies within the aperture, so an endpoint of the model
    /// space within it is taken over it, however much nearer the cursor the paper's line lies. Nearer of two snaps of the same
    /// standing still wins. Millimetres.
    /// </summary>
    public sealed class ViewportSnapNearestPriorityTests
    {
        /// <summary>
        /// A drawing whose model space holds a line from (0, 0) to (100, 0), and whose layout L holds a viewport 200 by 100
        /// about (120, 70) looking at (50, 25) over a height of 200 (the end (0, 0) is at (95, 57.5) on the sheet) and a line
        /// of the paper from (90, 57.7) to (140, 57.7).
        /// </summary>
        private static CadDocument Sheet(bool paperLine = true)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var sheet = new DxfLayout { LayoutName = "L" };
            sheet.AddToLayoutDictionary(database, null);
            sheet.Initialize();
            var viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(120, 70, 0),
                Width = 200,
                Height = 100,
            };
            sheet.BlockTableRecord.AppendEntity(viewport);
            viewport.ViewCenter = new GeoPoint2(50, 25);
            viewport.ViewHeight = 200;
            viewport.On = true;

            if (paperLine)
            {
                sheet.BlockTableRecord.AppendEntity(
                    new DxfLine(new GeoPoint3(90, 57.7, 0), new GeoPoint3(140, 57.7, 0))
                );
            }

            CadDocument document = CadDocument.From(database, "sheet.dxf");
            document.CurrentSpace = document.Spaces.Single(s => s.Name == "L");
            return document;
        }

        private static CadSnapResult Through(CadSnapModes modes, GeoPoint2 cursor, bool paperLine = true)
        {
            CadDocument document = Sheet(paperLine);
            var snap = new ObjectSnap(Tight) { Modes = modes };
            CadSpace space = document.CurrentSpace;
            CadSnapResult own = snap.Snap(document.GetPickIndex(space), cursor, 3.0);
            return CadViewportSnap.Through(document, space, snap, own, cursor, 3.0, null, null);
        }

        [Fact]
        public void AnEndpointOfTheModelWithinTheAperture_IsTakenOverTheNearestPointOfAPaperLineUnderTheCursor()
        {
            CadSnapResult result = Through(CadSnapModes.Endpoint | CadSnapModes.Nearest, P(97.5, 57.7));

            Assert.Equal(CadSnapKind.Endpoint, result.Kind);
            Assert.NotNull(result.ViewportHandle);
            Near(P(95, 57.5), result.Point, 1E-9);
        }

        [Fact]
        public void WithOnlyNearestOnAndNothingOnThePaper_TheNearestPointOfTheModelLineIsTaken()
        {
            CadSnapResult result = Through(CadSnapModes.Nearest, P(120, 58), paperLine: false);

            Assert.Equal(CadSnapKind.Nearest, result.Kind);
            Assert.NotNull(result.ViewportHandle);
            Near(P(120, 57.5), result.Point, 1E-9);
        }

        [Fact]
        public void WithOnlyNearestOn_TheNearestPointOfThePaperLineStaysWhereItIsNearer()
        {
            CadSnapResult result = Through(CadSnapModes.Nearest, P(97.5, 57.7));

            Assert.Equal(CadSnapKind.Nearest, result.Kind);
            Assert.Null(result.ViewportHandle);
            Near(P(97.5, 57.7), result.Point, 1E-9);
        }

        [Fact]
        public void AnEndpointOfThePaper_StillWinsWhereItIsNearerThanTheModelsEndpoint()
        {
            CadSnapResult result = Through(CadSnapModes.Endpoint | CadSnapModes.Nearest, P(92.5, 57.7));

            Assert.Equal(CadSnapKind.Endpoint, result.Kind);
            Assert.Null(result.ViewportHandle);
            Near(P(90, 57.7), result.Point, 1E-9);
        }
    }
}
