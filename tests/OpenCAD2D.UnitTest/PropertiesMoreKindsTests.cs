using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The Properties panel for raster images, PDF underlays, 2D polylines (old-style POLYLINE), 3D polylines and 3D faces:
    /// AutoCAD 2021's kind label ("PDF Underlay"), groups, rows, values, Current vertex browsing, pick-point coordinates,
    /// validation refusals and one-step undo.
    /// </summary>
    public class PropertiesMoreKindsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "props-more-" + Guid.NewGuid().ToString("N")
        );

        public PropertiesMoreKindsTests()
        {
            Directory.CreateDirectory(_folder);
            CadPdfCache.Clear();
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file still held is left for the system to clear.
            }
        }

        private static List<CadPropertyGroup> Groups(CadDocument document, string handle) =>
            CadProperties.Describe(document, null, new[] { handle }).Groups.ToList();

        private static CadPropertyRow Row(CadDocument document, string handle, string label) =>
            Groups(document, handle).SelectMany(g => g.Rows).Single(r => r.Label == label);

        private static string Shown(CadDocument document, string handle, string label) =>
            Row(document, handle, label).Value;

        private static string[] Labels(CadDocument document, string handle, string group) =>
            Groups(document, handle).Single(g => g.Title == group).Rows.Select(r => r.Label).ToArray();

        private static T Add<T>(CadDocument document, T entity)
            where T : DxfEntity
        {
            document.Database.ModelSpace.AppendEntity(entity);
            return entity;
        }

        private static void Set(CadDocument document, string handle, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { handle }, label, value);
            Assert.True(result.Succeeded, label + ": " + result.Message);
        }

        private static string Refused(CadDocument document, string handle, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { handle }, label, value);
            Assert.False(result.Succeeded, label + " was taken.");
            return result.Message;
        }

        private string OnePagePdf()
        {
            var file = new PdfTestFile();
            int pages = file.Reserve();
            int content = file.AddStream(string.Empty, "1 0 0 rg 20 20 100 50 re f");
            int page = file.Add(
                "<< /Type /Page /Parent " + pages + " 0 R /MediaBox [0 0 144 72] /Contents " + content + " 0 R >>"
            );
            file.Set(pages, "<< /Type /Pages /Count 1 /Kids [" + page + " 0 R] >>");
            int root = file.Add("<< /Type /Catalog /Pages " + pages + " 0 R >>");
            string path = Path.Combine(_folder, "sheet.pdf");
            File.WriteAllBytes(path, file.Build(root));
            return path;
        }

        [Fact]
        public void ARasterImageShowsImageAdjustGeometryAndMisc_AndEachEditableRowChangesAndUndoes()
        {
            CadDocument document = Blank();
            DxfDBDictionary images = DxfRasterImageDef.CreateImageDictionary(document.Database);
            var definition = new DxfRasterImageDef("plan.png", new GeoVector2(40, 30));
            images.SetAt("plan", definition);
            var image = new DxfRasterImage(definition);
            image.SetOrientation(new GeoPoint3(10, 20, 0), new GeoVector3(40, 0, 0), new GeoVector3(0, 30, 0));
            Add(document, image);
            string handle = image.Handle;

            CadSelectionInfo info = CadProperties.Describe(document, null, new[] { handle });
            Assert.Equal("Raster Image (1)", info.Label);
            Assert.Equal(new[] { "General", "Image Adjust", "Geometry", "Misc" }, info.Groups.Select(g => g.Title));
            Assert.Equal(new[] { "Brightness", "Contrast", "Fade" }, Labels(document, handle, "Image Adjust"));
            Assert.Equal(
                new[] { "Position X", "Position Y", "Position Z", "Rotation", "Width", "Height", "Scale" },
                Labels(document, handle, "Geometry")
            );
            Assert.Equal(
                new[] { "Show image", "Show clipped", "Background transparency", "Name", "Path" },
                Labels(document, handle, "Misc")
            );

            Assert.Equal("50", Shown(document, handle, "Brightness"));
            Assert.Equal("50", Shown(document, handle, "Contrast"));
            Assert.Equal("0", Shown(document, handle, "Fade"));
            Assert.Equal("10.0000", Shown(document, handle, "Position X"));
            Assert.Equal("20.0000", Shown(document, handle, "Position Y"));
            Assert.Equal("0.0000", Shown(document, handle, "Position Z"));
            Assert.Equal("0", Shown(document, handle, "Rotation"));
            Assert.Equal("40.0000", Shown(document, handle, "Width"));
            Assert.Equal("30.0000", Shown(document, handle, "Height"));
            Assert.Equal("40.0000", Shown(document, handle, "Scale"));
            Assert.Equal("Yes", Shown(document, handle, "Show image"));
            Assert.Equal("Yes", Shown(document, handle, "Show clipped"));
            Assert.Equal("No", Shown(document, handle, "Background transparency"));
            Assert.Equal("plan", Shown(document, handle, "Name"));
            Assert.Equal("plan.png", Shown(document, handle, "Path"));
            Assert.True(Row(document, handle, "Name").IsReadOnly);
            Assert.True(Row(document, handle, "Path").IsReadOnly);

            GeoPoint3 OriginOf()
            {
                Entity<DxfRasterImage>(document, handle).GetOrientation(out GeoPoint3 o, out _, out _);
                return o;
            }

            Set(document, handle, "Position X", "55");
            Near(new GeoPoint3(55, 20, 0), OriginOf());
            Assert.Equal("Properties", document.NextUndo.Name);
            Assert.True(document.Undo());
            Near(new GeoPoint3(10, 20, 0), OriginOf());

            Set(document, handle, "Position Y", "35");
            Set(document, handle, "Position Z", "5");
            Near(new GeoPoint3(10, 35, 5), OriginOf());
            Assert.True(document.Undo());
            Assert.True(document.Undo());

            Set(document, handle, "Rotation", "90");
            Assert.Equal(Math.PI / 2.0, Entity<DxfRasterImage>(document, handle).Rotation, 9);
            Assert.Equal("90", Shown(document, handle, "Rotation"));
            Assert.True(document.Undo());
            Assert.Equal(0.0, Entity<DxfRasterImage>(document, handle).Rotation, 9);

            Set(document, handle, "Scale", "80");
            Assert.Equal(80.0, Entity<DxfRasterImage>(document, handle).Width, 6);
            Assert.Equal(60.0, Entity<DxfRasterImage>(document, handle).Height, 6);
            Assert.True(document.Undo());
            Assert.Equal(40.0, Entity<DxfRasterImage>(document, handle).Width, 6);

            Set(document, handle, "Width", "20");
            Assert.Equal(20.0, Entity<DxfRasterImage>(document, handle).Width, 6);
            Assert.Equal(15.0, Entity<DxfRasterImage>(document, handle).Height, 6);
            Assert.True(document.Undo());

            Set(document, handle, "Height", "60");
            Assert.Equal(80.0, Entity<DxfRasterImage>(document, handle).Width, 6);
            Assert.Equal(60.0, Entity<DxfRasterImage>(document, handle).Height, 6);
            Assert.True(document.Undo());

            Set(document, handle, "Brightness", "70");
            Assert.Equal((byte)70, Entity<DxfRasterImage>(document, handle).Brightness);
            Set(document, handle, "Contrast", "65");
            Assert.Equal((byte)65, Entity<DxfRasterImage>(document, handle).Contrast);
            Set(document, handle, "Fade", "25");
            Assert.Equal((byte)25, Entity<DxfRasterImage>(document, handle).Fade);
            Set(document, handle, "Show image", "No");
            Assert.False(Entity<DxfRasterImage>(document, handle).ShowImage);
            Set(document, handle, "Show clipped", "No");
            Assert.False(Entity<DxfRasterImage>(document, handle).IsClipped);
            Set(document, handle, "Background transparency", "Yes");
            Assert.True(Entity<DxfRasterImage>(document, handle).ImageTransparency);

            for (int i = 0; i < 6; i++)
            {
                Assert.True(document.Undo());
            }

            Assert.Equal((byte)50, Entity<DxfRasterImage>(document, handle).Brightness);
            Assert.True(Entity<DxfRasterImage>(document, handle).ShowImage);
            Assert.False(Entity<DxfRasterImage>(document, handle).ImageTransparency);

            Assert.True(
                CadPropertyEditor.SetPoint(document, new[] { handle }, "Position X", new GeoPoint2(75, 85)).Succeeded
            );
            Near(new GeoPoint3(75, 85, 0), OriginOf());
            Assert.True(document.Undo());
            Near(new GeoPoint3(10, 20, 0), OriginOf());

            Assert.Contains("0 to 100", Refused(document, handle, "Brightness", "120"));
            Assert.Contains("0 to 100", Refused(document, handle, "Fade", "-1"));
            Assert.Contains("number above nought", Refused(document, handle, "Scale", "0"));
            Assert.Contains("Yes or No", Refused(document, handle, "Show image", "Maybe"));
            Assert.Contains("cannot be set here", Refused(document, handle, "Name", "other"));
        }

        [Fact]
        public void APdfUnderlayIsLabelledPdfUnderlay_ShowsAdjustGeometryAndMisc_AndChangesUndoInOneStep()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            string pdfPath = OnePagePdf();
            DxfDBDictionary dictionary = DxfPdfDefinition.CreatePdfDictionary(database);
            var definition = new DxfPdfDefinition(pdfPath, "1");
            dictionary.SetAt("sheet - Page_1", definition);
            var underlay = new DxfPdfUnderlay(definition)
            {
                Position = new GeoPoint3(5, 15, 0),
                ScaleFactors = new GeoVector3(2, 2, 2),
                Rotation = 0.0,
            };
            database.ModelSpace.AppendEntity(underlay);
            CadDocument document = CadDocument.From(database, Path.Combine(_folder, "pdf.dxf"));
            string handle = underlay.Handle;

            CadSelectionInfo info = CadProperties.Describe(document, null, new[] { handle });
            Assert.Equal("PDF Underlay (1)", info.Label);
            Assert.Equal(new[] { "General", "Underlay Adjust", "Geometry", "Misc" }, info.Groups.Select(g => g.Title));
            Assert.Equal(
                new[] { "Contrast", "Fade", "Monochrome", "Adjust colors for background" },
                Labels(document, handle, "Underlay Adjust")
            );
            Assert.Equal(
                new[] { "Position X", "Position Y", "Position Z", "Rotation", "Scale", "Width", "Height" },
                Labels(document, handle, "Geometry")
            );
            Assert.Equal(
                new[] { "Show underlay", "Show clipped", "Name", "Path", "Page number" },
                Labels(document, handle, "Misc")
            );

            // The PDF page is 144 x 72 pt = 2 x 1 inches; at scale 2 it is 4 x 2 drawing units.
            Assert.Equal("100", Shown(document, handle, "Contrast"));
            Assert.Equal("0", Shown(document, handle, "Fade"));
            Assert.Equal("No", Shown(document, handle, "Monochrome"));
            Assert.Equal("Yes", Shown(document, handle, "Adjust colors for background"));
            Assert.Equal("5.0000", Shown(document, handle, "Position X"));
            Assert.Equal("15.0000", Shown(document, handle, "Position Y"));
            Assert.Equal("0.0000", Shown(document, handle, "Position Z"));
            Assert.Equal("0", Shown(document, handle, "Rotation"));
            Assert.Equal("2.0000", Shown(document, handle, "Scale"));
            Assert.Equal("4.0000", Shown(document, handle, "Width"));
            Assert.Equal("2.0000", Shown(document, handle, "Height"));
            Assert.Equal("Yes", Shown(document, handle, "Show underlay"));
            Assert.Equal("Yes", Shown(document, handle, "Show clipped"));
            Assert.Equal("sheet - Page_1", Shown(document, handle, "Name"));
            Assert.Equal(pdfPath, Shown(document, handle, "Path"));
            Assert.Equal("1", Shown(document, handle, "Page number"));

            foreach (string ro in new[] { "Width", "Height", "Name", "Path", "Page number" })
            {
                Assert.True(Row(document, handle, ro).IsReadOnly, ro);
            }

            Set(document, handle, "Position X", "25");
            Near(new GeoPoint3(25, 15, 0), Entity<DxfPdfUnderlay>(document, handle).Position);
            Assert.Equal("Properties", document.NextUndo.Name);
            Assert.True(document.Undo());
            Near(new GeoPoint3(5, 15, 0), Entity<DxfPdfUnderlay>(document, handle).Position);

            Set(document, handle, "Rotation", "45");
            Assert.Equal(Math.PI / 4.0, Entity<DxfPdfUnderlay>(document, handle).Rotation, 9);
            Assert.True(document.Undo());
            Assert.Equal(0.0, Entity<DxfPdfUnderlay>(document, handle).Rotation, 9);

            Set(document, handle, "Scale", "5");
            Assert.Equal(5.0, Entity<DxfPdfUnderlay>(document, handle).ScaleFactors.X, 9);
            Assert.Equal(5.0, Entity<DxfPdfUnderlay>(document, handle).ScaleFactors.Y, 9);
            Assert.Equal("10.0000", Shown(document, handle, "Width"));
            Assert.Equal("5.0000", Shown(document, handle, "Height"));
            Assert.True(document.Undo());
            Assert.Equal(2.0, Entity<DxfPdfUnderlay>(document, handle).ScaleFactors.X, 9);

            Set(document, handle, "Contrast", "75");
            Assert.Equal(75, Entity<DxfPdfUnderlay>(document, handle).Contrast);
            Set(document, handle, "Fade", "30");
            Assert.Equal(30, Entity<DxfPdfUnderlay>(document, handle).Fade);
            Set(document, handle, "Monochrome", "Yes");
            Assert.True(Entity<DxfPdfUnderlay>(document, handle).Monochrome);
            Set(document, handle, "Adjust colors for background", "No");
            Assert.False(Entity<DxfPdfUnderlay>(document, handle).AdjustColorForBackground);
            Set(document, handle, "Show underlay", "No");
            Assert.False(Entity<DxfPdfUnderlay>(document, handle).IsOn);
            Set(document, handle, "Show clipped", "No");
            Assert.False(Entity<DxfPdfUnderlay>(document, handle).IsClipped);

            for (int i = 0; i < 6; i++)
            {
                Assert.True(document.Undo());
            }

            Assert.Equal(100, Entity<DxfPdfUnderlay>(document, handle).Contrast);
            Assert.False(Entity<DxfPdfUnderlay>(document, handle).Monochrome);
            Assert.True(Entity<DxfPdfUnderlay>(document, handle).IsOn);

            Assert.Contains("0 to 100", Refused(document, handle, "Contrast", "150"));
            Assert.Contains("number above nought", Refused(document, handle, "Scale", "-2"));
            Assert.Contains("Yes or No", Refused(document, handle, "Monochrome", "Always"));
            Assert.Contains("cannot be set here", Refused(document, handle, "Page number", "2"));
        }

        [Fact]
        public void A2DPolylineShowsCurrentVertexGeometryAndMisc_AndChangesUndoInOneStep()
        {
            CadDocument document = Blank();
            DxfPolyline2d polyline = Add(
                document,
                new DxfPolyline2d(
                    DxfPoly2dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0), new GeoPoint3(30, 20, 0) },
                    5.0,
                    false,
                    0.0,
                    0.0,
                    null
                )
            );
            string handle = polyline.Handle;

            CadSelectionInfo info = CadProperties.Describe(document, null, new[] { handle });
            Assert.Equal("2D Polyline (1)", info.Label);
            Assert.Equal(new[] { "General", "Geometry", "Misc" }, info.Groups.Select(g => g.Title));
            Assert.Equal(
                new[]
                {
                    "Current vertex",
                    "Vertex X",
                    "Vertex Y",
                    "Start segment width",
                    "End segment width",
                    "Global width",
                    "Elevation",
                    "Vertices",
                    "Length",
                    "Area",
                },
                Labels(document, handle, "Geometry")
            );
            Assert.Equal(new[] { "Closed", "Fit/Smooth", "Linetype generation" }, Labels(document, handle, "Misc"));

            Assert.Equal("1", Shown(document, handle, "Current vertex"));
            Assert.Equal("0.0000", Shown(document, handle, "Vertex X"));
            Assert.Equal("5.0000", Shown(document, handle, "Elevation"));
            Assert.Equal("3", Shown(document, handle, "Vertices"));
            Assert.Equal("50.0000", Shown(document, handle, "Length"));
            Assert.Equal("No", Shown(document, handle, "Closed"));
            Assert.Equal("None", Shown(document, handle, "Fit/Smooth"));
            Assert.Equal("Disabled", Shown(document, handle, "Linetype generation"));

            // Stepping Current vertex is not an undo step.
            Set(document, handle, "Current vertex", "2");
            Assert.Null(document.NextUndo);
            Assert.Equal("2", Shown(document, handle, "Current vertex"));
            Assert.Equal("30.0000", Shown(document, handle, "Vertex X"));

            Set(document, handle, "Vertex X", "40");
            Assert.Equal(40.0, Entity<DxfPolyline2d>(document, handle).ElementAt(1).Position.X, 9);
            Assert.Equal("Properties", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(30.0, Entity<DxfPolyline2d>(document, handle).ElementAt(1).Position.X, 9);

            Set(document, handle, "Start segment width", "2");
            Assert.Equal(2.0, Entity<DxfPolyline2d>(document, handle).ElementAt(1).StartWidth, 9);
            Set(document, handle, "End segment width", "4");
            Assert.Equal(4.0, Entity<DxfPolyline2d>(document, handle).ElementAt(1).EndWidth, 9);
            Set(document, handle, "Global width", "1.5");
            Assert.Equal(1.5, Entity<DxfPolyline2d>(document, handle).ConstantWidth, 9);
            Set(document, handle, "Elevation", "12.5");
            Assert.Equal(12.5, Entity<DxfPolyline2d>(document, handle).Elevation, 9);
            Set(document, handle, "Closed", "Yes");
            Assert.True(Entity<DxfPolyline2d>(document, handle).Closed);
            Set(document, handle, "Linetype generation", "Enabled");
            Assert.True(Entity<DxfPolyline2d>(document, handle).LinetypeGenerationOn);
            Set(document, handle, "Fit/Smooth", "Curve fit");
            Assert.Equal(DxfPoly2dType.FitCurvePoly, Entity<DxfPolyline2d>(document, handle).PolyType);
            Assert.Equal("Curve fit", Shown(document, handle, "Fit/Smooth"));

            // Moving a vertex of a curve-fit 2D polyline moves the frame vertex and refits.
            Set(document, handle, "Vertex X", "45");
            Assert.Equal(DxfPoly2dType.FitCurvePoly, Entity<DxfPolyline2d>(document, handle).PolyType);
            Assert.Equal("45.0000", Shown(document, handle, "Vertex X"));

            for (int i = 0; i < 8; i++)
            {
                Assert.True(document.Undo());
            }

            Assert.False(Entity<DxfPolyline2d>(document, handle).Closed);
            Assert.Equal(DxfPoly2dType.SimplePoly, Entity<DxfPolyline2d>(document, handle).PolyType);
            Assert.Equal(5.0, Entity<DxfPolyline2d>(document, handle).Elevation, 9);

            Assert.Contains("whole number from 1", Refused(document, handle, "Current vertex", "0"));
            Assert.Contains("nought or more", Refused(document, handle, "Global width", "-1"));
            Assert.Contains("Curve fit", Refused(document, handle, "Fit/Smooth", "Bezier"));
        }

        [Fact]
        public void A3DPolylineShowsCurrentVertexXYZLengthClosedAndFit_AndChangesUndoInOneStep()
        {
            CadDocument document = Blank();
            DxfPolyline3d polyline = Add(
                document,
                new DxfPolyline3d(
                    DxfPoly3dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(3, 4, 0), new GeoPoint3(3, 4, 12) },
                    false
                )
            );
            string handle = polyline.Handle;

            CadSelectionInfo info = CadProperties.Describe(document, null, new[] { handle });
            Assert.Equal("3D Polyline (1)", info.Label);
            Assert.Equal(new[] { "General", "Geometry", "Misc" }, info.Groups.Select(g => g.Title));
            Assert.Equal(
                new[] { "Current vertex", "Vertex X", "Vertex Y", "Vertex Z", "Vertices", "Length" },
                Labels(document, handle, "Geometry")
            );
            Assert.Equal(new[] { "Closed", "Fit/Smooth" }, Labels(document, handle, "Misc"));

            Assert.Equal("1", Shown(document, handle, "Current vertex"));
            Assert.Equal("3", Shown(document, handle, "Vertices"));
            Assert.Equal("17.0000", Shown(document, handle, "Length"));
            Assert.Equal("No", Shown(document, handle, "Closed"));
            Assert.Equal("None", Shown(document, handle, "Fit/Smooth"));

            Set(document, handle, "Current vertex", "3");
            Assert.Null(document.NextUndo);
            Assert.Equal("12.0000", Shown(document, handle, "Vertex Z"));

            Set(document, handle, "Vertex Z", "24");
            Near(new GeoPoint3(3, 4, 24), Entity<DxfPolyline3d>(document, handle).ElementAt(2).Position);
            Assert.Equal("Properties", document.NextUndo.Name);
            Assert.True(document.Undo());
            Near(new GeoPoint3(3, 4, 12), Entity<DxfPolyline3d>(document, handle).ElementAt(2).Position);

            Set(document, handle, "Closed", "Yes");
            Assert.True(Entity<DxfPolyline3d>(document, handle).Closed);
            Set(document, handle, "Fit/Smooth", "Cubic");
            Assert.Equal(DxfPoly3dType.CubicSplinePoly, Entity<DxfPolyline3d>(document, handle).PolyType);
            Assert.Equal("Cubic", Shown(document, handle, "Fit/Smooth"));

            // Editing a vertex of a spline-fitted 3D polyline refits and keeps Cubic.
            Set(document, handle, "Vertex Z", "18");
            Assert.Equal(DxfPoly3dType.CubicSplinePoly, Entity<DxfPolyline3d>(document, handle).PolyType);
            Assert.Equal("18.0000", Shown(document, handle, "Vertex Z"));

            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.False(Entity<DxfPolyline3d>(document, handle).Closed);
            Assert.Equal(DxfPoly3dType.SimplePoly, Entity<DxfPolyline3d>(document, handle).PolyType);

            Assert.Contains("Quadratic or Cubic", Refused(document, handle, "Fit/Smooth", "Curve fit"));
        }

        [Fact]
        public void A3DFaceShowsCurrentVertexXYZAndEdges_AndChangesUndoInOneStep()
        {
            CadDocument document = Blank();
            DxfFace face = Add(
                document,
                new DxfFace(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(10, 20, 5),
                    new GeoPoint3(0, 20, 5),
                    true,
                    false,
                    true,
                    true
                )
            );
            string handle = face.Handle;

            CadSelectionInfo info = CadProperties.Describe(document, null, new[] { handle });
            Assert.Equal("3D Face (1)", info.Label);
            Assert.Equal(new[] { "General", "Geometry", "Misc" }, info.Groups.Select(g => g.Title));
            Assert.Equal(
                new[] { "Current vertex", "Vertex X", "Vertex Y", "Vertex Z" },
                Labels(document, handle, "Geometry")
            );
            Assert.Equal(new[] { "Edge 1", "Edge 2", "Edge 3", "Edge 4" }, Labels(document, handle, "Misc"));

            Assert.Equal("1", Shown(document, handle, "Current vertex"));
            Assert.Equal("Visible", Shown(document, handle, "Edge 1"));
            Assert.Equal("Hidden", Shown(document, handle, "Edge 2"));
            Assert.Equal("Visible", Shown(document, handle, "Edge 3"));
            Assert.Equal("Visible", Shown(document, handle, "Edge 4"));

            Set(document, handle, "Current vertex", "3");
            Assert.Null(document.NextUndo);
            Assert.Equal("10.0000", Shown(document, handle, "Vertex X"));
            Assert.Equal("20.0000", Shown(document, handle, "Vertex Y"));
            Assert.Equal("5.0000", Shown(document, handle, "Vertex Z"));

            Set(document, handle, "Vertex Z", "9.5");
            Near(new GeoPoint3(10, 20, 9.5), Entity<DxfFace>(document, handle).GetVertexAt(2));
            Assert.Equal("Properties", document.NextUndo.Name);
            Assert.True(document.Undo());
            Near(new GeoPoint3(10, 20, 5), Entity<DxfFace>(document, handle).GetVertexAt(2));

            Set(document, handle, "Edge 1", "Hidden");
            Assert.False(Entity<DxfFace>(document, handle).IsEdgeVisibleAt(0));
            Set(document, handle, "Edge 2", "Visible");
            Assert.True(Entity<DxfFace>(document, handle).IsEdgeVisibleAt(1));
            Assert.True(document.Undo());
            Assert.False(Entity<DxfFace>(document, handle).IsEdgeVisibleAt(1));
            Assert.True(document.Undo());
            Assert.True(Entity<DxfFace>(document, handle).IsEdgeVisibleAt(0));

            Assert.Contains("Visible or Hidden", Refused(document, handle, "Edge 1", "Yes"));
            Assert.Contains("whole number from 1", Refused(document, handle, "Current vertex", "0"));
        }

        [Fact]
        public void MultiSelectionShowsVariesAndUndoesTogether_AndLockedLayerIsRefused()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });

            // Two raster images with different Brightness -> *VARIES*, edited together in one undo step.
            DxfDBDictionary images = DxfRasterImageDef.CreateImageDictionary(document.Database);
            var def = new DxfRasterImageDef("a.png", new GeoVector2(20, 10));
            images.SetAt("a", def);
            var img1 = new DxfRasterImage(def) { Brightness = 40 };
            img1.SetOrientation(new GeoPoint3(0, 0, 0), new GeoVector3(20, 0, 0), new GeoVector3(0, 10, 0));
            var img2 = new DxfRasterImage(def) { Brightness = 70 };
            img2.SetOrientation(new GeoPoint3(50, 0, 0), new GeoVector3(20, 0, 0), new GeoVector3(0, 10, 0));
            Add(document, img1);
            Add(document, img2);

            CadSelectionInfo both = CadProperties.Describe(document, null, new[] { img1.Handle, img2.Handle });
            Assert.Equal("Raster Image (2)", both.Label);
            Assert.Equal(
                CadPropertyRow.VariesText,
                both.Groups.Single(g => g.Title == "Image Adjust").Rows.Single(r => r.Label == "Brightness").Value
            );
            Assert.True(
                CadPropertyEditor.Set(document, new[] { img1.Handle, img2.Handle }, "Brightness", "60").Succeeded
            );
            Assert.Equal((byte)60, Entity<DxfRasterImage>(document, img1.Handle).Brightness);
            Assert.Equal((byte)60, Entity<DxfRasterImage>(document, img2.Handle).Brightness);
            Assert.True(document.Undo());
            Assert.Equal((byte)40, Entity<DxfRasterImage>(document, img1.Handle).Brightness);
            Assert.Equal((byte)70, Entity<DxfRasterImage>(document, img2.Handle).Brightness);

            // Locked layer refuses an image edit and writes nothing.
            Entity<DxfRasterImage>(document, img1.Handle).Layer = "LOCKED";
            Assert.Contains("locked layer", Refused(document, img1.Handle, "Position X", "99"));
            Assert.Equal("0.0000", Shown(document, img1.Handle, "Position X"));
        }

        [Fact]
        public void WipeoutStaysIsolatedFromRasterImage_MissingPdfShowsZeroSize_AndShortPolylinesRefuseSplineFit()
        {
            CadDocument document = Blank();

            var wipeout = new DxfWipeout();
            wipeout.SetFrom(
                new[]
                {
                    new GeoPoint2(0, 0),
                    new GeoPoint2(10, 0),
                    new GeoPoint2(10, 10),
                    new GeoPoint2(0, 10),
                    new GeoPoint2(0, 0),
                },
                GeoVector3.ZAxis
            );
            Add(document, wipeout);

            DxfDBDictionary pdfs = DxfPdfDefinition.CreatePdfDictionary(document.Database);
            var pdfDef = new DxfPdfDefinition("missing.pdf", "1");
            pdfs.SetAt("missing - Page_1", pdfDef);
            DxfPdfUnderlay missing = Add(document, new DxfPdfUnderlay(pdfDef));

            DxfPolyline2d two2d = Add(
                document,
                new DxfPolyline2d(
                    DxfPoly2dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0) },
                    0.0,
                    true,
                    0.0,
                    0.0,
                    null
                )
            );
            DxfPolyline3d two3d = Add(
                document,
                new DxfPolyline3d(
                    DxfPoly3dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 5) },
                    true
                )
            );

            // Wipeout inherits from DxfRasterImage but keeps Wipeout rows and refuses raster-image rows.
            Assert.Equal(
                new[] { "General", "Geometry", "Misc" },
                Groups(document, wipeout.Handle).Select(g => g.Title)
            );
            Assert.Contains("cannot be set here", Refused(document, wipeout.Handle, "Brightness", "60"));

            // Missing PDF file yields 0.0000 for read-only Width and Height without throwing.
            Assert.Equal("PDF Underlay (1)", CadProperties.Describe(document, null, new[] { missing.Handle }).Label);
            Assert.Equal("0.0000", Shown(document, missing.Handle, "Width"));
            Assert.Equal("0.0000", Shown(document, missing.Handle, "Height"));

            // Closed 2-vertex 2D and 3D polylines refuse spline Fit/Smooth cleanly.
            Assert.Contains("at least 3 vertices", Refused(document, two2d.Handle, "Fit/Smooth", "Cubic"));
            Assert.Contains("at least 3 vertices", Refused(document, two3d.Handle, "Fit/Smooth", "Quadratic"));
        }

        [Fact]
        public void ARasterImageWithResolutionComputesScaleFromBaseWidth_AndSettingScaleUndoesInOneStep()
        {
            CadDocument document = Blank();
            document.Database.Insunits = DxfUnits.Millimeters;
            DxfRasterVariables.GetRasterVariables(document.Database);
            DxfDBDictionary images = DxfRasterImageDef.CreateImageDictionary(document.Database);
            double mmPerPixel = 25.4 / 96.0;
            var definition = new DxfRasterImageDef("photo.jpg", new GeoVector2(40, 30))
            {
                ResolutionMMPerPixel = new GeoVector2(mmPerPixel, mmPerPixel),
                ResolutionUnits = DxfUnit.Inch,
            };
            images.SetAt("photo", definition);
            var image = new DxfRasterImage(definition);
            double baseWidth = 40.0 * mmPerPixel;
            double baseHeight = 30.0 * mmPerPixel;
            image.SetOrientation(
                new GeoPoint3(0, 0, 0),
                new GeoVector3(baseWidth, 0, 0),
                new GeoVector3(0, baseHeight, 0)
            );
            Add(document, image);
            string handle = image.Handle;

            Assert.Equal("10.5833", Shown(document, handle, "Width"));
            Assert.Equal("7.9375", Shown(document, handle, "Height"));
            Assert.Equal("1.0000", Shown(document, handle, "Scale"));

            Set(document, handle, "Scale", "2");
            Assert.Equal("2.0000", Shown(document, handle, "Scale"));
            Assert.Equal("21.1667", Shown(document, handle, "Width"));
            Assert.Equal("15.8750", Shown(document, handle, "Height"));
            Assert.Equal(baseWidth * 2.0, Entity<DxfRasterImage>(document, handle).Width, 6);
            Assert.Equal(baseHeight * 2.0, Entity<DxfRasterImage>(document, handle).Height, 6);
            Assert.Equal("Properties", document.NextUndo.Name);

            Assert.True(document.Undo());
            Assert.Equal("1.0000", Shown(document, handle, "Scale"));
            Assert.Equal("10.5833", Shown(document, handle, "Width"));
            Assert.Equal("7.9375", Shown(document, handle, "Height"));
        }

        [Fact]
        public void ClosingAFitted2DOr3DPolylineRefitsItLikePedit_AndOneUndoRestoresIt()
        {
            CadDocument document = Blank();
            GeoPoint3[] frame =
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(40, 0, 0),
                new GeoPoint3(30, 20, 0),
                new GeoPoint3(0, 20, 0),
            };
            DxfPolyline2d poly2d = Add(
                document,
                new DxfPolyline2d(DxfPoly2dType.SimplePoly, frame, 0.0, false, 0.0, 0.0, null)
            );
            DxfPolyline3d poly3d = Add(document, new DxfPolyline3d(DxfPoly3dType.SimplePoly, frame, false));
            DxfPolyline2d openTwo2d = Add(
                document,
                new DxfPolyline2d(
                    DxfPoly2dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0) },
                    0.0,
                    false,
                    0.0,
                    0.0,
                    null
                )
            );
            DxfPolyline3d openTwo3d = Add(
                document,
                new DxfPolyline3d(
                    DxfPoly3dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 5) },
                    false
                )
            );

            // 2D polyline: Cubic then Closed Yes -> refits as a closed B-spline matching AutoCAD's PEDIT S + C.
            Set(document, poly2d.Handle, "Fit/Smooth", "Cubic");
            GeoPoint3 openFirst2d = Entity<DxfPolyline2d>(document, poly2d.Handle)
                .First(v => v.VertexType == DxfVertex2dType.SplineFitVertex)
                .Position;
            Near(new GeoPoint3(0, 0, 0), openFirst2d);

            Set(document, poly2d.Handle, "Closed", "Yes");
            DxfPolyline2d closed2d = Entity<DxfPolyline2d>(document, poly2d.Handle);
            Assert.True(closed2d.Closed);
            Assert.Equal(DxfPoly2dType.CubicSplinePoly, closed2d.PolyType);
            GeoPoint3 closedFirst2d = closed2d.First(v => v.VertexType == DxfVertex2dType.SplineFitVertex).Position;
            Assert.Equal(31.6667, closedFirst2d.X, 4);
            Assert.Equal(3.33333, closedFirst2d.Y, 4);

            Assert.True(document.Undo());
            DxfPolyline2d undone2d = Entity<DxfPolyline2d>(document, poly2d.Handle);
            Assert.False(undone2d.Closed);
            Assert.Equal(DxfPoly2dType.CubicSplinePoly, undone2d.PolyType);
            Near(new GeoPoint3(0, 0, 0), undone2d.First(v => v.VertexType == DxfVertex2dType.SplineFitVertex).Position);

            // 2D polyline: Curve fit then Closed Yes -> adds closing curve-fit vertex and one undo restores it.
            Set(document, poly2d.Handle, "Fit/Smooth", "Curve fit");
            int openFitCount = Entity<DxfPolyline2d>(document, poly2d.Handle).Count();
            Set(document, poly2d.Handle, "Closed", "Yes");
            Assert.True(Entity<DxfPolyline2d>(document, poly2d.Handle).Closed);
            Assert.Equal(DxfPoly2dType.FitCurvePoly, Entity<DxfPolyline2d>(document, poly2d.Handle).PolyType);
            Assert.True(Entity<DxfPolyline2d>(document, poly2d.Handle).Count() > openFitCount);
            Assert.True(document.Undo());
            Assert.False(Entity<DxfPolyline2d>(document, poly2d.Handle).Closed);
            Assert.Equal(openFitCount, Entity<DxfPolyline2d>(document, poly2d.Handle).Count());

            // 3D polyline: Cubic then Closed Yes -> refits as a closed 3D B-spline with the same first spline vertex.
            Set(document, poly3d.Handle, "Fit/Smooth", "Cubic");
            Set(document, poly3d.Handle, "Closed", "Yes");
            DxfPolyline3d closed3d = Entity<DxfPolyline3d>(document, poly3d.Handle);
            Assert.True(closed3d.Closed);
            Assert.Equal(DxfPoly3dType.CubicSplinePoly, closed3d.PolyType);
            GeoPoint3 closedFirst3d = closed3d.First(v => v.VertexType == DxfVertex3dType.FitVertex).Position;
            Assert.Equal(31.6667, closedFirst3d.X, 4);
            Assert.Equal(3.33333, closedFirst3d.Y, 4);

            Assert.True(document.Undo());
            DxfPolyline3d undone3d = Entity<DxfPolyline3d>(document, poly3d.Handle);
            Assert.False(undone3d.Closed);
            Near(new GeoPoint3(0, 0, 0), undone3d.First(v => v.VertexType == DxfVertex3dType.FitVertex).Position);

            // Open 2-vertex spline-fitted polylines refuse Closed Yes cleanly rather than throwing.
            Set(document, openTwo2d.Handle, "Fit/Smooth", "Cubic");
            Assert.Contains("at least 3 vertices", Refused(document, openTwo2d.Handle, "Closed", "Yes"));
            Assert.False(Entity<DxfPolyline2d>(document, openTwo2d.Handle).Closed);

            Set(document, openTwo3d.Handle, "Fit/Smooth", "Cubic");
            Assert.Contains("at least 3 vertices", Refused(document, openTwo3d.Handle, "Closed", "Yes"));
            Assert.False(Entity<DxfPolyline3d>(document, openTwo3d.Handle).Closed);
        }
    }
}
