using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// FLATTEN takes apart a tilted INSERT of a block with depth, but not one whose block holds what an explode would lose, a
    /// 3DSOLID stretched unlike along the axes: it is left as it is, as EXPLODE leaves it, and said.
    /// </summary>
    public class FlattenKeepsWhatItCannotExplodeTests
    {
        // A 3DSOLID with a flat face of 60 by 40, made as a REGION and renamed in the text.
        private static DxfDatabase Drawing()
        {
            var database = new DxfDatabase("AC1032");
            var box = new DxfPolyline { Closed = true };
            box.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            box.AddVertexAt(1, new GeoPoint2(60, 0), 0.0, 0.0, 0.0);
            box.AddVertexAt(2, new GeoPoint2(60, 40), 0.0, 0.0, 0.0);
            box.AddVertexAt(3, new GeoPoint2(0, 40), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(
                DxfUnknownEntity.CreateRegion(DxfRegionShape.Create(new DxfCurve[] { box }, null, Tight), database)
            );
            string text = database.ToText().Replace("\r\n", "\n");
            int at = text.IndexOf(
                "\nREGION\n",
                text.IndexOf("\nENTITIES\n", StringComparison.Ordinal),
                StringComparison.Ordinal
            );
            return DxfDatabase.Parse(text.Substring(0, at) + "\n3DSOLID\n" + text.Substring(at + "\nREGION\n".Length));
        }

        [Fact]
        public void ATiltedInsertOfABlockWithASolid_IsLeftAsItIs()
        {
            CadDocument document = CadDocument.From(Drawing(), "s.dxf");
            CadCommandSession session = Session(document);
            string solid = document.ModelSpace.Block.OfType<DxfUnknownEntity>().Single().Handle;
            Run(session, "-BLOCK", "B", P(0, 0), new[] { solid }, Enter);
            Run(session, "-INSERT", "B", P(100, 100), "2", "3", "0");
            string handle = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            document.ApplyEdit("TILT", null, s =>
                ((DxfBlockReference)s.Document.FindEntity(handle)).Normal = new GeoVector3(0, -0.6, 0.8)
            );

            Run(session, "FLATTEN", new[] { handle }, Enter, "No");

            Assert.Contains(session.History, line => line.Contains("cannot be exploded (3DSOLID 1)"));
            var left = (DxfBlockReference)document.FindEntity(handle);
            Assert.False(left.IsErased);
            Assert.Equal("B", left.Name);
        }
    }
}
