using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Properties palette view model for raster images, PDF underlays, 2D polylines, 3D polylines and 3D faces:
    /// kind labels in the selection box, choices, pick-point availability, editing through PropertyRowViewModel and one-step undo.
    /// </summary>
    public sealed class PropertiesMoreKindsWindowTests
    {
        private static PropertyRowViewModel Row(MainViewModel model, string group, string label) =>
            model.PropertyGroups.Single(g => g.Title == group).Rows.Single(r => r.Label == label);

        [Fact]
        public void ThePaletteLabelsAndEditsAllFiveKinds_WithChoicesPickPointAndOneStepUndo()
        {
            using (var folder = new TestFolder())
            {
                var db = new DxfDatabase("AC1032");

                DxfDBDictionary images = DxfRasterImageDef.CreateImageDictionary(db);
                var imageDef = new DxfRasterImageDef("site.png", new GeoVector2(40, 30));
                images.SetAt("site", imageDef);
                var image = new DxfRasterImage(imageDef);
                image.SetOrientation(new GeoPoint3(10, 20, 0), new GeoVector3(40, 0, 0), new GeoVector3(0, 30, 0));
                db.ModelSpace.AppendEntity(image);

                DxfDBDictionary pdfs = DxfPdfDefinition.CreatePdfDictionary(db);
                var pdfDef = new DxfPdfDefinition("plan.pdf", "1");
                pdfs.SetAt("plan - Page_1", pdfDef);
                var underlay = new DxfPdfUnderlay(pdfDef)
                {
                    Position = new GeoPoint3(100, 50, 0),
                    ScaleFactors = new GeoVector3(2, 2, 2),
                };
                db.ModelSpace.AppendEntity(underlay);

                var poly2d = new DxfPolyline2d(
                    DxfPoly2dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0), new GeoPoint3(30, 20, 0) },
                    0.0,
                    false,
                    0.0,
                    0.0,
                    null
                );
                db.ModelSpace.AppendEntity(poly2d);

                var poly3d = new DxfPolyline3d(
                    DxfPoly3dType.SimplePoly,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 20, 30) },
                    false
                );
                db.ModelSpace.AppendEntity(poly3d);

                var face = new DxfFace(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(10, 10, 5),
                    new GeoPoint3(0, 10, 5),
                    true,
                    true,
                    true,
                    true
                );
                db.ModelSpace.AppendEntity(face);

                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("five-kinds.dxf", db)));
                string[] all = model.Document.ModelSpace.Block.Select(e => e.Handle).ToArray();
                model.Document.Selection.Set(all);

                // U lets go of the objects selected, as in AutoCAD 2021.
                void UndoAndSelectAgain()
                {
                    string kind = model.SelectedKind;
                    Assert.True(model.Undo());
                    Assert.Equal(0, model.Document.Selection.Count);
                    model.Document.Selection.Set(all);
                    model.SelectedKind = kind;
                }

                Assert.Equal(
                    new[]
                    {
                        "All (5)",
                        "2D Polyline (1)",
                        "3D Face (1)",
                        "3D Polyline (1)",
                        "PDF Underlay (1)",
                        "Raster Image (1)",
                    },
                    model.SelectionKinds
                );

                // PDF Underlay: label, dropdowns, pick-point on Position X, edit and undo.
                model.SelectedKind = "PDF Underlay (1)";
                Assert.Equal("PDF Underlay (1)", model.SelectionLabel);
                Assert.True(Row(model, "Geometry", "Position X").CanPickPoint);
                Assert.True(Row(model, "Underlay Adjust", "Monochrome").HasOptions);
                Row(model, "Geometry", "Scale").Value = "4";
                Assert.Equal("4.0000", Row(model, "Geometry", "Scale").Value);
                UndoAndSelectAgain();
                Assert.Equal("2.0000", Row(model, "Geometry", "Scale").Value);

                // Raster Image: Position X edit and undo.
                model.SelectedKind = "Raster Image (1)";
                Assert.True(Row(model, "Geometry", "Position X").CanPickPoint);
                Assert.True(Row(model, "Misc", "Show image").HasOptions);
                Row(model, "Geometry", "Position X").Value = "25";
                Assert.Equal("25.0000", Row(model, "Geometry", "Position X").Value);
                UndoAndSelectAgain();
                Assert.Equal("10.0000", Row(model, "Geometry", "Position X").Value);

                // 2D Polyline: Current vertex + Vertex X edit and undo.
                model.SelectedKind = "2D Polyline (1)";
                Assert.True(Row(model, "Geometry", "Vertex X").CanPickPoint);
                Assert.True(Row(model, "Misc", "Fit/Smooth").HasOptions);
                Row(model, "Geometry", "Current vertex").Value = "2";
                Row(model, "Geometry", "Vertex X").Value = "45";
                Assert.Equal("45.0000", Row(model, "Geometry", "Vertex X").Value);
                UndoAndSelectAgain();
                Row(model, "Geometry", "Current vertex").Value = "2";
                Assert.Equal("30.0000", Row(model, "Geometry", "Vertex X").Value);

                // 3D Polyline: Vertex Z edit and undo.
                model.SelectedKind = "3D Polyline (1)";
                Assert.True(Row(model, "Geometry", "Vertex X").CanPickPoint);
                Row(model, "Geometry", "Current vertex").Value = "2";
                Row(model, "Geometry", "Vertex Z").Value = "50";
                Assert.Equal("50.0000", Row(model, "Geometry", "Vertex Z").Value);
                UndoAndSelectAgain();
                Row(model, "Geometry", "Current vertex").Value = "2";
                Assert.Equal("30.0000", Row(model, "Geometry", "Vertex Z").Value);

                // 3D Face: Edge 1 dropdown edit and undo.
                model.SelectedKind = "3D Face (1)";
                Assert.True(Row(model, "Geometry", "Vertex X").CanPickPoint);
                Assert.True(Row(model, "Misc", "Edge 1").HasOptions);
                Row(model, "Misc", "Edge 1").Value = "Hidden";
                Assert.Equal("Hidden", Row(model, "Misc", "Edge 1").Value);
                UndoAndSelectAgain();
                Assert.Equal("Visible", Row(model, "Misc", "Edge 1").Value);
            }
        }
    }
}
