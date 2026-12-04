using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A dimension inside a block made with a base point away from the origin keeps its picture in the old coordinates and
    /// places it with group 12 (<see cref="DxfDimension.DimBlockPosition"/>). Display, XCLIP culling, redraw, EXPLODE and
    /// <c>nentsel</c> must all place the picture through <c>PicturePlacing</c>.
    /// </summary>
    public class DimensionBlockPositionTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-3, 1E-3);

        private static void Near(GeoPoint3 expected, GeoPoint3 actual) =>
            Assert.True(expected.IsEqualTo(actual, Tol), "expected " + expected + ", got " + actual);

        /// <summary>
        /// Builds a drawing with block <c>HOLDER</c> containing a line from (-100, 0) to (0, 0) and a rotated dimension from
        /// (-100, 0) to (0, 0) (dim line at y 20) whose <c>*D</c> picture was drawn at the old world coordinates
        /// (9900..10000, 2000..2020) and shifted back by group 12 = (-10000, -2000, 0) with group 70 = 0, then inserts
        /// <c>HOLDER</c> at (10000, 2000) with scale 1.2.
        /// </summary>
        private static DxfDatabase PlacedBlockDrawing(bool withClip)
        {
            var db = new DxfDatabase("AC1027");
            var picture = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(picture);
            picture.AppendEntity(new DxfLine(new GeoPoint3(9900.0, 2020.0, 0.0), new GeoPoint3(10000.0, 2020.0, 0.0)));
            picture.AppendEntity(new DxfLine(new GeoPoint3(9900.0, 2000.0, 0.0), new GeoPoint3(9900.0, 2020.0, 0.0)));
            picture.AppendEntity(new DxfLine(new GeoPoint3(10000.0, 2000.0, 0.0), new GeoPoint3(10000.0, 2020.0, 0.0)));

            var holder = new DxfBlockTableRecord { Name = "HOLDER" };
            db.BlockTable.Add(holder);
            holder.AppendEntity(new DxfLine(new GeoPoint3(-100.0, 0.0, 0.0), new GeoPoint3(0.0, 0.0, 0.0)));

            var dim = new DxfRotatedDimension(
                0.0,
                new GeoPoint3(-100.0, 0.0, 0.0),
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(0.0, 20.0, 0.0),
                string.Empty,
                null
            )
            {
                DimBlock = picture,
            };
            holder.AppendEntity(dim);

            var insert = new DxfBlockReference(new GeoPoint3(10000.0, 2000.0, 0.0), holder)
            {
                ScaleFactors = new GeoVector3(1.2, 1.2, 1.2),
            };
            db.ModelSpace.AppendEntity(insert);

            if (withClip)
            {
                db.XclipFrame = 0;
                insert.ClipTo(
                    new[] { new GeoPoint2(9850.0, 1950.0), new GeoPoint2(10050.0, 2050.0) },
                    GeoTransform3.Identity
                );
            }

            // Rewrite the dimension record to carry group 12 = (-10000, -2000, 0) and group 70 = 0 (bit 32 clear).
            string dxf = db.ToText();
            string marker = " 70\n32\n";
            int at = dxf.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(at >= 0);
            string patched =
                dxf.Substring(0, at) + " 12\n-10000\n 22\n-2000\n 32\n0\n" + dxf.Substring(at + marker.Length);
            return DxfDatabase.Parse(patched);
        }

        private static DxfDatabase StandalonePlacedDimDrawing()
        {
            var db = new DxfDatabase("AC1027");
            var picture = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(picture);
            picture.AppendEntity(new DxfLine(new GeoPoint3(10000.0, 2020.0, 0.0), new GeoPoint3(10100.0, 2020.0, 0.0)));
            picture.AppendEntity(new DxfLine(new GeoPoint3(10000.0, 2000.0, 0.0), new GeoPoint3(10000.0, 2020.0, 0.0)));
            picture.AppendEntity(new DxfLine(new GeoPoint3(10100.0, 2000.0, 0.0), new GeoPoint3(10100.0, 2020.0, 0.0)));

            var dim = new DxfRotatedDimension(
                0.0,
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(100.0, 0.0, 0.0),
                new GeoPoint3(100.0, 20.0, 0.0),
                string.Empty,
                null
            )
            {
                DimBlock = picture,
            };
            db.ModelSpace.AppendEntity(dim);

            string dxf = db.ToText();
            string marker = " 70\n32\n";
            int at = dxf.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(at >= 0);
            string patched =
                dxf.Substring(0, at) + " 12\n-10000\n 22\n-2000\n 32\n0\n" + dxf.Substring(at + marker.Length);
            return DxfDatabase.Parse(patched);
        }

        [Fact]
        public void ADimensionWithGroup12InsideAScaledInsert_DrawsAtTheTransformedLocalPosition_InBothDxfAndDwg()
        {
            DxfDatabase dxfDb = PlacedBlockDrawing(withClip: false);
            var stream = new MemoryStream();
            DwgWriter.Write(dxfDb, stream);
            DxfDatabase dwgDb = DwgReader.Open(new MemoryStream(stream.ToArray(), false));

            foreach (DxfDatabase db in new[] { dxfDb, dwgDb })
            {
                CadDocument doc = CadDocument.From(db, "placed.dxf");
                DisplayList2 list = doc.GetDisplay(doc.ModelSpace);

                // Expected: line at (9880..10000, 2000) and dim picture at (9880..10000, 2000..2024), NOT (21880..22000, 4400..4424).
                Assert.False(list.Bounds.IsEmpty);
                Assert.InRange(list.Bounds.MinX, 9879.0, 9881.0);
                Assert.InRange(list.Bounds.MaxX, 9999.0, 10001.0);
                Assert.InRange(list.Bounds.MinY, 1999.0, 2001.0);
                Assert.InRange(list.Bounds.MaxY, 2023.0, 2025.0);

                // Pick hits the dimension line where it is drawn and misses the unshifted ghost position.
                PickIndex index = doc.GetPickIndex(doc.ModelSpace);
                Assert.NotEmpty(index.Pick(9940.0, 2024.0, 5.0));
                Assert.Empty(index.Pick(21940.0, 4424.0, 5.0));
            }
        }

        [Fact]
        public void ADimensionWithGroup12InsideAClippedInsert_IsNotCulledAwayByXClip()
        {
            DxfDatabase db = PlacedBlockDrawing(withClip: true);
            CadDocument doc = CadDocument.From(db, "clipped.dxf");
            DisplayList2 list = doc.GetDisplay(doc.ModelSpace);

            // The clip box (9850..10050, 1950..2050) wraps the placed dim (9880..10000, 2000..2024) tightly.
            // If ClipCull ignores group 12, the dim's local box lies at (9900..10000, 2000..2020) and is wrongly culled out,
            // leaving only the single line at y = 2000 (MaxY == 2000 instead of 2024).
            Assert.False(list.Bounds.IsEmpty);
            Assert.InRange(list.Bounds.MaxY, 2023.0, 2025.0);
        }

        [Fact]
        public void Redraw_ClearsGroup12_SoTheFreshPictureDrawsAtTheDimensionsOwnPoints()
        {
            DxfDatabase db = StandalonePlacedDimDrawing();
            CadDocument doc = CadDocument.From(db, "redraw.dxf");
            DxfDimension dim = db.ModelSpace.OfType<DxfDimension>().Single();

            Assert.True(CadCommands.Redraw(dim, db));

            Near(new GeoPoint3(0.0, 0.0, 0.0), dim.DimBlockPosition);
            DisplayList2 list = doc.GetDisplay(doc.ModelSpace);
            Assert.False(list.Bounds.IsEmpty);
            Assert.InRange(list.Bounds.MinX, -5.0, 5.0);
            Assert.InRange(list.Bounds.MaxX, 95.0, 105.0);
            Assert.InRange(list.Bounds.MinY, -5.0, 5.0);
            Assert.InRange(list.Bounds.MaxY, 15.0, 30.0);
        }

        [Fact]
        public void ExplodeOfAScaledInsertHoldingADimensionWithGroup12_RedrawsAtTheTransformedPointsAndClearsGroup12()
        {
            DxfDatabase db = PlacedBlockDrawing(withClip: false);
            CadDocument doc = CadDocument.From(db, "explode.dxf");
            CadCommandSession session = Session(doc);
            DxfBlockReference insert = db.ModelSpace.OfType<DxfBlockReference>().Single();
            string originalPictureName = db.BlockTable["HOLDER"].OfType<DxfDimension>().Single().DimBlock.Name;

            Run(session, "EXPLODE", new[] { insert.Handle }, Enter);

            DxfRotatedDimension exploded = db.ModelSpace.OfType<DxfRotatedDimension>().Single();
            Near(new GeoPoint3(0.0, 0.0, 0.0), exploded.DimBlockPosition);
            Assert.NotEqual(originalPictureName, exploded.DimBlock.Name);
            Assert.Equal(120.0, exploded.Measurement, 6);

            DisplayList2 list = doc.GetDisplay(doc.ModelSpace);
            Assert.InRange(list.Bounds.MinX, 9875.0, 9885.0);
            Assert.InRange(list.Bounds.MaxX, 9995.0, 10005.0);
            Assert.InRange(list.Bounds.MinY, 1995.0, 2005.0);
            Assert.InRange(list.Bounds.MaxY, 2020.0, 2035.0);
        }

        [Fact]
        public void NentselpOnADimensionWithGroup12_PicksTheNestedLineAtItsPlacedWorldCoordinates()
        {
            DxfDatabase db = StandalonePlacedDimDrawing();
            CadDocument doc = CadDocument.From(db, "nentsel.dxf");
            CadCommandSession session = Session(doc);
            session.PickAperture = 5.0;

            DxfDimension dim = db.ModelSpace.OfType<DxfDimension>().Single();
            string dimLineHandle = dim.DimBlock.OfType<DxfLine>().First().Handle;

            // Pick at (50, 20), where the dim line (10000..10100, 2020) shifted by (-10000, -2000) is drawn.
            int before = session.History.Count;
            session.Feed("(setq r (nentselp '(50 20 0)))");
            session.Feed("(cdr (assoc 5 (entget (car r))))");
            session.Feed("(caddr r)");
            string output = string.Join("\n", session.History.Skip(before));

            Assert.Contains("\"" + dimLineHandle + "\"", output, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("-10000.0", output, StringComparison.Ordinal);
            Assert.Contains("-2000.0", output, StringComparison.Ordinal);
        }

        [Fact]
        public void FindNestedPick_FindsADimensionWithGroup12InsideAScaledInsert()
        {
            DxfDatabase db = PlacedBlockDrawing(withClip: false);
            DxfBlockReference insert = db.ModelSpace.OfType<DxfBlockReference>().Single();
            DxfDimension dim = db.BlockTable["HOLDER"].OfType<DxfDimension>().Single();

            // Dimension line is drawn at (9880..10000, 2024); line in HOLDER is at y = 2000.
            DxfEntity picked = CadDocument.FindNestedPick(db, insert, new GeoPoint2(9940.0, 2024.0), 5.0, entity: true);

            Assert.Same(dim, picked);
        }
    }
}
