using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A hatch's origin kept and moved: an annotative hatch has it in the lines of each of its scales, which the canvas draws,
    /// and AR-CONC, whose first line starts off the origin, keeps the origin through a change of scale or angle.
    /// </summary>
    public sealed class HatchOriginMovesTests
    {
        private static (CadDocument Doc, CadCommandSession Session, string Handle) Hatched(
            string pattern,
            bool annotative = false
        )
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var square = new DxfPolyline { Closed = true };
            square.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            square.AddVertexAt(1, new GeoPoint2(1000, 0), 0.0, 0.0, 0.0);
            square.AddVertexAt(2, new GeoPoint2(1000, 1000), 0.0, 0.0, 0.0);
            square.AddVertexAt(3, new GeoPoint2(0, 1000), 0.0, 0.0, 0.0);
            square.Closed = true;
            database.ModelSpace.AppendEntity(square);
            CadDocument document = CadDocument.From(database, "origin.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.Feed("!(setvar \"ANNOALLVISIBLE\" 1)");
            Run(session, "-HATCH", "P", pattern, "1", "0", P(500, 500), Enter);
            string handle = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>()).Handle;

            if (annotative)
            {
                Run(session, "-HATCHEDIT", new[] { handle }, "ANnotative", "Yes");
                session.Feed("!(setvar \"ANNOAUTOSCALE\" 4)");
                session.Feed("!(setvar \"CANNOSCALE\" \"1:2\")");
            }

            return (document, session, handle);
        }

        private static DxfHatch Find(CadDocument document, string handle) => (DxfHatch)document.FindEntity(handle);

        /// <summary>The origin each scale of an annotative hatch holds, at the two scales it has.</summary>
        private static void AssertOriginAtEachScale(
            CadDocument document,
            CadCommandSession session,
            string handle,
            double x,
            double y
        )
        {
            Assert.Equal(2, CadCommands.ReadAnnotationScaleContexts(Find(document, handle)).Count);

            foreach (string scale in new[] { "1:1", "1:2" })
            {
                session.Feed("!(setvar \"CANNOSCALE\" \"" + scale + "\")");
                DxfPatternDefinition first = CadPropertyEditor
                    .AtOwnSize(document, Find(document, handle))
                    .GetPatternDefinitionAt(0);
                Assert.Equal(x, first.BaseX, 6);
                Assert.Equal(y, first.BaseY, 6);
            }
        }

        [Fact]
        public void HatchSetOrigin_MovesTheLinesOfEveryScaleOfAnAnnotativeHatch()
        {
            (CadDocument document, CadCommandSession session, string handle) = Hatched("ANSI31", annotative: true);

            Run(session, "HATCHSETORIGIN", new[] { handle }, Enter, P(30, 40));

            AssertOriginAtEachScale(document, session, handle, 30, 40);
        }

        [Fact]
        public void HatchEditOrigin_MovesTheLinesOfEveryScaleOfAnAnnotativeHatch()
        {
            (CadDocument document, CadCommandSession session, string handle) = Hatched("ANSI31", annotative: true);

            Run(session, "-HATCHEDIT", new[] { handle }, "Origin", "Set new origin", P(30, 40), "No");

            AssertOriginAtEachScale(document, session, handle, 30, 40);
        }

        [Fact]
        public void PropertiesOrigin_MovesTheLinesOfEveryScaleOfAnAnnotativeHatch()
        {
            (CadDocument document, CadCommandSession session, string handle) = Hatched("ANSI31", annotative: true);

            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Origin X", "30").Succeeded);
            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Origin Y", "40").Succeeded);

            AssertOriginAtEachScale(document, session, handle, 30, 40);
        }

        [Theory]
        [InlineData("Scale", "2")]
        [InlineData("Angle", "30")]
        [InlineData("Pattern name", "ANSI31")]
        public void Properties_KeepTheOriginOfArConc(string label, string value)
        {
            (CadDocument document, CadCommandSession session, string handle) = Hatched("AR-CONC");
            Run(session, "HATCHSETORIGIN", new[] { handle }, Enter, P(10, 20));

            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, label, value).Succeeded);

            GeoPoint2 origin = CadHatchOrigin.Of(Find(document, handle), document);
            Assert.Equal(10.0, origin.X, 6);
            Assert.Equal(20.0, origin.Y, 6);
        }

        [Fact]
        public void PropertiesOrigin_OfArConcShowsAndSetsTheOrigin()
        {
            (CadDocument document, CadCommandSession session, string handle) = Hatched("AR-CONC");
            Run(session, "HATCHSETORIGIN", new[] { handle }, Enter, P(10, 20));

            var rows = CadProperties
                .Describe(document, document.ModelSpace, new[] { handle })
                .Groups.SelectMany(g => g.Rows)
                .ToList();
            Assert.Equal("10", rows.Single(r => r.Label == "Origin X").Value.TrimEnd('0').TrimEnd('.'));
            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Origin X", "7").Succeeded);

            GeoPoint2 origin = CadHatchOrigin.Of(Find(document, handle), document);
            Assert.Equal(7.0, origin.X, 6);
            Assert.Equal(20.0, origin.Y, 6);
        }
    }
}
