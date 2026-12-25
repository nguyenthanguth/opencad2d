using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The middle grip of a side of a hatch's boundary stretched by the grip edit at the command line: both ends of the side
    /// follow, in one undo step.
    /// </summary>
    public sealed class HatchMidpointGripCommandTests
    {
        [Fact]
        public void StretchedFromTheCommandLine_TakesBothEndsOfItsSideAlong()
        {
            CadDocument document = Blank();
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(100, 0), new GeoPoint2(100, 60), new GeoPoint2(0, 60) },
                null
            );
            document.Database.ModelSpace.AppendEntity(hatch);
            string handle = hatch.Handle;
            CadCommandSession session = Session(document);
            document.Selection.Set(new[] { handle });

            // The grip after the hatch's own and the corner (0, 0): the middle of the side along the X axis.
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, 2) }));
            Run(session, "50,-20");

            var loop = (GeoPolygonArc3)Entity<DxfHatch>(document, handle).GetLoopAt(0).Polyline;
            Assert.Equal(-20.0, loop[0].Y, 9);
            Assert.Equal(-20.0, loop[1].Y, 9);
            Assert.Equal(60.0, loop[2].Y, 9);
            Run(session, "U");
            var back = (GeoPolygonArc3)Entity<DxfHatch>(document, handle).GetLoopAt(0).Polyline;
            Assert.Equal(0.0, back[0].Y, 9);
        }
    }
}
