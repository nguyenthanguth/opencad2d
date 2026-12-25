using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// GRIPBLOCK 1 on a block holding a clipped image and a spline: the grips of the objects inside move the whole block, so
    /// none of them is a control of the object inside, a clip arrow, a clip corner or a spline's method triangle.
    /// </summary>
    public class GripBlockNestedClipTests
    {
        private static CadDocument Drawing(out string handle)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "HOLDER" };
            database.BlockTable.Add(block);
            DxfDBDictionary images = DxfRasterImageDef.CreateImageDictionary(database);
            var definition = new DxfRasterImageDef("photo.png", new GeoVector2(200, 100));
            images.SetAt("photo", definition);
            var image = new DxfRasterImage(definition);
            image.SetOrientation(new GeoPoint3(0, 0, 0), new GeoVector3(1, 0, 0), new GeoVector3(0, 1, 0));
            block.AppendEntity(image);
            image.SetClipBoundary(
                DxfClipBoundaryType.Rectangle,
                new[]
                {
                    new GeoPoint2(20, 20),
                    new GeoPoint2(60, 20),
                    new GeoPoint2(60, 70),
                    new GeoPoint2(20, 70),
                    new GeoPoint2(20, 20),
                }
            );
            var spline = new DxfSpline();
            spline.FitData = new DxfFitData(
                new[] { new GeoPoint3(300, 0, 0), new GeoPoint3(350, 40, 0), new GeoPoint3(400, 0, 0) },
                3,
                0.0
            );
            block.AppendEntity(spline);
            var insert = new DxfBlockReference(new GeoPoint3(1000, 500, 0), block);
            database.ModelSpace.AppendEntity(insert);
            handle = insert.Handle;
            CadDocument document = CadDocument.From(database, "nested.dxf");
            document.GripBlock = true;
            return document;
        }

        [Fact]
        public void TheGripsOfObjectsInsideABlock_MoveTheBlockAndControlNothingInside()
        {
            CadDocument document = Drawing(out string handle);
            var grips = CadGrips.Shown(document, Entity<DxfBlockReference>(document, handle));

            Assert.DoesNotContain(grips, g =>
                g.Kind == CadGripKind.ClipVertex || g.Kind == CadGripKind.ClipFlip || g.Kind == CadGripKind.SplineMethod
            );
            CadGrip corner = grips.First(g => g.Role == CadGripRole.BlockSubEntity && g.Point.X < 1200);

            CadEditResult moved = CadGrips.Drag(
                document,
                handle,
                corner.Index,
                new GeoPoint2(corner.Point.X + 5, corner.Point.Y + 7)
            );

            Assert.True(moved.Succeeded, moved.Message);
            DxfBlockReference insert = Entity<DxfBlockReference>(document, handle);
            Assert.Equal(1005.0, insert.Position.X, 6);
            Assert.Equal(507.0, insert.Position.Y, 6);
        }
    }
}
