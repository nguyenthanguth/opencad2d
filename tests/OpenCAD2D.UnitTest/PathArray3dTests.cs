using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// ARRAYPATH along a 3D polyline, and the Align items setting it keeps, against AutoCAD 2021's accoreconsole (probes b and c
    /// of C17): it makes an associative array whose path is stored as a chain of lines, items 20 apart from (0,0,0) along
    /// (0,0,0) (100,0,0) (100,50,20), the last two at (100,18.5695,7.4278) and (100,37.139,14.8556); Align items No of one
    /// command is the default of the next, through U, and the Z direction is not kept.
    /// </summary>
    public sealed class PathArray3dTests
    {
        private static (CadCommandSession Session, string Item, string Path) Skew()
        {
            var database = new DxfDatabase("AC1027");
            var item = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(2, 0, 0));
            var path = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 20) },
                false
            );
            database.ModelSpace.AppendEntity(item);
            database.ModelSpace.AppendEntity(path);
            CadCommandSession session = Session(CadDocument.From(database, "path3d.dxf"));
            session.Tolerance = Tolerance.Default;
            return (session, item.Handle, path.Handle);
        }

        private static List<GeoPoint3> Positions(CadDocument document)
        {
            DxfBlockReference insert = All<DxfBlockReference>(document.ModelSpace).Single();
            CadArrays.Record record = CadArrays.Find(document.Database, insert);
            Assert.NotNull(record);
            return insert
                .BlockTableRecord.OfType<DxfBlockReference>()
                .Select(i => i.Position)
                .OrderBy(p => p.X)
                .ThenBy(p => p.Y)
                .ToList();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("dxf")]
        [InlineData("dwg")]
        public void AnArrayAlongA3DPolyline_IsAssociative_AndItsItemsFollowTheHeightOfThePath(string reopened)
        {
            (CadCommandSession session, string item, string path) = Skew();

            Run(session, "ARRAYPATH", new[] { item }, Enter, P(10, 0), "I", "20", "", "X");

            CadDocument document = session.Document;

            if (reopened != null)
            {
                string file = Path.Combine(
                    Path.GetTempPath(),
                    "path3d-" + Guid.NewGuid().ToString("N") + "." + reopened
                );
                document.SaveAs(file);
                document = CadDocument.Open(file);
                File.Delete(file);
            }

            List<GeoPoint3> found = Positions(document);
            Assert.Equal(8, found.Count);
            double[,] last =
            {
                { 100, 18.5695, 7.4278 },
                { 100, 37.1391, 14.8556 },
            };

            for (int i = 0; i < 2; i++)
            {
                GeoPoint3 p = found[6 + i];
                Assert.InRange(p.X, last[i, 0] - 0.001, last[i, 0] + 0.001);
                Assert.InRange(p.Y, last[i, 1] - 0.001, last[i, 1] + 0.001);
                Assert.InRange(p.Z, last[i, 2] - 0.001, last[i, 2] + 0.001);
            }
        }

        [Fact]
        public void AlignItems_IsKeptForTheNextCommand_ThroughUndo()
        {
            (CadCommandSession session, string item, _) = Skew();
            Run(session, "ARRAYPATH", new[] { item }, Enter, P(10, 0), "A", "N", "X");
            Run(session, "U");

            Run(session, "ARRAYPATH", new[] { item }, Enter, P(10, 0), "A");

            Assert.Equal("Align arrayed items to path? [Yes/No] <No>:", session.PromptText);
            Run(session, "Y", "X");
            Run(session, "U", "ARRAY", new[] { item }, Enter, "PA", P(10, 0), "A");
            Assert.Equal("Align arrayed items to path? [Yes/No] <Yes>:", session.PromptText);
        }
    }
}
