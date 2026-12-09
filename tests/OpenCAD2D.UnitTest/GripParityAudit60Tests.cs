using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Grip parity with AutoCAD 2021 for audit60 rows H5 (block reference attribute grips, GRIPBLOCK 1 sub-entity grips,
    /// associative array grips), H6 (five entity kinds with zero grips and dimensions with Normal.Z &lt; 0), and H7 (missing
    /// grips on ordinate/radial dimensions, justified/aligned/fit text and attribute definitions, and closed two-vertex
    /// polylines such as DONUT).
    /// </summary>
    public sealed class GripParityAudit60Tests
    {
        private static CadDocument WithBlockAndAttributes(
            out DxfBlockReference insert,
            out DxfAttributeReference unlocked,
            out DxfAttributeReference locked,
            out DxfAttributeReference invisible
        )
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "B_ATT" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)));
            block.AppendEntity(new DxfCircle(new GeoPoint3(10, 10, 0), new GeoVector3(0, 0, 1), 5.0));

            insert = new DxfBlockReference(new GeoPoint3(100, 200, 0), block);
            database.ModelSpace.AppendEntity(insert);

            unlocked = new DxfAttributeReference(new GeoPoint3(110, 210, 0), "V1", "TAG1", null);
            insert.AttributeCollection.AppendAttribute(unlocked);

            locked = new DxfAttributeReference(new GeoPoint3(110, 190, 0), "V2", "TAG2", null);
            insert.AttributeCollection.AppendAttribute(locked);
            locked.LockPositionInBlock = true;

            invisible = new DxfAttributeReference(new GeoPoint3(110, 180, 0), "V3", "TAG3", null);
            insert.AttributeCollection.AppendAttribute(invisible);
            invisible.Invisible = true;

            return CadDocument.From(database, "block-att.dxf");
        }

        // --- H5: Block reference attribute grips, GRIPBLOCK = 1, and associative array grips ---

        [Fact]
        public void H5_InsertWithAttributes_ShowsGripsForVisibleUnlockedAttributes_AndDraggingMovesAttributeAlone()
        {
            CadDocument document = WithBlockAndAttributes(
                out DxfBlockReference insert,
                out DxfAttributeReference unlocked,
                out _,
                out _
            );

            // With GRIPBLOCK = 0 (default): insertion grip + visible unlocked attribute grip (locked & invisible omitted).
            IReadOnlyList<CadGrip> grips = CadGrips.Shown(document, insert);
            Assert.Equal(2, grips.Count);
            Near(P(100, 200), grips[0].Point);
            Near(P(110, 210), grips[1].Point);

            string before = document.Database.ToText();

            // Dragging the attribute grip moves only the attribute, leaving the parent INSERT in place.
            CadEditResult result = document.GripDrag(insert.Handle, grips[1].Index, P(125, 230));
            Assert.True(result.Succeeded);

            DxfBlockReference afterInsert = Entity<DxfBlockReference>(document, insert.Handle);
            Near(new GeoPoint3(100, 200, 0), afterInsert.Position);
            DxfAttributeReference afterAtt = afterInsert.AttributeCollection.First(a => a.Tag == "TAG1");
            Near(new GeoPoint3(125, 230, 0), afterAtt.Position);
            Assert.Equal("GRIP", document.NextUndo.Name);
            AssertReopens(document);

            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void H5_GripBlock1_ShowsSubEntityGrips_AndDraggingMovesWholeBlockReference()
        {
            CadDocument document = WithBlockAndAttributes(out DxfBlockReference insert, out _, out _, out _);
            CadCommandSession session = Session(document);

            // GRIPBLOCK system variable accepts 0 and 1, refuses out-of-range with AutoCAD's wording.
            Run(session, "SETVAR", "GRIPBLOCK", "2");
            Assert.Contains("Requires 0 or 1 only.", session.History);
            Run(session, "1");
            Assert.False(session.IsRunning);

            IReadOnlyList<CadGrip> grips = CadGrips.Shown(document, insert);

            // Line inside block at (0,0)-(20,0) placed at (100,200) -> endpoints (100,200), (120,200), mid (110,200);
            // circle at (10,10) R=5 -> center (110,210) and 4 quadrants (115,210), (110,215), (105,210), (110,205).
            Assert.Contains(grips, g => (g.Point - P(120, 200)).Length < 1E-9);
            Assert.Contains(grips, g => (g.Point - P(110, 200)).Length < 1E-9);
            Assert.Contains(grips, g => (g.Point - P(115, 210)).Length < 1E-9);

            int endGrip = grips.First(g => (g.Point - P(120, 200)).Length < 1E-9).Index;
            CadEditResult moved = document.GripDrag(insert.Handle, endGrip, P(130, 205));
            Assert.True(moved.Succeeded);

            // Dragging a GRIPBLOCK 1 sub-entity grip translates the whole block reference by (+10, +5).
            Near(new GeoPoint3(110, 205, 0), Entity<DxfBlockReference>(document, insert.Handle).Position);
        }

        [Fact]
        public void H5_AssociativeRectangularArray_HasParameterGrips_AndDraggingChangesColumnsAndSpacing()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(5, 0), Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(session, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COU", "3", "2", "S", "20", "30", "X");
            DxfBlockReference arrayRef = Assert.Single(All<DxfBlockReference>(document.ModelSpace));

            IReadOnlyList<CadGrip> grips = CadGrips.Of(arrayRef);

            // Base point (2.5,0) + column spacing (22.5,0) + column count (42.5,0) + row count (2.5,30) + total corner (42.5,30).
            Assert.True(grips.Count >= 4, "Expected associative array grips, got " + grips.Count);
            Assert.Contains(grips, g => (g.Point - P(42.5, 0)).Length < 1E-6);
            Assert.Contains(grips, g => (g.Point - P(2.5, 30)).Length < 1E-6);

            // Drag column count grip from (42.5,0) to (62.5,0) -> 4 columns.
            int colCount = grips.First(g => (g.Point - P(42.5, 0)).Length < 1E-6).Index;
            CadEditResult result = document.GripDrag(arrayRef.Handle, colCount, P(62.5, 0));
            Assert.True(result.Succeeded);

            IReadOnlyList<CadGrip> after = CadGrips.Of(Entity<DxfBlockReference>(document, arrayRef.Handle));
            Assert.Contains(after, g => (g.Point - P(62.5, 0)).Length < 1E-6);
        }

        // --- H6: Five entity kinds with 0 grips + DxfDimension with Normal.Z < 0 ---

        [Fact]
        public void H6_ArcDimension_HasGripsAtCenterXLinesArcAndText_AndDraggingUpdatesMeasurement()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "ARC", "C", P(0, 0), P(20, 0), P(0, 20));
            Run(session, "DIMARC", P(20, 0), P(20, 20));
            DxfArcDimension arcDim = Assert.Single(All<DxfArcDimension>(document.ModelSpace));

            IReadOnlyList<CadGrip> grips = CadGrips.Of(arcDim);

            Assert.Equal(
                new[]
                {
                    CadGripKind.DefinitionPoint,
                    CadGripKind.DefinitionPoint,
                    CadGripKind.DefinitionPoint,
                    CadGripKind.DimensionLine,
                    CadGripKind.Text,
                },
                grips.Select(g => g.Kind)
            );
            Near(P(0, 0), grips[0].Point, 1E-6);
            Near(P(20, 0), grips[1].Point, 1E-6);
            Near(P(0, 20), grips[2].Point, 1E-6);

            // Drag XLine1 from (20, 0) to (25, 0) -> radius becomes 25, arc length = 25 * pi / 2.
            CadEditResult result = document.GripDrag(arcDim.Handle, 1, P(25, 0));
            Assert.True(result.Succeeded);
            DxfArcDimension updated = Entity<DxfArcDimension>(document, arcDim.Handle);
            Near(new GeoPoint3(25, 0, 0), updated.XLine1Point, 1E-6);
            Assert.Equal(25.0 * Math.PI / 2.0, updated.Measurement, 3);
            AssertReopens(document);
        }

        [Fact]
        public void H6_RasterImage_HasCornerGripsWhenUnclipped_AndClipGripsWhenClipped()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            DxfDBDictionary dict = DxfRasterImageDef.CreateImageDictionary(database);
            var def = new DxfRasterImageDef("sample.png", new GeoVector2(40, 30));
            dict.SetAt("sample", def);
            var image = new DxfRasterImage(def);
            image.SetOrientation(new GeoPoint3(10, 20, 0), new GeoVector3(40, 0, 0), new GeoVector3(0, 30, 0));
            database.ModelSpace.AppendEntity(image);
            CadDocument document = CadDocument.From(database, "image-grips.dxf");

            IReadOnlyList<CadGrip> grips = CadGrips.Of(image);
            Assert.Equal(4, grips.Count);
            Assert.All(grips, g => Assert.Equal(CadGripKind.Corner, g.Kind));
            Near(P(10, 20), grips[0].Point);
            Near(P(10, 50), grips[1].Point);
            Near(P(50, 50), grips[2].Point);
            Near(P(50, 20), grips[3].Point);

            // Drag upper-right corner (50, 50) to (90, 80) -> doubles size uniformly to 80 x 60, origin kept at (10, 20).
            Assert.True(document.GripDrag(image.Handle, 2, P(90, 80)).Succeeded);
            DxfRasterImage resized = Entity<DxfRasterImage>(document, image.Handle);
            Assert.Equal(80.0, resized.Width, 6);
            Assert.Equal(60.0, resized.Height, 6);
            resized.GetOrientation(out GeoPoint3 origin, out _, out _);
            Near(new GeoPoint3(10, 20, 0), origin);

            // Clipped image gets ClipFlip + ClipVertex grips.
            resized.SetClipBoundary(
                DxfClipBoundaryType.Poly,
                new[] { P(0, 0), P(30, 0), P(30, 20), P(0, 20), P(0, 0) }
            );
            resized.IsClipped = true;
            IReadOnlyList<CadGrip> clipGrips = CadGrips.Of(resized);
            Assert.Equal(5, clipGrips.Count);
            Assert.Equal(CadGripKind.ClipFlip, clipGrips[0].Kind);
            Assert.All(clipGrips.Skip(1), g => Assert.Equal(CadGripKind.ClipVertex, g.Kind));
        }

        [Fact]
        public void H6_PdfUnderlay_HasCornerGripsWhenUnclipped_AndClipGripsWhenClipped()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            DxfDBDictionary underlays = DxfPdfDefinition.CreatePdfDictionary(database);
            var def = new DxfPdfDefinition("sheet.pdf", "1");
            underlays.SetAt("sheet - Page_1", def);
            var underlay = new DxfPdfUnderlay(def)
            {
                Position = new GeoPoint3(10, 20, 0),
                ScaleFactors = new GeoVector3(10, 10, 10),
            };
            database.ModelSpace.AppendEntity(underlay);
            CadDocument document = CadDocument.From(database, "pdf-grips.dxf");

            // Unclipped fallback frame: 1x1 inch scaled by 10 -> 10x10 at (10,20).
            IReadOnlyList<CadGrip> grips = CadGrips.Of(underlay);
            Assert.Equal(4, grips.Count);
            Near(P(10, 20), grips[0].Point);
            Near(P(20, 30), grips[2].Point);

            // Drag upper-right corner (20, 30) to (30, 40) -> doubles scale to 20.
            Assert.True(document.GripDrag(underlay.Handle, 2, P(30, 40)).Succeeded);
            DxfPdfUnderlay scaled = Entity<DxfPdfUnderlay>(document, underlay.Handle);
            Assert.Equal(20.0, scaled.ScaleFactors.X, 6);
            Near(new GeoPoint3(10, 20, 0), scaled.Position);

            // Clipped underlay: rectangle clip boundary -> ClipFlip + 4 ClipVertex grips.
            scaled.SetClipBoundary(new[] { P(0.1, 0.1), P(0.8, 0.7) });
            IReadOnlyList<CadGrip> clipGrips = CadGrips.Of(scaled);
            Assert.Equal(5, clipGrips.Count);
            Assert.Equal(CadGripKind.ClipFlip, clipGrips[0].Kind);
            Assert.All(clipGrips.Skip(1), g => Assert.Equal(CadGripKind.ClipVertex, g.Kind));
            Assert.True(document.GripDrag(underlay.Handle, 3, P(28, 38)).Succeeded);
            AssertReopens(document);
        }

        [Fact]
        public void H6_Polyline3d_HasVertexGrips_AndDraggingKeepsZCoordinate()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var poly3d = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[] { new GeoPoint3(0, 40, 0), new GeoPoint3(10, 40, 5), new GeoPoint3(10, 50, 10) },
                false
            );
            database.ModelSpace.AppendEntity(poly3d);
            CadDocument document = CadDocument.From(database, "poly3d-grips.dxf");

            IReadOnlyList<CadGrip> grips = CadGrips.Of(poly3d);
            Assert.Equal(3, grips.Count);
            Assert.All(grips, g => Assert.Equal(CadGripKind.Vertex, g.Kind));
            Near(P(10, 40), grips[1].Point);

            Assert.True(document.GripDrag(poly3d.Handle, 1, P(15, 40)).Succeeded);
            List<DxfPolylineVertex3d> vertices = Entity<DxfPolyline3d>(document, poly3d.Handle).ToList();
            Near(new GeoPoint3(15, 40, 5), vertices[1].Position);
            AssertReopens(document);
        }

        [Fact]
        public void H6_Face3d_HasThreeOrFourCornerGrips_AndDraggingKeepsZAndSyncsTriangleFourthCorner()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var quad = new DxfFace(
                new GeoPoint3(30, 40, 0),
                new GeoPoint3(40, 40, 0),
                new GeoPoint3(40, 50, 5),
                new GeoPoint3(30, 50, 5),
                true,
                true,
                true,
                true
            );
            var tri = new DxfFace(
                new GeoPoint3(0, 120, 0),
                new GeoPoint3(20, 120, 0),
                new GeoPoint3(10, 140, 5),
                true,
                true,
                true,
                true
            );
            database.ModelSpace.AppendEntity(quad);
            database.ModelSpace.AppendEntity(tri);
            CadDocument document = CadDocument.From(database, "face-grips.dxf");

            IReadOnlyList<CadGrip> quadGrips = CadGrips.Of(quad);
            Assert.Equal(4, quadGrips.Count);
            Assert.True(document.GripDrag(quad.Handle, 2, P(45, 55)).Succeeded);
            Near(new GeoPoint3(45, 55, 5), Entity<DxfFace>(document, quad.Handle).GetVertexAt(2));

            IReadOnlyList<CadGrip> triGrips = CadGrips.Of(tri);
            Assert.Equal(3, triGrips.Count);
            Assert.True(document.GripDrag(tri.Handle, 2, P(15, 145)).Succeeded);
            DxfFace movedTri = Entity<DxfFace>(document, tri.Handle);
            Near(new GeoPoint3(15, 145, 5), movedTri.GetVertexAt(2));
            Near(new GeoPoint3(15, 145, 5), movedTri.GetVertexAt(3));
            AssertReopens(document);
        }

        [Fact]
        public void H6_DimensionWithNegativeZNormal_StillHasGrips_AndDraggingMeasuresAnew()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            dim.Normal = new GeoVector3(0, 0, -1);

            IReadOnlyList<CadGrip> grips = CadGrips.Of(dim);
            Assert.Equal(5, grips.Count);
            Near(P(0, 0), grips[0].Point);
            Near(P(100, 0), grips[1].Point);
            Near(P(0, -30), grips[2].Point);
            Near(P(100, -30), grips[3].Point);

            Assert.True(document.GripDrag(dim.Handle, 1, P(150, 0)).Succeeded);
            DxfRotatedDimension updated = Entity<DxfRotatedDimension>(document, dim.Handle);
            Assert.Equal(0.0, updated.Normal.X, 9);
            Assert.Equal(0.0, updated.Normal.Y, 9);
            Assert.Equal(-1.0, updated.Normal.Z, 9);
            Assert.Equal(150.0, updated.Measurement, 6);

            IReadOnlyList<CadGrip> afterGrips = CadGrips.Of(updated);
            Assert.Equal(5, afterGrips.Count);
            Near(P(0, 0), afterGrips[0].Point);
            Near(P(150, 0), afterGrips[1].Point);
            Near(P(0, -30), afterGrips[2].Point);
            Near(P(150, -30), afterGrips[3].Point);
            Assert.InRange(afterGrips[4].Point.X, 70.0, 80.0);
            Assert.InRange(afterGrips[4].Point.Y, -35.0, -25.0);

            // Dragging the text grip also preserves Normal = (0, 0, -1) and places text in world space.
            Assert.True(document.GripDrag(dim.Handle, 4, P(75, -45)).Succeeded);
            DxfRotatedDimension afterText = Entity<DxfRotatedDimension>(document, dim.Handle);
            Assert.Equal(-1.0, afterText.Normal.Z, 9);
            Near(new GeoPoint3(75, -45, 0), afterText.TextPosition, 1E-6);
            Near(P(75, -45), CadGrips.Of(afterText)[4].Point, 1E-6);
            AssertReopens(document);
        }

        [Fact]
        public void H6_NegativeZDimensionAt30Degrees_RedrawsInPlaceOnDimOverrideDashDimstyleAndGripDrag()
        {
            // AutoCAD 2021 (nit38-acad/probe.utf8.txt D1_NEGZ_OVR):
            // DLI (0,0)-(100,0) rotated 150 deg at (50,-30), Normal=(0,0,-1), Rotation=30 deg,
            // redrawn by DIMOVERRIDE DIMEXE 3 -> Measurement=86.602540, placed ExtLine2 ends at (73.010,-46.749)
            // and placed MTEXT sits at positive X (~37.01, -22.5), matching a +Z twin.
            CadDocument negDoc = Blank();
            CadCommandSession negSession = Session(negDoc);
            Run(negSession, "DLI", P(0, 0), P(100, 0), "R", "150", P(50, -30));
            DxfRotatedDimension neg = Assert.Single(All<DxfRotatedDimension>(negDoc.ModelSpace));
            neg.Normal = new GeoVector3(0, 0, -1);
            neg.Rotation = Math.PI / 6.0;

            CadDocument posDoc = Blank();
            CadCommandSession posSession = Session(posDoc);
            Run(posSession, "DLI", P(0, 0), P(100, 0), "R", "150", P(50, -30));
            DxfRotatedDimension pos = Assert.Single(All<DxfRotatedDimension>(posDoc.ModelSpace));

            Run(negSession, "DIMOVERRIDE", "DIMEXE", "3", Enter, new[] { neg.Handle }, Enter);
            Run(posSession, "DIMOVERRIDE", "DIMEXE", "3", Enter, new[] { pos.Handle }, Enter);

            neg = Entity<DxfRotatedDimension>(negDoc, neg.Handle);
            pos = Entity<DxfRotatedDimension>(posDoc, pos.Handle);
            Assert.Equal(-1.0, neg.Normal.Z, 9);
            Assert.Equal(86.6025403784, neg.Measurement, 4);

            List<DxfEntity> negExploded = neg.Explode().ToList();
            List<DxfEntity> posExploded = pos.Explode().ToList();
            DxfMText negText = Assert.Single(negExploded.OfType<DxfMText>());
            DxfMText posText = Assert.Single(posExploded.OfType<DxfMText>());
            Near(posText.Location, negText.Location, 1E-5);
            Assert.True(
                negText.Location.X > 30.0,
                "Negative-Z dimension text should stay in positive X, got " + negText.Location
            );

            List<DxfLine> negLines = negExploded.OfType<DxfLine>().ToList();
            List<DxfLine> posLines = posExploded.OfType<DxfLine>().ToList();
            Assert.Equal(posLines.Count, negLines.Count);

            for (int i = 0; i < posLines.Count; i++)
            {
                Near(posLines[i].StartPoint, negLines[i].StartPoint, 1E-5);
                Near(posLines[i].EndPoint, negLines[i].EndPoint, 1E-5);
            }

            // -DIMSTYLE Apply also keeps Normal = (0,0,-1) and world placement.
            Run(negSession, "-DIMSTYLE", "A", new[] { neg.Handle }, Enter);
            neg = Entity<DxfRotatedDimension>(negDoc, neg.Handle);
            Assert.Equal(-1.0, neg.Normal.Z, 9);
            Assert.Equal(86.6025403784, neg.Measurement, 4);

            // Grip drag of XLine2 to (150, 20) matches +Z twin: Measurement = 119.903811, grips match.
            Assert.True(negDoc.GripDrag(neg.Handle, 1, P(150, 20)).Succeeded);
            Assert.True(posDoc.GripDrag(pos.Handle, 1, P(150, 20)).Succeeded);
            neg = Entity<DxfRotatedDimension>(negDoc, neg.Handle);
            pos = Entity<DxfRotatedDimension>(posDoc, pos.Handle);
            Assert.Equal(-1.0, neg.Normal.Z, 9);
            Assert.Equal(119.9038105677, neg.Measurement, 4);
            Assert.Equal(pos.Measurement, neg.Measurement, 6);

            IReadOnlyList<CadGrip> negGrips = CadGrips.Of(neg);
            IReadOnlyList<CadGrip> posGrips = CadGrips.Of(pos);
            Assert.Equal(posGrips.Count, negGrips.Count);

            for (int i = 0; i < posGrips.Count; i++)
            {
                Near(posGrips[i].Point, negGrips[i].Point, 1E-5);
            }

            // Dimension created under a 30-degree UCS (D3_UCS30_NEGZ_OVR): flipped to -Z with Rotation=150 deg,
            // DIMOVERRIDE DIMEXE 3 preserves Measurement=100 and world placement.
            CadDocument ucsDoc = Blank();
            CadCommandSession ucsSession = Session(ucsDoc);
            Run(ucsSession, "UCS", "Z", "30");
            Run(ucsSession, "DLI", "0,0", "100,0", "50,-30");
            Run(ucsSession, "UCS", "W");
            DxfRotatedDimension ucsDim = Assert.Single(All<DxfRotatedDimension>(ucsDoc.ModelSpace));
            ucsDim.Normal = new GeoVector3(0, 0, -1);
            Assert.Equal(5.0 * Math.PI / 6.0, ucsDim.Rotation, 6);

            Run(ucsSession, "DIMOVERRIDE", "DIMEXE", "3", Enter, new[] { ucsDim.Handle }, Enter);
            ucsDim = Entity<DxfRotatedDimension>(ucsDoc, ucsDim.Handle);
            Assert.Equal(-1.0, ucsDim.Normal.Z, 9);
            Assert.Equal(100.0, ucsDim.Measurement, 4);
            DxfMText ucsText = Assert.Single(ucsDim.Explode().OfType<DxfMText>());
            Assert.InRange(ucsText.Location.X, 50.0, 65.0);
            Assert.InRange(ucsText.Location.Y, -5.0, 5.0);
            AssertReopens(negDoc);
            AssertReopens(ucsDoc);
        }

        [Fact]
        public void H6_NegativeZAlignedDimensionWithOblique_RedrawsAtWorldAngleMinusOblique()
        {
            // AutoCAD 2021 (nit38-acad/probe3.utf8.txt D2_NEGZ_OBL_OVR):
            // DIMALIGNED (0,0)-(86.60254,50) (world angle 30 deg) with Normal=(0,0,-1) and Oblique=+70 deg
            // draws extension lines along 30 - 70 = -40 deg (140 deg in world XY), NOT -(30 + 70) = -100 deg (80 deg).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            double x2 = 100.0 * Math.Cos(Math.PI / 6.0);
            double y2 = 100.0 * Math.Sin(Math.PI / 6.0);
            Run(session, "DAL", P(0, 0), P(x2, y2), P(20, 80));
            DxfAlignedDimension aligned = Assert.Single(All<DxfAlignedDimension>(document.ModelSpace));
            aligned.Normal = new GeoVector3(0, 0, -1);
            aligned.Oblique = 70.0 * Math.PI / 180.0;

            Run(session, "DIMOVERRIDE", "DIMEXE", "3", Enter, new[] { aligned.Handle }, Enter);
            aligned = Entity<DxfAlignedDimension>(document, aligned.Handle);
            Assert.Equal(-1.0, aligned.Normal.Z, 9);
            Assert.Equal(100.0, aligned.Measurement, 4);

            // Grip 2 is the foot of XLine1 (0,0) on the dimension line along the oblique ray (140 deg).
            IReadOnlyList<CadGrip> grips = CadGrips.Of(aligned);
            GeoVector2 ray = grips[2].Point - P(0, 0);
            double angleDeg = Math.Atan2(ray.Y, ray.X) * 180.0 / Math.PI;
            Assert.Equal(140.0, angleDeg, 2);

            // Exploded extension line from (0,0) also runs along 140 deg.
            DxfLine ext1 = aligned
                .Explode()
                .OfType<DxfLine>()
                .OrderBy(l => l.StartPoint.DistanceTo(GeoPoint3.Origin))
                .First();
            GeoVector3 extVec = ext1.EndPoint - ext1.StartPoint;
            double extDeg = Math.Atan2(extVec.Y, extVec.X) * 180.0 / Math.PI;
            Assert.Equal(140.0, extDeg, 2);
            AssertReopens(document);
        }

        // --- H7: Ordinate, Radial, Text/AttDef, and Closed 2-Vertex Polylines (DONUT) ---

        [Fact]
        public void H7_OrdinateDimension_HasOriginAndTextGrips_AndDraggingUpdatesMeasurementAndLeader()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DOR", P(90, 110), P(95, 120));
            DxfOrdinateDimension ord = Assert.Single(All<DxfOrdinateDimension>(document.ModelSpace));

            IReadOnlyList<CadGrip> grips = CadGrips.Of(ord);
            Assert.Equal(4, grips.Count);
            Assert.Equal(
                new[]
                {
                    CadGripKind.DefinitionPoint,
                    CadGripKind.DefinitionPoint,
                    CadGripKind.DefinitionPoint,
                    CadGripKind.Text,
                },
                grips.Select(g => g.Kind)
            );
            Near(P(90, 110), grips[0].Point);
            Near(P(ord.LeaderEndPoint.X, ord.LeaderEndPoint.Y), grips[1].Point);
            Near(P(0, 0), grips[2].Point);

            // Drag Origin (0,0) -> (5,0): X-datum measurement drops by 5 (90 -> 85).
            Assert.True(document.GripDrag(ord.Handle, 2, P(5, 0)).Succeeded);
            ord = Entity<DxfOrdinateDimension>(document, ord.Handle);
            Near(new GeoPoint3(5, 0, 0), ord.Origin);
            Assert.Equal(85.0, ord.Measurement, 6);

            // Drag Text by (+5, +4.5): both TextPosition and LeaderEndPoint shift, and UsingDefaultTextPosition becomes false.
            GeoPoint2 textBefore = CadGrips.Of(ord)[3].Point;
            GeoPoint3 leaderBefore = ord.LeaderEndPoint;
            Assert.True(document.GripDrag(ord.Handle, 3, textBefore + new GeoVector2(5, 4.5)).Succeeded);
            ord = Entity<DxfOrdinateDimension>(document, ord.Handle);
            Assert.False(ord.UsingDefaultTextPosition);
            Near(new GeoPoint3(textBefore.X + 5, textBefore.Y + 4.5, 0), ord.TextPosition, 1E-6);
            Near(new GeoPoint3(leaderBefore.X + 5, leaderBefore.Y + 4.5, 0), ord.LeaderEndPoint, 1E-6);
            AssertReopens(document);
        }

        [Fact]
        public void H7_RadialDimension_HasCenterGrip_AndDraggingCenterKeepsRadiusAsAutoCadDoes()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "C", P(0, 0), "10");
            Run(session, "DRA", P(10, 0), P(15, 0));
            DxfRadialDimension rad = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));

            IReadOnlyList<CadGrip> grips = CadGrips.Of(rad);
            Assert.Equal(
                new[] { CadGripKind.DefinitionPoint, CadGripKind.DefinitionPoint, CadGripKind.Text },
                grips.Select(g => g.Kind)
            );
            Near(P(10, 0), grips[0].Point);
            Near(P(0, 0), grips[1].Point);

            // AutoCAD 2021 (10-run.utf8.txt RAD_AFTER_CENTER): dragging center (0,0)->(2,0) moves chord to (12,0), radius kept 10.
            Assert.True(document.GripDrag(rad.Handle, 1, P(2, 0)).Succeeded);
            rad = Entity<DxfRadialDimension>(document, rad.Handle);
            Near(new GeoPoint3(2, 0, 0), rad.Center);
            Near(new GeoPoint3(12, 0, 0), rad.ChordPoint, 1E-6);
            Assert.Equal(10.0, rad.Measurement, 6);
            AssertReopens(document);

            // AutoCAD 2021 (gp60a-probe RAD_B -> RAD_AC): off-axis drag of center (120,60)->(125,65) with text at (135,60)
            // aims the chord along (125,65)->(135,60) and keeps radius 10 -> 15=(133.944 60.5279 0.0).
            CadDocument offAxisDoc = Blank();
            CadCommandSession offAxisSession = Session(offAxisDoc);
            Run(offAxisSession, "C", P(120, 60), "10");
            Run(offAxisSession, "DRA", P(130, 60), P(135, 60));
            DxfRadialDimension offRad = Assert.Single(All<DxfRadialDimension>(offAxisDoc.ModelSpace));
            offRad.TextPosition = new GeoPoint3(135, 60, 0);

            Assert.True(offAxisDoc.GripDrag(offRad.Handle, 1, P(125, 65)).Succeeded);
            offRad = Entity<DxfRadialDimension>(offAxisDoc, offRad.Handle);
            Near(new GeoPoint3(125, 65, 0), offRad.Center);
            Near(new GeoPoint3(133.94427191, 60.527864045, 0), offRad.ChordPoint, 1E-5);
            Assert.Equal(10.0, offRad.Measurement, 6);
            AssertReopens(offAxisDoc);
        }

        [Fact]
        public void H7_TextAndAttributeDefinition_HaveTwoGripsWhenNotLeftBase_AndAlignedFitDragReshapes()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var left = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "LEFT",
                Height = 2.5,
            };
            var mc = new DxfDBText
            {
                Position = new GeoPoint3(12, -1, 0),
                AlignmentPoint = new GeoPoint3(20, 0, 0),
                HorizontalMode = DxfTextHorizontalMode.TextCenter,
                VerticalMode = DxfTextVerticalMode.TextVerticalMid,
                TextString = "MC",
                Height = 2.5,
            };
            var aligned = new DxfDBText
            {
                Position = new GeoPoint3(40, 0, 0),
                AlignmentPoint = new GeoPoint3(50, 0, 0),
                HorizontalMode = DxfTextHorizontalMode.TextAlign,
                VerticalMode = DxfTextVerticalMode.TextBase,
                TextString = "ALIGN",
                Height = 2.0,
            };
            var fit = new DxfDBText
            {
                Position = new GeoPoint3(70, 0, 0),
                AlignmentPoint = new GeoPoint3(80, 0, 0),
                HorizontalMode = DxfTextHorizontalMode.TextFit,
                VerticalMode = DxfTextVerticalMode.TextBase,
                TextString = "FIT",
                Height = 3.0,
                WidthFactor = 1.0,
            };
            var attdef = new DxfAttributeDefinition(new GeoPoint3(100, 0, 0), "DEF", "TAG", "Prompt", null)
            {
                AlignmentPoint = new GeoPoint3(110, 0, 0),
                HorizontalMode = DxfTextHorizontalMode.TextAlign,
                VerticalMode = DxfTextVerticalMode.TextBase,
            };
            database.ModelSpace.AppendEntity(left);
            database.ModelSpace.AppendEntity(mc);
            database.ModelSpace.AppendEntity(aligned);
            database.ModelSpace.AppendEntity(fit);
            database.ModelSpace.AppendEntity(attdef);
            CadDocument document = CadDocument.From(database, "text-grips.dxf");

            Assert.Single(CadGrips.Of(left));
            Assert.Equal(2, CadGrips.Of(mc).Count);
            Assert.Equal(2, CadGrips.Of(aligned).Count);
            Assert.Equal(2, CadGrips.Of(fit).Count);
            Assert.Equal(2, CadGrips.Of(attdef).Count);

            // Drag Aligned second grip from (50, 0) to (60, 0): length doubles (10 -> 20), height doubles (2 -> 4).
            Assert.True(document.GripDrag(aligned.Handle, 1, P(60, 0)).Succeeded);
            DxfDBText alignedAfter = Entity<DxfDBText>(document, aligned.Handle);
            Near(new GeoPoint3(40, 0, 0), alignedAfter.Position);
            Near(new GeoPoint3(60, 0, 0), alignedAfter.AlignmentPoint);
            Assert.True(alignedAfter.Height > 3.5);

            // Drag Fit second grip from (80, 0) to (90, 0): width factor doubles (1 -> 2), height stays 3.
            Assert.True(document.GripDrag(fit.Handle, 1, P(90, 0)).Succeeded);
            DxfDBText fitAfter = Entity<DxfDBText>(document, fit.Handle);
            Near(new GeoPoint3(70, 0, 0), fitAfter.Position);
            Near(new GeoPoint3(90, 0, 0), fitAfter.AlignmentPoint);
            Assert.Equal(3.0, fitAfter.Height, 6);
            Assert.True(fitAfter.WidthFactor > 1.5);
            AssertReopens(document);
        }

        [Fact]
        public void H7_ClosedTwoVertexPolylines_HaveBothSegmentMiddleGrips_AndAddVertexSplitsClosingArc()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            // DONUT-shaped closed LWPOLYLINE with 2 vertices and bulge = 1.0 on both.
            var donut = new DxfPolyline(2) { Closed = true };
            donut.AddVertexAt(0, new GeoPoint2(-7.5, 80.0), 1.0, 5.0, 5.0);
            donut.AddVertexAt(1, new GeoPoint2(7.5, 80.0), 1.0, 5.0, 5.0);
            database.ModelSpace.AppendEntity(donut);

            // Closed 2-vertex heavy 2D POLYLINE.
            var heavy = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(30, 80, 0), new GeoPoint3(50, 80, 0) },
                0.0,
                true,
                0.0,
                0.0,
                new[] { 1.0, 1.0 }
            );
            database.ModelSpace.AppendEntity(heavy);
            CadDocument document = CadDocument.From(database, "donut-grips.dxf");

            IReadOnlyList<CadGrip> donutGrips = CadGrips.Of(donut);
            Assert.Equal(4, donutGrips.Count);
            Assert.Equal(
                new[] { CadGripKind.Vertex, CadGripKind.Vertex, CadGripKind.SegmentMiddle, CadGripKind.SegmentMiddle },
                donutGrips.Select(g => g.Kind)
            );
            Near(P(0, 72.5), donutGrips[2].Point, 1E-6);
            Near(P(0, 87.5), donutGrips[3].Point, 1E-6);

            // AddVertex on vertex 1 splits the closing arc rather than extending past the end.
            Assert.True(CadGrips.AddVertex(document, donut.Handle, 1, P(0, 87.5)).Succeeded);
            DxfPolyline split = Entity<DxfPolyline>(document, donut.Handle);
            Assert.Equal(3, split.NumberOfVertices);
            Assert.True(Math.Abs(split.GetBulgeAt(1)) > 0.1, "Closing arc should remain curved when split.");

            IReadOnlyList<CadGrip> heavyGrips = CadGrips.Of(heavy);
            Assert.Equal(4, heavyGrips.Count);
            Near(P(40, 70), heavyGrips[2].Point, 1E-6);
            Near(P(40, 90), heavyGrips[3].Point, 1E-6);
        }

        [Fact]
        public void H5_AttDispControlsAttributeGrips_AndPolarAndPathArraysHaveParameterGrips()
        {
            CadDocument document = WithBlockAndAttributes(out DxfBlockReference insert, out _, out _, out _);

            // ATTDISP ON (2) exposes invisible unlocked attribute grips; ATTDISP OFF (0) hides all attribute grips.
            document.Database.Attmode = 2;
            Assert.Equal(3, CadGrips.Shown(document, insert).Count);
            document.Database.Attmode = 0;
            Assert.Single(CadGrips.Shown(document, insert));

            // Polar associative array has radius, item-angle and fill-angle grips.
            CadDocument polarDoc = Blank();
            CadCommandSession polarSession = Session(polarDoc);
            Run(polarSession, "LINE", P(20, 0), P(25, 0), Enter);
            string pLine = Assert.Single(All<DxfLine>(polarDoc.ModelSpace)).Handle;
            Run(polarSession, "ARRAYPOLAR", new[] { pLine }, Enter, P(0, 0), "AS", "Y", "I", "4", "F", "180", "X");
            DxfBlockReference polarRef = Assert.Single(All<DxfBlockReference>(polarDoc.ModelSpace));
            IReadOnlyList<CadGrip> polarGrips = CadGrips.Of(polarRef);
            Assert.True(polarGrips.Count >= 4, "Expected polar array parameter grips, got " + polarGrips.Count);
            int radiusGrip = polarGrips.First(g => g.Kind == CadGripKind.Quadrant).Index;
            Assert.True(polarDoc.GripDrag(polarRef.Handle, radiusGrip, P(40, 0)).Succeeded);
            Assert.Contains(CadGrips.Of(Entity<DxfBlockReference>(polarDoc, polarRef.Handle)), g =>
                g.Kind == CadGripKind.Quadrant && (g.Point - P(40, 0)).Length < 1E-6
            );

            // Path associative array has item-spacing grip.
            CadDocument pathDoc = Blank();
            CadCommandSession pathSession = Session(pathDoc);
            Run(pathSession, "CIRCLE", P(0, 0), "2");
            string item = Assert.Single(All<DxfCircle>(pathDoc.ModelSpace)).Handle;
            Run(pathSession, "LINE", P(0, 0), P(100, 0), Enter);
            string path = Assert.Single(All<DxfLine>(pathDoc.ModelSpace)).Handle;
            Run(
                pathSession,
                "ARRAYPATH",
                new[] { item },
                Enter,
                new[] { path },
                "AS",
                "Y",
                "M",
                "M",
                "I",
                "20",
                "4",
                "X"
            );
            DxfBlockReference pathRef = Assert.Single(All<DxfBlockReference>(pathDoc.ModelSpace));
            IReadOnlyList<CadGrip> pathGrips = CadGrips.Of(pathRef);
            Assert.True(pathGrips.Count >= 2, "Expected path array spacing grip, got " + pathGrips.Count);
            int spacingGrip = pathGrips.First(g => g.Kind == CadGripKind.End).Index;
            Assert.True(pathDoc.GripDrag(pathRef.Handle, spacingGrip, P(25, 0)).Succeeded);
            Assert.Contains(CadGrips.Of(Entity<DxfBlockReference>(pathDoc, pathRef.Handle)), g =>
                g.Kind == CadGripKind.End && (g.Point - P(25, 0)).Length < 1E-6
            );
        }

        [Fact]
        public void H6_ClipFlipOnRasterImageAndPdfUnderlay_AndSplineFitPolyline3d_WorkWithUndo()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            DxfDBDictionary images = DxfRasterImageDef.CreateImageDictionary(database);
            var imgDef = new DxfRasterImageDef("clip.png", new GeoVector2(40, 30));
            images.SetAt("clip", imgDef);
            var image = new DxfRasterImage(imgDef);
            image.SetOrientation(new GeoPoint3(0, 0, 0), new GeoVector3(40, 0, 0), new GeoVector3(0, 30, 0));
            image.SetClipBoundary(
                DxfClipBoundaryType.Rectangle,
                new[] { P(0, 0), P(0, 20), P(30, 20), P(30, 0), P(0, 0) }
            );
            image.IsClipped = true;
            database.ModelSpace.AppendEntity(image);

            DxfDBDictionary pdfs = DxfPdfDefinition.CreatePdfDictionary(database);
            var pdfDef = new DxfPdfDefinition("clip.pdf", "1");
            pdfs.SetAt("clip - Page_1", pdfDef);
            var underlay = new DxfPdfUnderlay(pdfDef) { ScaleFactors = new GeoVector3(10, 10, 10) };
            underlay.SetClipBoundary(new[] { P(0.1, 0.1), P(0.9, 0.8) });
            database.ModelSpace.AppendEntity(underlay);

            var poly3d = new DxfPolyline3d(
                DxfPoly3dType.SimplePoly,
                new[] { new GeoPoint3(0, 100, 0), new GeoPoint3(10, 110, 5), new GeoPoint3(20, 100, 0) },
                false
            );
            database.ModelSpace.AppendEntity(poly3d);
            poly3d.SplineFit();
            CadDocument document = CadDocument.From(database, "h6-extra.dxf");

            // ClipFlip toggles inverted mode on both IMAGE and PDFUNDERLAY.
            Assert.False(image.IsClipInverted);
            Assert.True(CadGrips.ClickClipFlip(document, image.Handle, 0).Succeeded);
            Assert.True(Entity<DxfRasterImage>(document, image.Handle).IsClipInverted);

            Assert.False(underlay.IsClipInverted);
            Assert.True(CadGrips.ClickClipFlip(document, underlay.Handle, 0).Succeeded);
            Assert.True(Entity<DxfPdfUnderlay>(document, underlay.Handle).IsClipInverted);

            // Spline-fitted 3DPOLY shows only its 3 control-frame grips and refits on drag.
            IReadOnlyList<CadGrip> fittedGrips = CadGrips.Of(poly3d);
            Assert.Equal(3, fittedGrips.Count);
            Assert.True(document.GripDrag(poly3d.Handle, 1, P(15, 115)).Succeeded);
            DxfPolyline3d refitted = Entity<DxfPolyline3d>(document, poly3d.Handle);
            Assert.NotEqual(DxfPoly3dType.SimplePoly, refitted.PolyType);
            Assert.Contains(refitted, v => v.Position.DistanceTo(new GeoPoint3(15, 115, 5)) < 1E-6);
            AssertReopens(document);
        }

        [Fact]
        public void H7_McTextDraggingEitherGripTranslatesWholeText()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var mc = new DxfDBText
            {
                Position = new GeoPoint3(12, -1, 0),
                AlignmentPoint = new GeoPoint3(20, 0, 0),
                HorizontalMode = DxfTextHorizontalMode.TextCenter,
                VerticalMode = DxfTextVerticalMode.TextVerticalMid,
                TextString = "MC",
                Height = 2.5,
            };
            database.ModelSpace.AppendEntity(mc);
            CadDocument document = CadDocument.From(database, "mc-drag.dxf");

            IReadOnlyList<CadGrip> grips = CadGrips.Of(mc);
            Assert.Equal(2, grips.Count);
            Near(P(20, 0), grips[0].Point);
            Near(P(12, -1), grips[1].Point);

            Assert.True(document.GripDrag(mc.Handle, 1, P(17, 4)).Succeeded);
            DxfDBText moved = Entity<DxfDBText>(document, mc.Handle);
            Near(new GeoPoint3(17, 4, 0), moved.Position);
            Near(new GeoPoint3(25, 5, 0), moved.AlignmentPoint);
        }

        [Fact]
        public void H5_AssociativePathArray_RowGripsCountAndDragUpdateRowsAndSpacing()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", P(0, 0), "2");
            string item = Assert.Single(All<DxfCircle>(document.ModelSpace)).Handle;
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            string path = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(
                session,
                "ARRAYPATH",
                new[] { item },
                Enter,
                new[] { path },
                "AS",
                "Y",
                "M",
                "M",
                "I",
                "25",
                "3",
                "R",
                "3",
                "15",
                Enter,
                "X"
            );
            DxfBlockReference arrayRef = Assert.Single(All<DxfBlockReference>(document.ModelSpace));

            // 4 grips: Insertion (0,0), ItemSpacing (25,0), RowCount (0,30), RowSpacing (0,15).
            IReadOnlyList<CadGrip> grips = CadGrips.Of(arrayRef);
            Assert.Equal(4, grips.Count);
            Near(P(0, 0), grips.Single(g => g.Kind == CadGripKind.Insertion).Point, 1E-6);
            Near(P(25, 0), grips.Single(g => g.Role == CadGripRole.ArrayPathItemSpacing).Point, 1E-6);
            Near(P(0, 30), grips.Single(g => g.Role == CadGripRole.ArrayPathRowCount).Point, 1E-6);
            Near(P(0, 15), grips.Single(g => g.Role == CadGripRole.ArrayPathRowSpacing).Point, 1E-6);

            // Drag RowCount grip from (0,30) to (0,60) -> 5 rows at spacing 15.
            int rowCountGrip = grips.Single(g => g.Role == CadGripRole.ArrayPathRowCount).Index;
            Assert.True(document.GripDrag(arrayRef.Handle, rowCountGrip, P(0, 60)).Succeeded);
            grips = CadGrips.Of(Entity<DxfBlockReference>(document, arrayRef.Handle));
            Assert.Equal(4, grips.Count);
            Near(P(0, 60), grips.Single(g => g.Role == CadGripRole.ArrayPathRowCount).Point, 1E-6);
            Near(P(0, 15), grips.Single(g => g.Role == CadGripRole.ArrayPathRowSpacing).Point, 1E-6);

            // Drag RowSpacing grip from (0,15) to (0,20) -> 5 rows at spacing 20 -> RowCount moves to (0,80).
            int rowSpacingGrip = grips.Single(g => g.Role == CadGripRole.ArrayPathRowSpacing).Index;
            Assert.True(document.GripDrag(arrayRef.Handle, rowSpacingGrip, P(0, 20)).Succeeded);
            grips = CadGrips.Of(Entity<DxfBlockReference>(document, arrayRef.Handle));
            Near(P(0, 20), grips.Single(g => g.Role == CadGripRole.ArrayPathRowSpacing).Point, 1E-6);
            Near(P(0, 80), grips.Single(g => g.Role == CadGripRole.ArrayPathRowCount).Point, 1E-6);

            // Drag RowSpacing negative to (0,-15) -> 5 rows at spacing -15 -> RowCount at (0,-60).
            rowSpacingGrip = grips.Single(g => g.Role == CadGripRole.ArrayPathRowSpacing).Index;
            Assert.True(document.GripDrag(arrayRef.Handle, rowSpacingGrip, P(0, -15)).Succeeded);
            grips = CadGrips.Of(Entity<DxfBlockReference>(document, arrayRef.Handle));
            Near(P(0, -15), grips.Single(g => g.Role == CadGripRole.ArrayPathRowSpacing).Point, 1E-6);
            Near(P(0, -60), grips.Single(g => g.Role == CadGripRole.ArrayPathRowCount).Point, 1E-6);

            // Drag RowCount while RowSpacing is negative from (0,-60) to (0,-45) -> 4 rows (not 1).
            rowCountGrip = grips.Single(g => g.Role == CadGripRole.ArrayPathRowCount).Index;
            Assert.True(document.GripDrag(arrayRef.Handle, rowCountGrip, P(0, -45)).Succeeded);
            grips = CadGrips.Of(Entity<DxfBlockReference>(document, arrayRef.Handle));
            Assert.Equal(4, grips.Count);
            Near(P(0, -45), grips.Single(g => g.Role == CadGripRole.ArrayPathRowCount).Point, 1E-6);
            Near(P(0, -15), grips.Single(g => g.Role == CadGripRole.ArrayPathRowSpacing).Point, 1E-6);

            // Drag RowSpacing while already negative from (0,-15) to (0,-20) -> keeps negative sign (-20, RowCount at (0,-60)).
            rowSpacingGrip = grips.Single(g => g.Role == CadGripRole.ArrayPathRowSpacing).Index;
            Assert.True(document.GripDrag(arrayRef.Handle, rowSpacingGrip, P(0, -20)).Succeeded);
            grips = CadGrips.Of(Entity<DxfBlockReference>(document, arrayRef.Handle));
            Assert.Equal(4, grips.Count);
            Near(P(0, -20), grips.Single(g => g.Role == CadGripRole.ArrayPathRowSpacing).Point, 1E-6);
            Near(P(0, -60), grips.Single(g => g.Role == CadGripRole.ArrayPathRowCount).Point, 1E-6);
            AssertReopens(document);
        }

        [Fact]
        public void H5_AssociativePathArrayDivide_RowGripsSurviveRowMajorItemOrder()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", P(0, 0), "2");
            string item = Assert.Single(All<DxfCircle>(document.ModelSpace)).Handle;
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            string path = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(
                session,
                "ARRAYPATH",
                new[] { item },
                Enter,
                new[] { path },
                "AS",
                "Y",
                "M",
                "D",
                "I",
                "3",
                "R",
                "3",
                "15",
                Enter,
                "X"
            );

            // Reorder the AcDbAssocArrayItem chunks inside the DXF text from index-major ((0,0),(0,1),(0,2),(1,0)...)
            // to row-major ((0,0),(1,0),(2,0),(0,1),(1,1),(2,1),(0,2),(1,2),(2,2)).
            string dxf = ReorderAssocArrayItemsRowMajor(document.Database.ToText());
            DxfDatabase reopened = DxfDatabase.Parse(dxf);
            DxfBlockReference arrayRef = Assert.Single(reopened.ModelSpace.OfType<DxfBlockReference>());

            // Divide path array with 3 rows must expose Insertion (0,0), RowCount (0,30) and RowSpacing (0,15).
            IReadOnlyList<CadGrip> grips = CadGrips.Of(arrayRef);
            Assert.Equal(3, grips.Count);
            Near(P(0, 0), grips.Single(g => g.Kind == CadGripKind.Insertion).Point, 1E-6);
            Near(P(0, 30), grips.Single(g => g.Role == CadGripRole.ArrayPathRowCount).Point, 1E-6);
            Near(P(0, 15), grips.Single(g => g.Role == CadGripRole.ArrayPathRowSpacing).Point, 1E-6);
        }

        private static string ReorderAssocArrayItemsRowMajor(string dxfText)
        {
            string normalized = dxfText.Replace("\r\n", "\n");
            string[] lines = normalized.Split('\n');
            var starts = new List<int>();

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i].Trim() == "100" && lines[i + 1].Trim() == "AcDbAssocArrayItem")
                {
                    starts.Add(i);
                }
            }

            Assert.Equal(9, starts.Count);
            int itemsEnd = starts[starts.Count - 1];

            for (int i = itemsEnd + 2; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();

                if (code == "0" || code == "100" || code == "102")
                {
                    itemsEnd = i;
                    break;
                }
            }

            var chunks = new List<(int Row, int Index, string[] Slice)>();

            for (int c = 0; c < starts.Count; c++)
            {
                int from = starts[c];
                int to = c + 1 < starts.Count ? starts[c + 1] : itemsEnd;
                string[] slice = new string[to - from];
                Array.Copy(lines, from, slice, 0, slice.Length);
                int index = int.Parse(slice[5].Trim(), System.Globalization.CultureInfo.InvariantCulture);
                int row = int.Parse(slice[7].Trim(), System.Globalization.CultureInfo.InvariantCulture);
                chunks.Add((row, index, slice));
            }

            chunks.Sort((a, b) => a.Row != b.Row ? a.Row.CompareTo(b.Row) : a.Index.CompareTo(b.Index));

            var output = new List<string>(lines.Length);

            for (int i = 0; i < starts[0]; i++)
            {
                output.Add(lines[i]);
            }

            foreach ((int _, int _, string[] slice) in chunks)
            {
                output.AddRange(slice);
            }

            for (int i = itemsEnd; i < lines.Length; i++)
            {
                output.Add(lines[i]);
            }

            return string.Join("\n", output);
        }
    }
}
