using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a solve writes into the drawing meets its constraints to the last digits, which AutoCAD 2021's AUDIT asks of a
    /// DWG: two lines fixed, made equal and then level at their ends were left 3.6E-9 unlike in length, 2 errors.
    /// </summary>
    public class ConstraintWrittenExactTests
    {
        [Fact]
        public void Two_fixed_lines_made_equal_and_then_level_are_as_long_as_each_other()
        {
            CadCommandSession s = Session(Blank());
            s.Tolerance = Tolerance.Default;
            Run(s, "LINE", P(0, 0), P(100, 30), Enter);
            Run(s, "LINE", P(0, 50), P(100, 90), Enter);
            Run(s, "GCFIX", "O", P(37, 11.1));
            Run(s, "GCFIX", "O", P(37, 64.8));
            Run(s, "GCEQUAL", P(37, 11.1), P(37, 64.8));
            Run(s, "GCHORIZONTAL", "2P", P(99, 29.7), P(96, 87.8));

            List<DxfLine> lines = All<DxfLine>(s.Document.ModelSpace);
            double first = lines[0].StartPoint.DistanceTo(lines[0].EndPoint);
            double second = lines[1].StartPoint.DistanceTo(lines[1].EndPoint);

            Assert.True(Math.Abs(first - second) < 1E-10, first + " " + second);
            Assert.True(Math.Abs(lines[0].EndPoint.Y - lines[1].EndPoint.Y) < 1E-10);
            Near(new GeometryHelper.Geometry.GeoPoint3(-50, 30, 0), lines[1].EndPoint, 1E-10);
        }
    }
}
