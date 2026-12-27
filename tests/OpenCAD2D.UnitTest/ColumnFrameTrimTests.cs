using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TRIM cuts at an MTEXT in columns by its frame, every column wide and the column height high, as AutoCAD 2021 does
    /// (accoreconsole, 2026-12-27: two columns 45 wide, a gutter of 10, 80 high, letters 5: -1.667 to 101.667 by -81.667).
    /// </summary>
    public sealed class ColumnFrameTrimTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        public void TrimCutsAtTheFrameOfTheColumns()
        {
            CadDocument document = Blank();
            var words = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 5,
                Contents = "aaaa\\Pbbbb",
                Height = 80,
            };
            document.Database.ModelSpace.AppendEntity(words);
            words.SetStaticColumns(45, 10, 2);
            var line = new DxfLine(new GeoPoint3(20, 40, 0), new GeoPoint3(20, -200, 0));
            document.Database.ModelSpace.AppendEntity(line);

            Run(Session(document), "TRIM", "O", "S", "T", new[] { words.Handle }, Enter, P(20, -10), Enter);

            double[] ends = All<DxfLine>(document.ModelSpace)
                .SelectMany(l => new[] { l.StartPoint.Y, l.EndPoint.Y })
                .OrderBy(y => y)
                .ToArray();
            Assert.Equal(4, ends.Length);
            Assert.Equal(-81.6667, ends[1], 3);
            Assert.Equal(1.6667, ends[2], 3);
        }
    }
}
