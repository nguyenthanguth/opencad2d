using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>What the review of the layouts and output found in the drawing the Remote server hands out.</summary>
    public class CoreReviewR5RemoteTests
    {
        [Fact]
        public void TheCopyOfADrawingWithAMaximizedViewport_HasTheViewportsAsTheyWereBeforeVpmax_AndTheAppStaysMaximized()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(2000, 1000, 0)));
            CadDocument document = CadDocument.From(db, "maximized.dxf");
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            string first = CadLayouts.AddViewport(
                document,
                layout.Name,
                new[] { 10.0, 10.0, 210.0, 110.0 },
                "1:10",
                null,
                null
            );
            string second = CadLayouts.AddViewport(
                document,
                layout.Name,
                new[] { 270.0, 30.0, 330.0, 90.0 },
                "1:10",
                null,
                null
            );
            document.CurrentSpace = layout;
            Assert.True(document.MaximizeViewport(first, new DisplayBox(0, 0, 400, 240)).Succeeded);
            var host = new TestHost();
            host.Add(document);

            using (var harness = new Harness())
            {
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                CadDocument copy = CadDocument.From(remote.GetDatabase());

                Assert.Equal(200.0, (copy.FindEntity(first) as DxfViewport).Width, 9);
                Assert.True((copy.FindEntity(second) as DxfViewport).On);
                Assert.True(((DxfViewport)document.FindEntity(first)).Width > 300.0);
                Assert.False(((DxfViewport)document.FindEntity(second)).On);
                Assert.Equal(first, document.MaximizedViewportHandle);
            }
        }
    }
}
