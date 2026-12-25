using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// After <c>_tan</c> the cursor takes no running object snap, so that a click near the end of a line still says which
    /// line is touched: with Endpoint on, a click at (99.5, 0) is not moved to the corner (100, 0); it takes the line, marked
    /// Deferred Tangent.
    /// </summary>
    public sealed class TangentPickSnapTests
    {
        private static CadSnapResult At(MainViewModel model) =>
            CadPicking.Snap(
                model.Document,
                model.Document.ModelSpace,
                model.Snap,
                new GeoPoint2(99.5, 0),
                1.0,
                null,
                null,
                model.Session
            );

        [Fact]
        public void ARunningEnd_IsNotTakenAfterTan_AndIsForAPointOnTheCircle()
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(database, "line.dxf"));
            model.Execute("CIRCLE");
            model.Execute("3P");

            Assert.Equal(CadSnapKind.Endpoint, At(model).Kind);

            model.Execute("_tan");

            CadSnapResult touched = At(model);
            Assert.Equal(CadSnapKind.Tangent, touched.Kind);
            Assert.NotNull(touched.DeferredSnap);
            Assert.Equal(99.5, touched.Point.X, 9);
        }
    }
}
