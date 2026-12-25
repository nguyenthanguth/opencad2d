using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A negative distance, a dimensional constraint deleted or left behind beside parameters, a parameter the constraints fix
    /// already, and an attribute's tag as a parameter's new name.
    /// </summary>
    public class BlockConstraintReviewTests
    {
        /// <summary>A block PLATE, a rectangle of 100 by 50 with level and upright sides, open in the Block Editor with
        /// Wide=100 between its upper corners and High=50 as a constraint parameter; an attribute MARK and a user parameter
        /// Gap.</summary>
        private static CadCommandSession Plate(out CadDocument document)
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord { Name = "PLATE", Units = DxfUnits.Millimeters };
            database.BlockTable.Add(block);
            var outline = new DxfPolyline { Closed = true };
            outline.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            outline.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            outline.AddVertexAt(2, new GeoPoint2(100, 50), 0, 0, 0);
            outline.AddVertexAt(3, new GeoPoint2(0, 50), 0, 0, 0);
            block.AppendEntity(outline);

            for (int i = 0; i < 4; i++)
            {
                block.AddGeometricConstraint(
                    i % 2 == 0 ? DxfGeometricConstraintType.Horizontal : DxfGeometricConstraintType.Vertical,
                    DxfConstraintReference.Segment(outline, i)
                );
            }

            block.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "MARK",
                    Prompt = "p",
                    TextString = "A",
                    Position = new GeoPoint3(10, 10, 0),
                }
            );
            document = CadDocument.From(database, "plate.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-BEDIT", "PLATE");
            Run(session, "DIMCONSTRAINT", "Horizontal", P(0, 50), P(100, 50), "50,70", "Wide=100");
            Run(session, "BCPARAMETER", "Vertical", P(0, 1), P(0, 48), "-20,25", Enter, "High=50");
            return Run(session, "ZOOM", "E", "-PARAMETERS", "New", "Gap", "10");
        }

        private static DxfBlockTableRecord Block(CadDocument document) => document.Database.BlockTable["PLATE"];

        private static DxfRotatedDimension Wide(CadDocument document) =>
            Assert.Single(Block(document).OfType<DxfRotatedDimension>());

        // AutoCAD 2021, d1 of a line from (0, 0) to (100, 0) set to -5: the line is 5 long to the same side, the words d1=-5.
        [Fact]
        public void ANegativeDistance_IsItsLength_ToTheSideItWas()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", "0,0", "100,0", Enter, "ZOOM", "E");
            Run(session, "DIMCONSTRAINT", "Horizontal", P(0, 0), P(100, 0), "50,20", Enter);

            Run(session, "-PARAMETERS", "Edit", "d1", "-5");

            DxfLine line = document.Database.ModelSpace.OfType<DxfLine>().Single();
            Assert.Equal(5.0, line.EndPoint.X - line.StartPoint.X, 6);
            Assert.StartsWith(
                "d1=-5",
                document.Database.ModelSpace.OfType<DxfRotatedDimension>().Single().DimensionText
            );
        }

        [Fact]
        public void ADimensionalConstraintBesideAParameter_IsDeletedFromTheParametersManager()
        {
            CadCommandSession session = Plate(out CadDocument document);

            CadEditResult deleted = CadParameters.Delete(document, "Wide");

            Assert.True(deleted.Succeeded, deleted.Message);
            Assert.Empty(Block(document).OfType<DxfDimension>());
            Assert.DoesNotContain(CadParameters.Rows(document), r => r.Name == "Wide");
            Run(session, "UNDO", "1");
            Assert.StartsWith("Wide=100", Wide(document).DimensionText);
        }

        [Fact]
        public void AConstraintParameterSetByEditDynamicBlock_DrawsTheDimensionsBesideItAgain()
        {
            CadCommandSession session = Plate(out CadDocument document);
            Run(session, "BCLOSE", "Save");

            CadDynamicBlockMaker.Edit(
                document,
                "PLATE",
                "[{\"op\":\"change\",\"name\":\"High\",\"expression\":\"80\"}]"
            );

            Assert.Equal(80.0, Wide(document).XLine1Point.Y, 6);
            Assert.Equal(80.0, Wide(document).XLine2Point.Y, 6);
        }

        [Fact]
        public void AUserParameterRenamedByEditDynamicBlock_KeepsItsValue_AndTakesNoNameAnAttributeHas()
        {
            CadCommandSession session = Plate(out CadDocument document);
            Run(session, "BCLOSE", "Save");
            CadDynamicBlockMaker.Edit(document, "PLATE", "[{\"op\":\"change\",\"name\":\"Gap\",\"rename\":\"Step\"}]");
            Assert.Equal(10.0, System.Convert.ToDouble(Assert.Single(Block(document).UserParameters).Value), 6);

            var refused = Record.Exception(() =>
                CadDynamicBlockMaker.Edit(
                    document,
                    "PLATE",
                    "[{\"op\":\"change\",\"name\":\"Step\",\"rename\":\"Mark\"}]"
                )
            );

            Assert.Contains("A parameter with that name already exists in the block.", refused?.Message);
            Assert.Equal("Step", Assert.Single(Block(document).UserParameters).Name);
        }

        // No value or name helps where the points are fixed already, so the command ends as before and asks nothing more.
        [Fact]
        public void AParameterTheConstraintsFixAlready_EndsTheCommand()
        {
            CadCommandSession session = Plate(out CadDocument document);

            Run(session, "BCPARAMETER", "Horizontal", P(0, 0), P(100, 0), "50,-20", Enter, "Width=100");

            Assert.Contains(session.History, h => h.Contains("over-constrain"));
            Assert.False(session.IsRunning);
            Assert.Single(Block(document).ConstraintParameters);
        }
    }
}
