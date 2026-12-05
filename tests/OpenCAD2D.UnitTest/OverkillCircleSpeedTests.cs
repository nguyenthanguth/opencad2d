using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    [Collection(ViewerSpeedCollection.Name)]
    public class OverkillCircleSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public OverkillCircleSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Overkill_SixtyThousandCirclesInOneColumn_CompletesUnderTwoSeconds()
        {
            const int count = 60000;
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < count; i++)
            {
                db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(0.0, 10.0 * i, 0.0), GeoVector3.ZAxis, 2.0));
            }

            CadDocument document = CadDocument.From(db, "overkill-circles-60k.dxf");
            string[] handles = document.ModelSpace.Block.OfType<DxfCircle>().Select(c => c.Handle).ToArray();
            CadCommandSession session = Session(document);

            var watch = Stopwatch.StartNew();
            Run(session, "-OVERKILL", handles, Enter, Enter);
            double elapsedMs = watch.Elapsed.TotalMilliseconds;
            _output.WriteLine("-OVERKILL 60 000 circles in one column: " + elapsedMs.ToString("0") + " ms");

            Assert.False(session.IsRunning);
            Assert.Equal(count, document.ModelSpace.Block.OfType<DxfCircle>().Count());
            Assert.True(elapsedMs < 2000.0, "Expected < 2000 ms, actual " + elapsedMs.ToString("0") + " ms.");
        }
    }
}
