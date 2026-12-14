using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// DIMBREAK Multiple over several dimensions a line crosses, as AutoCAD 2021's console took it (a level dimension and a
    /// multileader, Multiple then Auto: "2 objects modified", each broken where the line crosses it, Remove making each whole):
    /// each dimension broken where the line crosses it, the count said, and Remove making all of them whole again.
    /// </summary>
    public class DimBreakMultipleCrossingTests
    {
        /// <summary>
        /// Three dimensions, a level one over 0 to 100 and two upright ones left and right of it, and a line from (-30, -15) to
        /// (130, -15) that crosses the extension lines of the first and the dimension lines of the others.
        /// </summary>
        private static CadDocument Crossed(out string[] handles)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));
            Run(session, "DLI", P(30, -50), P(30, 40), P(-20, 0));
            Run(session, "DLI", P(70, -50), P(70, 40), P(120, 0));
            document.Database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(-30, -15, 0), new GeoPoint3(130, -15, 0))
            );
            handles = All<DxfRotatedDimension>(document.ModelSpace).Select(d => d.Handle).ToArray();
            Assert.Equal(3, handles.Length);
            return document;
        }

        /// <summary>The lines each dimension draws, its own, in the order of the handles.</summary>
        private static Dictionary<string, List<string>> Lines(CadDocument document) =>
            All<DxfRotatedDimension>(document.ModelSpace)
                .ToDictionary(
                    d => d.Handle,
                    d =>
                        d.DimBlock.OfType<DxfLine>()
                            .Where(l => !l.IsErased && l.Layer != "Defpoints")
                            .Select(l =>
                                string.Join(
                                    ",",
                                    new[] { l.StartPoint.X, l.StartPoint.Y, l.EndPoint.X, l.EndPoint.Y }.Select(v =>
                                        v.ToString("R", CultureInfo.InvariantCulture)
                                    )
                                )
                            )
                            .OrderBy(s => s, StringComparer.Ordinal)
                            .ToList()
                );

        [Fact]
        public void Multiple_BreaksEachDimensionTheLineCrosses_SaysHowManyWereChanged_AndRemoveMakesThemWhole()
        {
            CadDocument document = Crossed(out string[] handles);
            Dictionary<string, List<string>> whole = Lines(document);
            CadCommandSession session = Session(document);

            Run(session, "DIMBREAK", "M", handles, Enter);
            Run(session, Enter);

            Assert.Equal("3 objects modified", session.History.Last());
            Dictionary<string, List<string>> broken = Lines(document);

            foreach (string handle in handles)
            {
                Assert.True(
                    broken[handle].Count > whole[handle].Count,
                    "the dimension " + handle + " is broken where the line crosses it"
                );
            }

            // No line of a dimension but those of the break lies across the line y = -15 any longer: the line is crossed by a gap.
            foreach (string handle in handles)
            {
                Assert.DoesNotContain(
                    Entity<DxfRotatedDimension>(document, handle)
                        .DimBlock.OfType<DxfLine>()
                        .Where(l => !l.IsErased && l.Layer != "Defpoints"),
                    l =>
                        Math.Min(l.StartPoint.Y, l.EndPoint.Y) < -15 - 1E-6
                        && Math.Max(l.StartPoint.Y, l.EndPoint.Y) > -15 + 1E-6
                        && Math.Abs(l.StartPoint.X - l.EndPoint.X) < 1E-6
                );
            }

            Run(session, "DIMBREAK", "M", handles, Enter, "R");

            Assert.Equal(whole, Lines(document));
        }
    }
}
