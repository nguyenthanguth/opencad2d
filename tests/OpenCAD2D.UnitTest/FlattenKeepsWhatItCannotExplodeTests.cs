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
        // A 3DSOLID with a flat face of 60 by 40, made as a REGION and renamed in the text, standing at the height given.
        private static DxfDatabase Drawing(double height)
        {
            var database = new DxfDatabase("AC1032");
            var box = new DxfPolyline { Closed = true };
            box.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            box.AddVertexAt(1, new GeoPoint2(60, 0), 0.0, 0.0, 0.0);
            box.AddVertexAt(2, new GeoPoint2(60, 40), 0.0, 0.0, 0.0);
            box.AddVertexAt(3, new GeoPoint2(0, 40), 0.0, 0.0, 0.0);
            box.Elevation = height;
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

        // A tilted INSERT stretched 2 by 3 of a block that holds the solid at the height given, then FLATTEN.
        private static (CadCommandSession, DxfBlockReference) FlattenATiltedInsert(double height)
        {
            CadDocument document = CadDocument.From(Drawing(height), "s.dxf");
            CadCommandSession session = Session(document);
            string solid = document.ModelSpace.Block.OfType<DxfUnknownEntity>().Single().Handle;
            Run(session, "-BLOCK", "B", P(0, 0), new[] { solid }, Enter);
            Run(session, "-INSERT", "B", P(100, 100), "2", "3", "0");
            string handle = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            document.ApplyEdit("TILT", null, s =>
                ((DxfBlockReference)s.Document.FindEntity(handle)).Normal = new GeoVector3(0, -0.6, 0.8)
            );

            Run(session, "FLATTEN", new[] { handle }, Enter, "No");

            return (session, (DxfBlockReference)document.FindEntity(handle));
        }

        [Fact]
        public void ATiltedInsertOfABlockWithASolid_IsLeftAsItIs()
        {
            // The solid stands 10 above the block's plane, so that the block has depth and the INSERT must be taken apart.
            (CadCommandSession session, DxfBlockReference left) = FlattenATiltedInsert(10.0);

            Assert.Contains(session.History, line => line.Contains("cannot be exploded (3DSOLID 1)"));
            Assert.False(left.IsErased);
            Assert.Equal("B", left.Name);
            Assert.Equal(-0.6, left.Normal.Y, 9);
        }

        [Fact]
        public void ATiltedInsertOfABlockWithAFlatSolid_IsPutFlatWhole()
        {
            // The solid's box shows it lies in the block's plane: nothing needs taking apart, and the INSERT is turned up,
            // its Y scale 3 seen at 0.8.
            (CadCommandSession session, DxfBlockReference flat) = FlattenATiltedInsert(0.0);

            Assert.DoesNotContain(session.History, line => line.Contains("cannot be exploded"));
            Assert.False(flat.IsErased);
            Assert.Equal("B", flat.Name);
            Assert.Equal(1.0, flat.Normal.Z, 9);
            Assert.Equal(2.0, flat.ScaleFactors.X, 9);
            Assert.Equal(2.4, flat.ScaleFactors.Y, 9);
        }
    }
}
