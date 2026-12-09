using System;
using System.Collections.Generic;
using System.Globalization;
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

        internal static double Group42(DxfDatabase db, DxfDimension dim)
        {
            string[] lines = db.ToText().Split('\n');
            bool inEntity = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                string value = lines[i + 1].Trim();

                if (code == "0")
                {
                    inEntity = false;
                }
                else if (code == "5" && string.Equals(value, dim.Handle, StringComparison.OrdinalIgnoreCase))
                {
                    inEntity = true;
                }
                else if (inEntity && code == "42")
                {
                    return double.Parse(value, CultureInfo.InvariantCulture);
                }
            }

            throw new Xunit.Sdk.XunitException("No group 42 found for dimension " + dim.Handle);
        }

        private static DxfDatabase StandalonePlacedDimDrawingWithOrigin(GeoPoint3 blockOrigin, GeoPoint3 group12)
        {
            var db = new DxfDatabase("AC1027");
            var picture = new DxfBlockTableRecord { Name = "*D", Origin = blockOrigin };
            db.BlockTable.Add(picture);
            // Picture entities at (10000..10100, 2000..2020); with group12 - blockOrigin == (-10000, -2000),
            // PicturePlacing maps the dim line to (0..100, 20) and MTEXT to (70, 20).
            picture.AppendEntity(new DxfLine(new GeoPoint3(10000.0, 2020.0, 0.0), new GeoPoint3(10100.0, 2020.0, 0.0)));
            picture.AppendEntity(new DxfLine(new GeoPoint3(10000.0, 2000.0, 0.0), new GeoPoint3(10000.0, 2020.0, 0.0)));
            picture.AppendEntity(new DxfLine(new GeoPoint3(10100.0, 2000.0, 0.0), new GeoPoint3(10100.0, 2020.0, 0.0)));
            picture.AppendEntity(
                new DxfMText
                {
                    Contents = "100",
                    Location = new GeoPoint3(10070.0, 2020.0, 0.0),
                    TextHeight = 2.5,
                }
            );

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
                dxf.Substring(0, at)
                + " 12\n"
                + group12.X.ToString("R", CultureInfo.InvariantCulture)
                + "\n 22\n"
                + group12.Y.ToString("R", CultureInfo.InvariantCulture)
                + "\n 32\n"
                + group12.Z.ToString("R", CultureInfo.InvariantCulture)
                + "\n"
                + dxf.Substring(at + marker.Length);
            return DxfDatabase.Parse(patched);
        }

        [Fact]
        public void NentselpOnADimensionWithGroup12InsideAScaledInsert_ReturnsTheDimensionAndFourByFourMatrix()
        {
            DxfDatabase db = PlacedBlockDrawing(withClip: false);
            CadDocument doc = CadDocument.From(db, "nentselp_insert_dim12.dxf");
            CadCommandSession session = Session(doc);
            session.PickAperture = 5.0;

            DxfBlockReference insert = db.ModelSpace.OfType<DxfBlockReference>().Single();
            DxfDimension dim = db.BlockTable["HOLDER"].OfType<DxfDimension>().Single();

            int before = session.History.Count;
            session.Feed("(setq r (nentselp '(9940 2024 0)))");
            session.Feed("(cdr (assoc 5 (entget (car r))))");
            session.Feed("(length (caddr r))");
            session.Feed("(length (car (caddr r)))");
            session.Feed("(car (caddr r))");
            session.Feed("(cdr (assoc 5 (entget (car (cadddr r)))))");
            string output = string.Join("\n", session.History.Skip(before));

            Assert.Contains("\"" + dim.Handle + "\"", output, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("\"" + insert.Handle + "\"", output, StringComparison.OrdinalIgnoreCase);
            // 4x4 matrix: 4 rows of 4 elements; first row is (1.2 0.0 0.0 10000.0).
            Assert.Contains("(1.2 0.0 0.0 10000.0)", output, StringComparison.Ordinal);
        }

        [Fact]
        public void RedrawAndExplode_WriteGroup42ScaledByDimlfacAsAutoCad2021Does()
        {
            // Model-space linear dim with DIMLFAC=0.5 and DIMRND=5 -> AutoCAD writes 42 = 51.0 (unrounded).
            DxfDatabase db = StandalonePlacedDimDrawing();
            DxfRotatedDimension modelDim = db.ModelSpace.OfType<DxfRotatedDimension>().Single();
            modelDim.XLine2Point = new GeoPoint3(102.0, 0.0, 0.0);
            modelDim.Dimlfac = 0.5;
            modelDim.Dimrnd = 5.0;
            Assert.True(CadCommands.Redraw(modelDim, db));
            Assert.Equal(51.0, Group42(db, modelDim), 6);

            // Model-space negative DIMLFAC acts as 1.0; paper-space negative DIMLFAC acts as its magnitude.
            modelDim.Dimlfac = -2.0;
            Assert.True(CadCommands.Redraw(modelDim, db));
            Assert.Equal(102.0, Group42(db, modelDim), 6);

            // Scaled INSERT holding a 5800 mm dim with DIMLFAC=0.5 (as ps001 18D3D0):
            // at scale 1.2 the exploded raw length is 6960 and AutoCAD writes group 42 = 3480.
            DxfDatabase blkDb = PlacedBlockDrawing(withClip: false);
            DxfRotatedDimension inBlock = blkDb.BlockTable["HOLDER"].OfType<DxfRotatedDimension>().Single();
            inBlock.XLine1Point = new GeoPoint3(-5800.0, 0.0, 0.0);
            inBlock.XLine2Point = new GeoPoint3(0.0, 0.0, 0.0);
            inBlock.Dimlfac = 0.5;
            CadDocument doc = CadDocument.From(blkDb, "explode_dimlfac.dxf");
            CadCommandSession session = Session(doc);
            DxfBlockReference insert = blkDb.ModelSpace.OfType<DxfBlockReference>().Single();

            Run(session, "EXPLODE", new[] { insert.Handle }, Enter);

            DxfRotatedDimension exploded = blkDb.ModelSpace.OfType<DxfRotatedDimension>().Single();
            Assert.Equal(6960.0, exploded.Measurement, 6);
            Assert.Equal(3480.0, Group42(blkDb, exploded), 6);
        }

        [Fact]
        public void DimJogLine_WithGroup12AndBlockOrigin_PlacesDefaultJogThroughPicturePlacing()
        {
            // Both cases map (10070, 2020) in *D to (70, 20) in world space:
            //   case 1: origin (0, 0, 0), group 12 (-10000, -2000, 0)
            //   case 2: origin (1000, 500, 0), group 12 (-9000, -1500, 0)
            // With words at x=70, DefaultJog puts the jog halfway between 0 and near end of words (~30..34),
            // whereas hand-adding raw DimBlockPosition to case 2 puts words at x=1070 and falls back to x=50.
            double[] jogXs = new double[2];
            (GeoPoint3 Origin, GeoPoint3 Group12)[] cases =
            {
                (GeoPoint3.Origin, new GeoPoint3(-10000.0, -2000.0, 0.0)),
                (new GeoPoint3(1000.0, 500.0, 0.0), new GeoPoint3(-9000.0, -1500.0, 0.0)),
            };

            for (int i = 0; i < cases.Length; i++)
            {
                DxfDatabase db = StandalonePlacedDimDrawingWithOrigin(cases[i].Origin, cases[i].Group12);
                CadDocument doc = CadDocument.From(db, "jog.dxf");
                CadCommandSession session = Session(doc);
                DxfRotatedDimension dim = db.ModelSpace.OfType<DxfRotatedDimension>().Single();

                Run(session, "DIMJOGLINE", new[] { dim.Handle }, Enter);

                IReadOnlyList<DxfTypedValue> jog = dim.GetXDataForApplication("ACAD_DSTYLE_DIMJAG_POSITION");
                Assert.NotNull(jog);
                jogXs[i] = double.Parse(jog[4].Value, CultureInfo.InvariantCulture);
                Assert.InRange(jogXs[i], 25.0, 38.0);
            }

            Assert.Equal(jogXs[0], jogXs[1], 6);
        }

        [Fact]
        public void DimBreakAuto_WithGroup12AndBlockOrigin_BreaksPlacedLineThroughPicturePlacing()
        {
            (GeoPoint3 Origin, GeoPoint3 Group12)[] cases =
            {
                (GeoPoint3.Origin, new GeoPoint3(-10000.0, -2000.0, 0.0)),
                (new GeoPoint3(1000.0, 500.0, 0.0), new GeoPoint3(-9000.0, -1500.0, 0.0)),
            };

            foreach (var c in cases)
            {
                DxfDatabase db = StandalonePlacedDimDrawingWithOrigin(c.Origin, c.Group12);
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(50.0, 0.0, 0.0), new GeoPoint3(50.0, 40.0, 0.0)));
                CadDocument doc = CadDocument.From(db, "break_auto.dxf");
                CadCommandSession session = Session(doc);
                DxfRotatedDimension dim = db.ModelSpace.OfType<DxfRotatedDimension>().Single();

                Run(session, "DIMBREAK", new[] { dim.Handle }, Enter);

                // The single horizontal dimension line at y=2020 in *D is cut into two segments about x=10050.
                List<DxfLine> horizontal = dim
                    .DimBlock.OfType<DxfLine>()
                    .Where(l =>
                        !l.IsErased
                        && Math.Abs(l.StartPoint.Y - 2020.0) < 1E-3
                        && Math.Abs(l.EndPoint.Y - 2020.0) < 1E-3
                    )
                    .ToList();
                Assert.Equal(2, horizontal.Count);
            }
        }

        [Fact]
        public void DimBreakManual_WithGroup12AndBlockOrigin_BreaksPlacedLineThroughPicturePlacing()
        {
            (GeoPoint3 Origin, GeoPoint3 Group12)[] cases =
            {
                (GeoPoint3.Origin, new GeoPoint3(-10000.0, -2000.0, 0.0)),
                (new GeoPoint3(1000.0, 500.0, 0.0), new GeoPoint3(-9000.0, -1500.0, 0.0)),
            };

            foreach (var c in cases)
            {
                DxfDatabase db = StandalonePlacedDimDrawingWithOrigin(c.Origin, c.Group12);
                CadDocument doc = CadDocument.From(db, "break_manual.dxf");
                CadCommandSession session = Session(doc);
                DxfRotatedDimension dim = db.ModelSpace.OfType<DxfRotatedDimension>().Single();

                Run(session, "DIMBREAK", new[] { dim.Handle }, "M", P(40, 20), P(60, 20));

                List<DxfLine> horizontal = dim
                    .DimBlock.OfType<DxfLine>()
                    .Where(l =>
                        !l.IsErased
                        && Math.Abs(l.StartPoint.Y - 2020.0) < 1E-3
                        && Math.Abs(l.EndPoint.Y - 2020.0) < 1E-3
                    )
                    .ToList();
                Assert.Equal(2, horizontal.Count);
            }
        }

        [Fact]
        public void ExplodeOfAnInsertHoldingAnOrdinaryDimension_RedrawsAtInsertedCoordinates_KeepsBlockPicture_AndUndoRestores()
        {
            var db = new DxfDatabase("AC1027");
            var picture = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(picture);
            picture.AppendEntity(new DxfLine(new GeoPoint3(-100.0, 20.0, 0.0), new GeoPoint3(0.0, 20.0, 0.0)));
            picture.AppendEntity(new DxfLine(new GeoPoint3(-100.0, 0.0, 0.0), new GeoPoint3(-100.0, 20.0, 0.0)));
            picture.AppendEntity(new DxfLine(new GeoPoint3(0.0, 0.0, 0.0), new GeoPoint3(0.0, 20.0, 0.0)));

            var holder = new DxfBlockTableRecord { Name = "ORD" };
            db.BlockTable.Add(holder);
            var blockDim = new DxfRotatedDimension(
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
            holder.AppendEntity(blockDim);

            var insert = new DxfBlockReference(new GeoPoint3(10000.0, 2000.0, 0.0), holder)
            {
                ScaleFactors = new GeoVector3(1.2, 1.2, 1.2),
            };
            db.ModelSpace.AppendEntity(insert);

            CadDocument doc = CadDocument.From(db, "explode_ordinary.dxf");
            CadCommandSession session = Session(doc);
            DisplayBox beforeBounds = doc.GetDisplay(doc.ModelSpace).Bounds;
            string blockPictureName = blockDim.DimBlock.Name;
            List<GeoPoint3> blockStartsBefore = blockDim.DimBlock.OfType<DxfLine>().Select(l => l.StartPoint).ToList();

            Run(session, "EXPLODE", new[] { insert.Handle }, Enter);

            DxfRotatedDimension exploded = db.ModelSpace.OfType<DxfRotatedDimension>().Single();
            Assert.NotEqual(blockPictureName, exploded.DimBlock.Name);
            Near(GeoPoint3.Origin, exploded.DimBlockPosition);
            Assert.Equal(120.0, exploded.Measurement, 6);

            // Exploded picture lies at inserted coordinates (9880..10000, 2000..2035), not at block coordinates (-100..0, 0..20).
            DisplayBox afterBounds = doc.GetDisplay(doc.ModelSpace).Bounds;
            Assert.InRange(afterBounds.MinX, 9875.0, 9885.0);
            Assert.InRange(afterBounds.MaxX, 9995.0, 10005.0);
            Assert.InRange(afterBounds.MinY, 1995.0, 2005.0);
            Assert.InRange(afterBounds.MaxY, 2020.0, 2035.0);

            // Block definition's own dimension keeps its original picture untouched.
            Assert.Equal(blockPictureName, blockDim.DimBlock.Name);
            List<GeoPoint3> blockStartsAfter = blockDim.DimBlock.OfType<DxfLine>().Select(l => l.StartPoint).ToList();
            Assert.Equal(blockStartsBefore.Count, blockStartsAfter.Count);
            for (int i = 0; i < blockStartsBefore.Count; i++)
            {
                Near(blockStartsBefore[i], blockStartsAfter[i]);
            }

            // Undo restores the INSERT and the original display bounds.
            Run(session, "U");
            Assert.DoesNotContain(doc.Database.ModelSpace.OfType<DxfDimension>(), d => !d.IsErased);
            Assert.Single(doc.Database.ModelSpace.OfType<DxfBlockReference>(), r => !r.IsErased);
            DisplayBox undoneBounds = doc.GetDisplay(doc.ModelSpace).Bounds;
            Assert.Equal(beforeBounds.MinX, undoneBounds.MinX, 6);
            Assert.Equal(beforeBounds.MaxX, undoneBounds.MaxX, 6);
            Assert.Equal(beforeBounds.MinY, undoneBounds.MinY, 6);
            Assert.Equal(beforeBounds.MaxY, undoneBounds.MaxY, 6);
        }

        [Fact]
        public void AssociativeMoveOfADimensionWithGroup12_MovesPictureOnceInsteadOfTwice()
        {
            CadDocument initial = Blank();
            CadCommandSession setup = Session(initial);
            Run(setup, "LINE", P(0, 0), P(100, 0), Enter);
            string lineHandle = Assert.Single(All<DxfLine>(initial.ModelSpace)).Handle;
            var snaps = new ObjectSnap(Tight) { Modes = CadSnapModes.Endpoint };
            Run(setup, "DIMLINEAR");
            foreach (GeoPoint2 pt in new[] { P(0.2, 0.2), P(99.8, 0.2) })
            {
                CadSnapResult hit = snaps.Snap(initial.GetPickIndex(initial.ModelSpace), pt, 2.0);
                Assert.NotEqual(CadSnapKind.None, hit.Kind);
                Assert.True(setup.Feed(hit, false));
            }
            Run(setup, P(50, 20));

            // Shift the *D picture by (+10000, +2000) and attach group 12 = (-10000, -2000, 0) so it draws at the same spot.
            DxfRotatedDimension created = Assert.Single(All<DxfRotatedDimension>(initial.ModelSpace));
            foreach (DxfEntity part in created.DimBlock)
            {
                part.TransformBy(GeoTransform3.Translation(new GeoVector3(10000.0, 2000.0, 0.0)));
            }
            string dxf = initial.Database.ToText();
            string marker = " 70\n32\n";
            int at = dxf.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(at >= 0);
            string patched =
                dxf.Substring(0, at) + " 12\n-10000\n 22\n-2000\n 32\n0\n 70\n32\n" + dxf.Substring(at + marker.Length);

            DxfDatabase reopenedDb = DxfDatabase.Parse(patched);
            CadDocument doc = CadDocument.From(reopenedDb, "assoc_dim12.dxf");
            CadCommandSession session = Session(doc);
            DxfRotatedDimension dim = reopenedDb.ModelSpace.OfType<DxfRotatedDimension>().Single();
            GeoPoint3 lineStartBefore = dim.DimBlock.OfType<DxfLine>().First().StartPoint;

            doc.Selection.Set(new[] { lineHandle });
            Run(session, "MOVE", P(0, 0), P(50, 30));

            // Group 12 absorbed the (50, 30) translation; the *D entities must NOT also be translated.
            Near(new GeoPoint3(-9950.0, -1970.0, 0.0), dim.DimBlockPosition);
            Near(lineStartBefore, dim.DimBlock.OfType<DxfLine>().First().StartPoint);

            DisplayBox bounds = doc.GetDisplay(doc.ModelSpace).Bounds;
            Assert.InRange(bounds.MinX, 45.0, 55.0);
            Assert.InRange(bounds.MaxX, 145.0, 155.0);
            Assert.InRange(bounds.MinY, 25.0, 35.0);
            Assert.InRange(bounds.MaxY, 45.0, 60.0);
        }

        [Fact]
        public void ATiltedElevatedDimension_DrawsThroughItsNormalInTheDisplayList()
        {
            // Measured in AutoCAD 2021 (NATIVE 2C): normal (0, 0.6, 0.8), elevation 50, *D line (0, 0, 0) -> (-100, -20.18, 0).
            // Drawn in world XY from (0, 30) to (100, 46.144), not flat at (-100, -20.18) to (0, 0).
            var db = new DxfDatabase("AC1027");
            var picture = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(picture);
            picture.AppendEntity(new DxfLine(new GeoPoint3(0.0, 0.0, 0.0), new GeoPoint3(-100.0, -20.18, 0.0)));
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
                dxf.Substring(0, at)
                + " 11\n-50\n 21\n-20\n 31\n50\n 70\n32\n210\n0\n220\n0.6\n230\n0.8\n"
                + dxf.Substring(at + marker.Length);

            CadDocument doc = CadDocument.From(DxfDatabase.Parse(patched), "tilted.dxf");
            DisplayBox bounds = doc.GetDisplay(doc.ModelSpace).Bounds;
            Assert.InRange(bounds.MinX, -0.01, 0.01);
            Assert.InRange(bounds.MaxX, 99.99, 100.01);
            Assert.InRange(bounds.MinY, 29.99, 30.01);
            Assert.InRange(bounds.MaxY, 46.13, 46.16);
        }
    }
}
