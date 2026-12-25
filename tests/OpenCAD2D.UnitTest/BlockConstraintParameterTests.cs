using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>BCPARAMETER of the Block Editor: constraint parameters made, shown, changed and set on a block reference.</summary>
    public class BlockConstraintParameterTests
    {
        /// <summary>
        /// A block PLATE, a closed polyline 100 by 50 whose sides are held level and upright, a circle of radius 10 and two
        /// lines from (200, 0), open in the Block Editor.
        /// </summary>
        private static CadCommandSession Plate(out CadDocument document)
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord
            {
                Name = "PLATE",
                Origin = new GeoPoint3(0, 0, 0),
                Units = DxfUnits.Millimeters,
            };
            database.BlockTable.Add(block);
            var outline = new DxfPolyline { Closed = true };
            outline.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            outline.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            outline.AddVertexAt(2, new GeoPoint2(100, 50), 0, 0, 0);
            outline.AddVertexAt(3, new GeoPoint2(0, 50), 0, 0, 0);
            block.AppendEntity(outline);
            block.AppendEntity(new DxfCircle(new GeoPoint3(50, 25, 0), GeoVector3.ZAxis, 10));
            block.AppendEntity(new DxfLine(new GeoPoint3(200, 0, 0), new GeoPoint3(300, 0, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(200, 0, 0), new GeoPoint3(270, 70, 0)));

            for (int i = 0; i < 4; i++)
            {
                block.AddGeometricConstraint(
                    i % 2 == 0 ? DxfGeometricConstraintType.Horizontal : DxfGeometricConstraintType.Vertical,
                    DxfConstraintReference.Segment(outline, i)
                );
            }

            document = CadDocument.From(database, "plate.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, "-BEDIT", "PLATE");
        }

        private static DxfBlockTableRecord Block(CadDocument document) => document.Database.BlockTable["PLATE"];

        private static DxfBlockConstraintParameter Only(CadDocument document) =>
            Assert.Single(Block(document).ConstraintParameters);

        private static DxfPolyline Outline(CadDocument document) => Block(document).OfType<DxfPolyline>().Single();

        private static string Said(CadCommandSession session) => string.Join("\n", session.History);

        // Width between the lower corners, the dimension line 20 below.
        private static CadCommandSession Width(out CadDocument document, object value = null)
        {
            CadCommandSession session = Plate(out document);
            return Run(session, "BCPARAMETER", "Linear", P(0, 0), P(100, 0), "50,-20", Enter, value ?? Enter);
        }

        [Fact]
        public void ALinearParameter_IsHorizontalFromWhereItsLineStands_WithOneGripAndTheNameD1()
        {
            CadCommandSession session = Width(out CadDocument document);

            DxfBlockConstraintParameter made = Only(document);
            Assert.Equal(DxfConstraintParameterType.Horizontal, made.Type);
            Assert.Equal("d1", made.Name);
            Assert.Equal(100.0, made.Distance, 9);
            Assert.Equal(1, made.Grips);
            Assert.Equal(-20.0, made.LabelOffset, 9);
            Assert.Contains(
                "Enter an option [Linear/Horizontal/Vertical/Aligned/ANgular/Radius/Diameter/Convert] <Linear>:",
                Said(session)
            );
            Assert.Contains("Enter number of grips [0/1/2] <1>:", Said(session));
            Assert.Contains("Enter value or name and value <d1=100>:", Said(session));

            Run(session, "UNDO", "1");
            Assert.Empty(Block(document).ConstraintParameters);
        }

        [Fact]
        public void ANameAndValueTyped_NameTheParameter_AndMoveTheBlocksOwnSide()
        {
            Width(out CadDocument document, "Width=150");

            DxfBlockConstraintParameter made = Only(document);
            Assert.Equal("Width", made.Name);
            Assert.Equal(150.0, made.Distance, 9);
            Assert.Equal(150.0, Outline(document).GetPoint2dAt(1).X, 9);
            Assert.Equal(150.0, Outline(document).GetPoint2dAt(2).X, 9);
        }

        [Fact]
        public void ARefusal_IsSaidInWords_AndNothingIsWritten()
        {
            CadCommandSession session = Width(out CadDocument document);
            int vertices = Block(document).GeometricConstraints.Count;

            // The distance is fixed already.
            Run(session, "BCPARAMETER", "Horizontal", P(0, 50), P(100, 50), "50,70", Enter, Enter);

            Assert.Single(Block(document).ConstraintParameters);
            Assert.Equal(vertices, Block(document).GeometricConstraints.Count);
            Assert.Contains("over-constrain", Said(session));
            Assert.DoesNotContain("Parameter name", Said(session));
        }

        [Fact]
        public void AValueThatCannotBeMet_LeavesNoParameterBehind()
        {
            CadCommandSession session = Plate(out CadDocument document);

            Run(session, "BCPARAMETER", "Horizontal", P(0, 0), P(100, 0), "50,-20", Enter, "d1=nothing*2");

            Assert.Empty(Block(document).ConstraintParameters);
        }

        [Theory]
        [InlineData("Vertical", DxfConstraintParameterType.Vertical, 50.0)]
        [InlineData("Aligned", DxfConstraintParameterType.Aligned, 50.0)]
        public void TheSideOfThePolylinePickedAsAnObject_IsMeasured(
            string kind,
            DxfConstraintParameterType type,
            double value
        )
        {
            CadCommandSession session = Plate(out CadDocument document);

            Run(session, "BCPARAMETER", kind, "Object", P(100, 25), "120,25", "2", Enter);

            DxfBlockConstraintParameter made = Only(document);
            Assert.Equal(type, made.Type);
            Assert.Equal(value, made.Distance, 9);
            Assert.Equal(2, made.Grips);
        }

        [Theory]
        [InlineData("Radius", DxfConstraintParameterType.Radial, "rad1", 10.0)]
        [InlineData("Diameter", DxfConstraintParameterType.Diametric, "dia1", 20.0)]
        public void ACircle_IsGivenARadiusOrADiameter(
            string kind,
            DxfConstraintParameterType type,
            string name,
            double value
        )
        {
            CadCommandSession session = Plate(out CadDocument document);

            Run(session, "BCPARAMETER", kind, P(60, 25), "75,40", Enter, Enter);

            DxfBlockConstraintParameter made = Only(document);
            Assert.Equal(type, made.Type);
            Assert.Equal(name, made.Name);
            Assert.Equal(value, made.Distance, 9);
        }

        [Fact]
        public void TwoLinesMeetingAtAnEnd_AreGivenTheirAngle()
        {
            CadCommandSession session = Plate(out CadDocument document);

            Run(session, "BCPARAMETER", "ANgular", P(290, 0), P(260, 60), "250,20", Enter, Enter);

            DxfBlockConstraintParameter made = Only(document);
            Assert.Equal(DxfConstraintParameterType.Angular, made.Type);
            Assert.Equal("ang1", made.Name);
            Assert.Equal(Math.PI / 4.0, made.Distance, 9);
        }

        [Fact]
        public void AnAnglesValueSet_IsGivenInProperties_InDegrees()
        {
            CadCommandSession session = Plate(out CadDocument document);
            Run(session, "BCPARAMETER", "ANgular", P(290, 0), P(260, 60), "250,20", Enter, Enter);
            string handle = Only(document).Handle;

            CadEditResult listed = CadBlockAuthoring.SetProperty(document, handle, "Angle type", "List");
            CadEditResult values = CadBlockAuthoring.SetProperty(document, handle, "Angle value list", "30,45,60");

            Assert.True(listed.Succeeded, listed.Message);
            Assert.True(values.Succeeded, values.Message);
            DxfBlockConstraintParameter made = Only(document);
            Assert.Equal(Math.PI / 4.0, made.Distance, 9);
            Assert.Equal(
                new[] { 30.0, 45.0, 60.0 },
                made.ValueSet.Values.Select(v => Math.Round(v * 180 / Math.PI, 9))
            );
            Assert.True(CadBlockAuthoring.SetProperty(document, handle, "Angle type", "None").Succeeded);
            CadEditResult steps = CadBlockAuthoring.SetProperty(document, handle, "Angle type", "Increment");
            Assert.True(steps.Succeeded, steps.Message);
            Assert.Equal(Math.PI / 12.0, Only(document).ValueSet.Increment, 9);
        }

        [Fact]
        public void Convert_AndAPointWithALine_AreRefusedByName()
        {
            CadCommandSession session = Plate(out CadDocument document);

            Run(session, "BCPARAMETER", "Convert");
            Run(session, "BCPARAMETER", "Aligned", "2Lines");

            Assert.Empty(Block(document).ConstraintParameters);
            Assert.Contains("0 dimensional constraints converted.", Said(session));
            Assert.Contains("two lines cannot be written yet", Said(session));
        }

        [Fact]
        public void TheEditorDrawsTheParameterAsADimension_AndItsPropertiesAreChanged()
        {
            CadCommandSession session = Width(out CadDocument document);
            CadAuthoringElement element = Assert.Single(document.BlockEditor.Elements);
            CadAuthoringGlyph glyph = Assert.Single(document.BlockEditor.Glyphs);

            Assert.Equal("Horizontal constraint parameter", element.TypeName);
            Assert.Equal("d1=100", glyph.Label);
            Assert.Equal(-20.0, glyph.LabelAt.Value.Y, 9);

            CadEditResult set = CadBlockAuthoring.SetProperty(document, element.Handle, "Expression", "120");
            Assert.True(set.Succeeded, set.Message);
            Assert.Equal(120.0, Outline(document).GetPoint2dAt(1).X, 9);

            Assert.True(CadBlockAuthoring.SetProperty(document, element.Handle, "Name", "Width").Succeeded);
            Assert.True(CadBlockAuthoring.SetProperty(document, element.Handle, "Description", "Across").Succeeded);
            Assert.True(CadBlockAuthoring.SetProperty(document, element.Handle, "Number of grips", "2").Succeeded);
            Assert.True(CadBlockAuthoring.SetProperty(document, element.Handle, "Dist type", "List").Succeeded);
            Assert.True(
                CadBlockAuthoring.SetProperty(document, element.Handle, "Dist value list", "100,120,150").Succeeded
            );

            DxfBlockConstraintParameter made = Only(document);
            Assert.Equal("Width", made.Name);
            Assert.Equal("Across", made.Description);
            Assert.Equal(2, made.Grips);
            Assert.Equal(new[] { 100.0, 120.0, 150.0 }, made.ValueSet.Values);
            Assert.False(CadBlockAuthoring.SetProperty(document, element.Handle, "Number of grips", "5").Succeeded);
        }

        [Fact]
        public void AParameterIsNotMoved_AndEraseTakesItOut_WhichUndoBringsBack()
        {
            CadCommandSession session = Width(out CadDocument document);
            string handle = Assert.Single(document.BlockEditor.Elements).Handle;

            document.Selection.Set(new[] { handle });
            Run(session, "MOVE", "0,0", "0,5");
            Assert.Equal(0.0, Only(document).BasePoint.Y, 9);

            document.Selection.Set(new[] { handle });
            Run(session, "ERASE");
            Assert.Empty(Block(document).ConstraintParameters);
            Assert.Equal(
                4,
                Block(document).GeometricConstraints.Count(g => g.Type != DxfGeometricConstraintType.Coincident)
            );

            Run(session, "UNDO", "1");
            Assert.Single(Block(document).ConstraintParameters);
        }

        [Fact]
        public void TheParametersManagerListsThem_AndChangesTheBlocksOwn()
        {
            CadCommandSession session = Width(out CadDocument document);

            Run(session, "-PARAMETERS", "New", "Gap", "10");
            Run(session, "-PARAMETERS", "Edit", "d1", "Gap*12");

            Assert.Equal("Gap", Assert.Single(Block(document).UserParameters).Name);
            Assert.Equal(120.0, Outline(document).GetPoint2dAt(1).X, 9);
            Assert.Equal(new[] { "d1", "Gap" }, CadParameters.Rows(document).Select(r => r.Name).ToArray());

            // A user parameter is no glyph of the editor.
            Assert.Single(document.BlockEditor.Elements);

            Run(session, "-PARAMETERS", "Rename", "Gap", "Step");
            Assert.Equal("Step*12", Only(document).Expression);
            Run(session, "-PARAMETERS", "Delete", "Step");
            Assert.Empty(Block(document).UserParameters);
            Assert.Equal(120.0, Only(document).Distance, 9);
        }

        [Fact]
        public void UserParametersAlone_AreListedByTheParametersManager()
        {
            CadCommandSession session = Plate(out CadDocument document);
            Block(document).AddUserParameter("Label", DxfUserParameterType.Text, "A1");

            Assert.True(CadParameters.New(document, "Gap", "10").Succeeded);

            Assert.Equal(new[] { "Gap", "Label" }, CadParameters.Rows(document).Select(r => r.Name).ToArray());

            // A constraint command of the editor writes through the library, which keeps the text parameter.
            Run(session, "GCHORIZONTAL", P(250, 0));
            Assert.Equal(2, Block(document).UserParameters.Count);
            Assert.Equal(
                DxfGeometricConstraintType.Horizontal,
                Assert.Single(Block(document).GeometricConstraints, g => g.On[0].Entity is DxfLine).Type
            );
        }

        [Fact]
        public void AReferenceOfTheBlock_TakesItsValue_AndTheGeometryFollows()
        {
            CadCommandSession session = Width(out CadDocument document);
            Run(session, "BCPARAMETER", "Vertical", P(100, 0), P(100, 50), "120,25", Enter, Enter);
            Run(session, "BCLOSE", "Save");
            Run(session, "-INSERT", "PLATE", "0,0", "1", "1", "0");
            DxfBlockReference insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();

            foreach (string name in new[] { "d1", "d2" })
            {
                Assert.Contains(insert.DynamicBlockReferencePropertyCollection, p => p.PropertyName == name);
            }

            CadEditResult set = CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "d1", "150");
            Assert.True(set.Succeeded, set.Message);
            insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            DxfPolyline drawn = insert.BlockTableRecord.OfType<DxfPolyline>().Single();
            Assert.Equal(150.0, drawn.GetPoint2dAt(1).X, 9);
        }

        [Theory]
        [InlineData("Linear")]
        [InlineData("ANgular")]
        public void ConstraintCommandsAfterAParameter_LeaveItDriving(string first)
        {
            CadCommandSession session = Width(out CadDocument document);

            if (first == "ANgular")
            {
                Run(session, "BCPARAMETER", "ANgular", P(290, 0), P(260, 60), "250,20", Enter, Enter);
            }

            Run(session, "GCHORIZONTAL", P(250, 0));
            Assert.Single(Block(document).GeometricConstraints, g => g.On[0].Entity is DxfLine);
            Run(session, "BCLOSE", "Save");
            Run(session, "-INSERT", "PLATE", "0,0", "1", "1", "0");
            DxfBlockReference insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();

            CadEditResult set = CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "d1", "150");

            Assert.True(set.Succeeded, set.Message + " " + Said(session));
            insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            Assert.Equal(150.0, insert.BlockTableRecord.OfType<DxfPolyline>().Single().GetPoint2dAt(1).X, 9);
        }

        [Fact]
        public void TheReference_ShowsTheValueSet_HasGripsThatSolve_AndResets()
        {
            CadCommandSession session = Width(out CadDocument document);
            string handle = Assert.Single(document.BlockEditor.Elements).Handle;
            Assert.True(CadBlockAuthoring.SetProperty(document, handle, "Number of grips", "2").Succeeded);
            Assert.Equal(2, Only(document).Grips);
            handle = Assert.Single(document.BlockEditor.Elements).Handle;
            CadBlockAuthoring.SetProperty(document, handle, "Dist type", "List");
            CadBlockAuthoring.SetProperty(document, handle, "Dist value list", "100,120,150");
            Run(session, "BCLOSE", "Save");
            Run(session, "-INSERT", "PLATE", "0,0", "1", "1", "0");
            DxfBlockReference insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();

            // Typed in Properties, a value is taken to the list.
            CadPropertyRow row = CadDynamicBlocks.CustomRows(insert, a => a.ToString()).Single(r => r.Label == "d1");
            Assert.False(row.IsReadOnly);
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "d1", "144").Succeeded);
            insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            Assert.Equal(150.0, insert.BlockTableRecord.OfType<DxfPolyline>().Single().GetPoint2dAt(1).X, 9);
            Assert.True(CadDynamicBlocks.ResetBlock(document, new[] { insert.Handle }).Succeeded);
            insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();

            List<CadGrip> grips = CadGrips.Of(insert).Where(g => g.Kind == CadGripKind.CustomLinear).ToList();
            // The library gives the grip at the end point, the base point's not yet.
            CadGrip end = Assert.Single(grips);
            Assert.Equal(100.0, end.Point.X, 9);
            CadEditResult dragged = document.GripDrag(insert.Handle, end.Index, new GeoPoint2(121, end.Point.Y));
            Assert.True(dragged.Succeeded, dragged.Message);
            insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            Assert.Equal(120.0, insert.BlockTableRecord.OfType<DxfPolyline>().Single().GetPoint2dAt(1).X, 9);

            Assert.True(CadDynamicBlocks.ResetBlock(document, new[] { insert.Handle }).Succeeded);
            insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            Assert.Equal(
                100.0,
                (double)insert.DynamicBlockReferencePropertyCollection.First(p => p.PropertyName == "d1").Value,
                9
            );
        }
    }
}
