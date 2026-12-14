using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Two behaviours an audit called faults, measured in AutoCAD 2021 (accoreconsole, 2026-12-14) and found to be AutoCAD's own:
    /// the previous selection (P) takes objects on a layer frozen since they were selected, and a bearing (N45dE, S30dW, N) typed
    /// as an angle or a spherical elevation is counted from ANGBASE by ANGDIR like any other angle.
    /// </summary>
    public class Om1AutoCadParityPinsTests
    {
        private static CadDocument Counting(double angbase, bool clockwise)
        {
            CadDocument document = Blank();
            document.Database.Angbase = angbase;
            document.Database.Angdir = clockwise;
            return document;
        }

        private static GeoPoint3 EndOf(CadDocument document, string typed)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), typed, Enter);
            return All<DxfLine>(document.ModelSpace).Last().EndPoint;
        }

        [Fact]
        public void AMoveOfThePreviousSelection_TakesTheObjectOnALayerFrozenSinceItWasSelected()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS" });
            document.Database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "WALLS" }
            );
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            // A MOVE leaves its selection as the previous one (a SELECT would leave it as the pickfirst set, which MOVE takes whole).
            Run(session, "MOVE", new[] { All<DxfLine>(document.ModelSpace).Single().Handle }, Enter, P(0, 0), P(1, 0));
            document.Database.LayerTable["WALLS"].IsFrozen = true;

            Run(session, "MOVE", "P", Enter, P(0, 0), P(4, 5));

            // AutoCAD 2021: "1 found" and the line is at (5, 5) to (15, 5).
            Near(new GeoPoint3(5, 5, 0), All<DxfLine>(document.ModelSpace).Single().StartPoint, 1E-9);
        }

        [Fact]
        public void BearingsUnderAngbaseNinetyAndClockwise_AreCountedFromTheNorthClockwise_AsAutoCadCountsThem()
        {
            CadDocument north = Counting(Math.PI / 2.0, true);

            Near(new GeoPoint3(7.07107, 7.07107, 0), EndOf(north, "@10<N45dE"), 1E-4);
            Near(new GeoPoint3(-8.66025, -5, 0), EndOf(north, "@10<S30dW"), 1E-4);
            Near(new GeoPoint3(10, 0, 0), EndOf(north, "@10<N"), 1E-4);
        }

        [Fact]
        public void BearingsUnderAngbaseZeroAndClockwise_TurnWithAngdirToo()
        {
            CadDocument clockwise = Counting(0.0, true);

            Near(new GeoPoint3(0, -10, 0), EndOf(clockwise, "@10<N"), 1E-4);
            Near(new GeoPoint3(7.07107, -7.07107, 0), EndOf(clockwise, "@10<N45dE"), 1E-4);
        }

        [Fact]
        public void TheElevationOfASphericalPoint_IsCountedByAngbaseAndAngdirToo()
        {
            // AutoCAD 2021: with ANGDIR 1 and ANGBASE 0 the elevation 30 goes below the plane; with ANGBASE 90 it is 60 above it.
            Near(new GeoPoint3(8.66025, 0, -5), EndOf(Counting(0.0, true), "@10<0<30"), 1E-4);
            Near(new GeoPoint3(0, 5, 8.66025), EndOf(Counting(Math.PI / 2.0, true), "@10<0<30"), 1E-4);
        }
    }
}
