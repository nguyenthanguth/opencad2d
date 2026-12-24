using System.Diagnostics;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>EXPLODE of many references of a constrained block, timed.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class ExplodeConstraintsSpeedTests
    {
        [Fact]
        [Trait("Category", "Timing")]
        public void AThousandReferencesExploded_AreWrittenOnce()
        {
            CadDocument blocked = ExplodeConstraintsTests.Blocked("100");
            DxfDatabase db = blocked.Database;
            var inserts = new string[1000];

            for (int i = 0; i < inserts.Length; i++)
            {
                var insert = new DxfBlockReference(new GeoPoint3(0, 100 + 30 * i, 0), db.BlockTable["B"]);
                db.ModelSpace.AppendEntity(insert);
                inserts[i] = insert.Handle;
            }

            CadDocument document = CadDocument.From(db, "many.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            var watch = Stopwatch.StartNew();

            Run(session, "EXPLODE", inserts, Enter);

            // Reading and writing the space's constraints for each reference took 24 s for 350 of them.
            Assert.True(watch.Elapsed.TotalSeconds < 30.0, "took " + watch.Elapsed.TotalSeconds + " s");
            CadConstraintSet set = ExplodeConstraintsTests.Set(document, "*Model_Space");
            Assert.Equal(1000, set.Dimensional.Count);
            Assert.Equal(1000, set.Dimensional.Select(d => d.Name).Distinct().Count());
            Assert.Equal("wide1000*8", set.Parameter("d1000").Expression);
        }
    }
}
