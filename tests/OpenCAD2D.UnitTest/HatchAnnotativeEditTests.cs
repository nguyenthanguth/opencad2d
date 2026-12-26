using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// -HATCHEDIT of an annotative hatch of 1:50 with CANNOSCALE 1:7, as AutoCAD 2021 leaves it: the hatch keeps its one scale
    /// and its lines stay those of 1:50.
    /// </summary>
    public sealed class HatchAnnotativeEditTests
    {
        [Theory]
        [InlineData("AN", "Y", null, null)]
        [InlineData("P", "ANSI37", "1", "0")]
        public void TheEditedHatchKeepsItsScaleAndItsLines(string option, string first, string second, string third)
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(500, 500, 0), GeoVector3.ZAxis, 400));
            CadDocument document = CadDocument.From(database, "annotative.dxf");
            HatchEditorInheritTests.At1To50(document);
            document
                .Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                .AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:7",
                        PaperUnits = 1,
                        DrawingUnits = 7,
                    }
                );
            document.HatchSettings = new CadHatchSettings { Annotative = true };
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "HATCH", P(500, 500), Enter);
            DxfHatch hatch = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
            double apart = hatch.GetPatternDefinitionAt(0).OffsetY;
            document.Database.Cannoscale = "1:7";

            Run(session, "-HATCHEDIT");
            Run(session, (object)new[] { hatch.Handle });
            Run(
                session,
                new object[] { option, first, second, third }
                    .Where(o => o != null)
                    .ToArray()
            );

            DxfHatch edited = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(DxfAnnotativeStates.True, edited.Annotative);
            Assert.Equal("1:50", Assert.Single(edited.GetContexts().OfType<DxfAnnotationScale>()).Name);

            // ANSI37's lines are as far apart as ANSI31's.
            Assert.Equal(apart, edited.GetPatternDefinitionAt(0).OffsetY, 6);
            Assert.Equal("1:7", document.Database.Cannoscale);
        }
    }
}
