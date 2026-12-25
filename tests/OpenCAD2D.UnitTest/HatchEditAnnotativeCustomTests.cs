using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// -HATCHEDIT ANnotative of a hatch whose pattern is in no file, held by the drawing alone: the lines it holds are laid at
    /// the annotation scale, lines 10 apart standing 20 apart at 1:2, and laid back 10 apart when it is made plain again.
    /// </summary>
    public class HatchEditAnnotativeCustomTests
    {
        [Fact]
        public void APatternOnlyTheDrawingHolds_IsMadeAnnotativeAndPlainAgain()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "OURS");
            hatch.SetPatternDefinitions(
                new[] { new DxfPatternDefinition(0.0, 0.0, 0.0, 0.0, 10.0, Array.Empty<double>()) }
            );
            hatch.AppendLoop(
                DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(100, 0), new GeoPoint2(100, 100) },
                new[] { 0.0, 0.0, 0.0 }
            );
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database, "h.dxf");
            CadCommandSession session = Session(document);
            session.Feed("!(setvar \"CANNOSCALE\" \"1:2\")");
            string handle = hatch.Handle;

            Run(session, "-HATCHEDIT", new[] { handle }, "ANnotative", "Yes");

            var made = (DxfHatch)document.FindEntity(handle);
            Assert.Equal(DxfAnnotativeStates.True, made.Annotative);
            Assert.Equal(20.0, made.GetPatternDefinitionAt(0).OffsetY, 9);

            Run(session, "-HATCHEDIT", new[] { handle }, "ANnotative", "No");

            var plain = (DxfHatch)document.FindEntity(handle);
            Assert.NotEqual(DxfAnnotativeStates.True, plain.Annotative);
            Assert.Equal(10.0, plain.GetPatternDefinitionAt(0).OffsetY, 9);
        }
    }
}
