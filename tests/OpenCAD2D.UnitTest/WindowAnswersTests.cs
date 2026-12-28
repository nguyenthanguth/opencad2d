using System;
using System.Linq;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What only AutoCAD 2021's window could tell (W1, 2026-12-29), measured in an acad.exe of our own: the crossings ORTHO
    /// gives with Extension and Parallel, and the Viewports dialog's Four: Right and Four: Left.
    /// </summary>
    public class WindowAnswersTests
    {
        private const double Aperture = 2.5;

        // A line (10, 40)-(40, 55), its end (40, 55) rested on with Extension: the extension runs along y = 35 + x / 2.
        private static ObjectSnap Extending(out PickIndex index)
        {
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, TestDrawings.Line(10, 40, 40, 55, handle: "E1")),
                "extension.dxf"
            );
            index = document.GetPickIndex(document.ModelSpace);
            var snap = new ObjectSnap(Tight)
            {
                Modes = CadSnapModes.Extension,
                Tracking = true,
                Ortho = true,
            };
            Assert.True(snap.Acquire(index, P(39.8, 54.9), Aperture));
            return snap;
        }

        // AutoCAD 2021: the axis is the one ortho takes towards the point rested on, wherever the cursor lies on the
        // extension, and the point is where the extension's line crosses it.
        [Theory]
        [InlineData(0, 0, 60, 65.2, 0, 35)]
        [InlineData(0, 80, 60, 65.2, 90, 80)]
        [InlineData(60, 50, 65, 67.7, 30, 50)]
        [InlineData(60, 50, 100, 85.3, 30, 50)]
        [InlineData(80, 0, 60, 65.2, 80, 75)]
        public void UnderOrtho_AnExtensionGivesItsCrossingWithTheAxisOfThePointRestedOn(
            double baseX,
            double baseY,
            double cursorX,
            double cursorY,
            double x,
            double y
        )
        {
            ObjectSnap snap = Extending(out PickIndex index);

            CadSnapResult result = snap.Snap(index, P(cursorX, cursorY), Aperture, P(baseX, baseY));

            Assert.Equal(CadSnapKind.Extension, result.Kind);
            Near(P(x, y), result.Point, 1E-9);
        }

        [Fact]
        public void UnderOrtho_OffTheExtension_OrthoAloneHoldsTheCursor()
        {
            ObjectSnap snap = Extending(out PickIndex index);

            CadSnapResult result = snap.Snap(index, P(60, 30), Aperture, P(80, 0));

            Assert.Equal(CadSnapKind.Ortho, result.Kind);
            Near(P(80, 30), result.Point, 1E-9);
        }

        [Fact]
        public void UnderOrtho_AParallelGivesNothing()
        {
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, TestDrawings.Line(0, 40, 40, 60, handle: "P1")),
                "parallel.dxf"
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var snap = new ObjectSnap(Tight)
            {
                Modes = CadSnapModes.Parallel,
                Tracking = true,
                Ortho = true,
            };
            Assert.True(snap.Acquire(index, P(20.1, 50.1), Aperture, P(0, 0)));

            // AutoCAD 2021 under ORTHO clicks (80.27, 0): ortho alone.
            CadSnapResult result = snap.Snap(index, P(80, 40.4), Aperture, P(0, 0));

            Assert.Equal(CadSnapKind.Ortho, result.Kind);
            Near(P(80, 0), result.Point, 1E-9);

            snap.Ortho = false;
            Assert.Equal(CadSnapKind.Parallel, snap.Snap(index, P(80, 40.4), Aperture, P(0, 0)).Kind);
        }

        // Review of W1: with the UCS or the snap turned 30 degrees the crossing is the same one turned.
        [Theory]
        [InlineData("ucs")]
        [InlineData("snap")]
        public void UnderATurnedOrtho_AnExtensionCrossesTheTurnedAxis(string turned)
        {
            const double Turn = Math.PI / 6.0;
            GeoPoint2 Turned(double x, double y) =>
                P(x * Math.Cos(Turn) - y * Math.Sin(Turn), x * Math.Sin(Turn) + y * Math.Cos(Turn));
            GeoPoint2 from = Turned(10, 40);
            GeoPoint2 to = Turned(40, 55);
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, TestDrawings.Line(from.X, from.Y, to.X, to.Y, handle: "E1")),
                "turned.dxf"
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var snap = new ObjectSnap(Tight)
            {
                Modes = CadSnapModes.Extension,
                Tracking = true,
                Ortho = true,
            };

            if (turned == "ucs")
            {
                snap.Ucs = CadUcs.InPlane(P(0, 0), Turn);
            }
            else
            {
                snap.SnapAngle = Turn;
            }

            Assert.True(snap.Acquire(index, Turned(39.8, 54.9), Aperture));

            CadSnapResult result = snap.Snap(index, Turned(65, 67.7), Aperture, Turned(60, 50));

            Assert.Equal(CadSnapKind.Extension, result.Kind);
            Near(Turned(30, 50), result.Point, 1E-9);
        }

        // AutoCAD 2021's Viewports dialog: a large tile three quarters wide, three a quarter wide and a third high beside it,
        // the top one of those current. Four: Right has the three on the right.
        [Theory]
        [InlineData("Four: Right", 0.75, 0.0)]
        [InlineData("Four: Left", 0.0, 0.25)]
        public void TheDialogsFourWithALargeTile_AreAutoCADs(string name, double small, double large)
        {
            double[][] tiles = CadTiledViewports
                .PiecesOf(name)
                .Select(t => new[] { t.MinX, t.MinY, t.MaxX, t.MaxY })
                .ToArray();

            Assert.Equal(4, tiles.Length);
            Assert.Equal(new[] { small, 2.0 / 3.0, small + 0.25, 1.0 }, tiles[0]);
            Assert.Equal(new[] { large, 0.0, large + 0.75, 1.0 }, tiles[1]);
            Assert.Equal(new[] { small, 0.0, small + 0.25, 1.0 / 3.0 }, tiles[2]);
            Assert.Equal(new[] { small, 1.0 / 3.0, small + 0.25, 2.0 / 3.0 }, tiles[3]);
        }
    }
}
