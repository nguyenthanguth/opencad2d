using System.Collections.Generic;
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

            // 1.7 s on an idle machine, 0.3 s for 200 of them; reading and writing the space's constraints for each
            // reference took 24 s for 350.
            Assert.True(watch.Elapsed.TotalSeconds < 15.0, "took " + watch.Elapsed.TotalSeconds + " s");
            CadConstraintSet set = ExplodeConstraintsTests.Set(document, "*Model_Space");
            Assert.Equal(1000, set.Dimensional.Count);
            Assert.Equal(1000, set.Dimensional.Select(d => d.Name).Distinct().Count());
            Assert.Equal("wide1000*8", set.Parameter("d1000").Expression);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void FiveThousandParameters_AreWrittenAndWrittenAgain_InTimeThatGrowsWithTheirNumber()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            DxfBlockTableRecord space = db.ModelSpace;
            var set = new CadConstraintSet();

            for (int i = 1; i <= 5000; i++)
            {
                set.Parameters.Add(new CadParameter("wide" + i, "7", 7.0, true));
                set.Parameters.Add(new CadParameter("d" + i, "wide" + i + "*8", 56.0, true));
            }

            var shapes = new Dictionary<string, CadShape>();
            var watch = Stopwatch.StartNew();

            CadConstraintStore.Write(db, space, set, shapes, h => null);
            CadConstraintStore.Write(db, space, set, shapes, h => null);

            // A network written again for each parameter listed, and a search of all of them for each name, took minutes.
            Assert.True(watch.Elapsed.TotalSeconds < 10.0, "took " + watch.Elapsed.TotalSeconds + " s");
            CadConstraintSet read = CadConstraintStore.Read(db, space, h => null);
            Assert.Equal(10000, read.Parameters.Count);
            Assert.Equal("wide5000*8", read.Parameter("d5000").Expression);
        }
    }
}
