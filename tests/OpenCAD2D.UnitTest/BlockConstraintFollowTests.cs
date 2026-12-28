using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What an edit in the Block Editor does to the constraints of the block, and to the parameters that measure what it edits.</summary>
    public class BlockConstraintFollowTests
    {
        /// <summary>
        /// A block PLATE, 100 by 50, open in the Block Editor: a closed polyline, or four lines joined at their ends, the
        /// sides held level and upright, and a circle of radius 10 inside.
        /// </summary>
        private static CadCommandSession Plate(bool lines, out CadDocument document, bool parameter = true)
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord { Name = "PLATE", Units = DxfUnits.Millimeters };
            database.BlockTable.Add(block);
            GeoPoint2[] corners =
            {
                new GeoPoint2(0, 0),
                new GeoPoint2(100, 0),
                new GeoPoint2(100, 50),
                new GeoPoint2(0, 50),
            };
            DxfGeometricConstraintType Held(int i) =>
                i % 2 == 0 ? DxfGeometricConstraintType.Horizontal : DxfGeometricConstraintType.Vertical;

            if (lines)
            {
                DxfLine[] sides = Enumerable
                    .Range(0, 4)
                    .Select(i => new DxfLine(
                        new GeoPoint3(corners[i].X, corners[i].Y, 0),
                        new GeoPoint3(corners[(i + 1) % 4].X, corners[(i + 1) % 4].Y, 0)
                    ))
                    .ToArray();
                Array.ForEach(sides, s => block.AppendEntity(s));

                for (int i = 0; i < 4; i++)
                {
                    block.AddGeometricConstraint(
                        DxfGeometricConstraintType.Coincident,
                        DxfConstraintReference.EndOf(sides[i]),
                        DxfConstraintReference.StartOf(sides[(i + 1) % 4])
                    );
                    block.AddGeometricConstraint(Held(i), DxfConstraintReference.Object(sides[i]));
                }
            }
            else
            {
                var outline = new DxfPolyline { Closed = true };

                for (int i = 0; i < 4; i++)
                {
                    outline.AddVertexAt(i, corners[i], 0, 0, 0);
                }

                block.AppendEntity(outline);

                for (int i = 0; i < 4; i++)
                {
                    block.AddGeometricConstraint(Held(i), DxfConstraintReference.Segment(outline, i));
                }
            }

            block.AppendEntity(new DxfCircle(new GeoPoint3(50, 25, 0), GeoVector3.ZAxis, 10));
            document = CadDocument.From(database, "plate.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-BEDIT", "PLATE");

            if (parameter)
            {
                Run(session, "BCPARAMETER", "Horizontal", P(0, 0), P(100, 0), "50,-20", Enter, "Width=100");
            }

            return session;
        }

        private static DxfBlockTableRecord Block(CadDocument document) => document.Database.BlockTable["PLATE"];

        private static string Said(CadCommandSession session) => string.Join("\n", session.History);

        private static string Written(double value) =>
            (Math.Round(value, 6) + 0.0).ToString(System.Globalization.CultureInfo.InvariantCulture);

        // The corners of the polyline, or the two ends of each line, as 0,0 100,0 ...
        private static string Corners(DxfBlockTableRecord block)
        {
            DxfPolyline outline = block.OfType<DxfPolyline>().SingleOrDefault();
            return string.Join(
                " ",
                outline != null
                    ? Enumerable
                        .Range(0, outline.NumberOfVertices)
                        .Select(outline.GetPoint2dAt)
                        .Select(p => Written(p.X) + "," + Written(p.Y))
                    : block
                        .OfType<DxfLine>()
                        .Select(l =>
                            Written(l.StartPoint.X)
                            + ","
                            + Written(l.StartPoint.Y)
                            + ">"
                            + Written(l.EndPoint.X)
                            + ","
                            + Written(l.EndPoint.Y)
                        )
            );
        }

        // The base and the end of the block's one parameter.
        private static string Measured(CadDocument document)
        {
            DxfBlockConstraintParameter made = Assert.Single(Block(document).ConstraintParameters);
            return string.Join(
                " ",
                new[] { made.BasePoint, made.EndPoint }.Select(p => Written(p.X) + "," + Written(p.Y))
            );
        }

        // The block saved and placed, and its Width set to 150 on the INSERT: what the INSERT draws.
        private static string SetTo150(CadCommandSession session, CadDocument document)
        {
            Run(session, "BCLOSE", "Save");
            Run(session, "-INSERT", "PLATE", "500,0", "1", "1", "0");
            DxfBlockReference insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();

            // The grip stands at the end of the parameter, wherever the edit took that.
            DxfBlockConstraintParameter width = Block(document).ConstraintParameters.Single();
            GeoPoint3 grip = Assert.Single(insert.GetDynamicGrips()).Position;
            Assert.Equal(500.0 + width.EndPoint.X, grip.X, 6);
            Assert.Equal(width.EndPoint.Y, grip.Y, 6);

            CadEditResult set = CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "Width", "150");
            Assert.True(set.Succeeded, set.Message);
            return Corners(document.Database.ModelSpace.OfType<DxfBlockReference>().Single().BlockTableRecord);
        }

        [Fact]
        public void APolylineMoved_TakesItsParameterWithIt_AndTheValueIsStillSet()
        {
            CadCommandSession session = Plate(false, out CadDocument document);

            Run(session, "MOVE", P(50, 0), Enter, "0,0", "10,5");

            Assert.Equal("10,5 110,5 110,55 10,55", Corners(Block(document)));
            Assert.Equal("10,5 110,5", Measured(document));

            Run(session, "UNDO", "1");
            Assert.Equal("0,0 100,0", Measured(document));
            Run(session, "REDO");
            Assert.Equal("10,5 110,5", Measured(document));
            Assert.Equal("10,5 160,5 160,55 10,55", SetTo150(session, document));
        }

        [Fact]
        public void EverythingMoved_TheParameterToo_SaysNothing()
        {
            CadCommandSession session = Plate(false, out CadDocument document);

            Run(session, "MOVE", "ALL", Enter, "0,0", "10,5");

            Assert.Equal("10,5 110,5", Measured(document));
            Assert.DoesNotContain("not moved apart", Said(session));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void OneOfFourLinesMoved_TheOthersFollow(bool parameter)
        {
            CadCommandSession session = Plate(true, out CadDocument document, parameter);

            Run(session, "MOVE", P(50, 0), Enter, "0,0", "10,5");

            string[] lines = Corners(Block(document)).Split(' ');
            Assert.Equal("10,5>110,5", lines[0]);

            for (int i = 0; i < 4; i++)
            {
                Assert.Equal(lines[i].Split('>')[1], lines[(i + 1) % 4].Split('>')[0]);
            }

            if (parameter)
            {
                Assert.Equal("10,5 110,5", Measured(document));
                Assert.StartsWith("10,5>160,5 160,5>160,", SetTo150(session, document));
            }

            Assert.Equal(
                "0,0>100,0 100,0>100,50 100,50>0,50 0,50>0,0",
                Corners(Block(Undone(session, document, parameter ? 3 : 1)))
            );
        }

        private static CadDocument Undone(CadCommandSession session, CadDocument document, int steps)
        {
            for (int i = 0; i < steps && document.CanUndo; i++)
            {
                Run(session, "UNDO", "1");
            }

            return document;
        }

        [Fact]
        public void ASideStretched_KeepsTheWidthItsParameterGives()
        {
            CadCommandSession session = Plate(false, out CadDocument document);

            Run(session, "STRETCH", "C", "120,-10", "80,60", Enter, "0,0", "20,0");

            Assert.Equal("20,0 120,0 120,50 20,50", Corners(Block(document)));
            Assert.Equal("20,0 120,0", Measured(document));
            Assert.Equal("20,0 170,0 170,50 20,50", SetTo150(session, document));
        }

        [Theory]
        [InlineData("ERASE")]
        [InlineData("EXPLODE")]
        public void TheMeasuredPolylineGone_TakesItsParameterWithIt_AndSaysSo(string command)
        {
            CadCommandSession session = Plate(false, out CadDocument document);
            int held = Block(document).GeometricConstraints.Count;

            Run(session, command, P(50, 50), Enter);

            Assert.Empty(Block(document).ConstraintParameters);
            Assert.Empty(Block(document).GeometricConstraints);
            Assert.Contains("Width", session.History.Last(h => h.Contains("onstraint parameter")));

            Run(session, "UNDO", "1");
            Assert.Equal("0,0 100,0", Measured(document));
            Assert.Equal(held, Block(document).GeometricConstraints.Count);
        }

        [Fact]
        public void ACornerFixed_StaysWhereItIs_WhenTheOutlineIsMoved()
        {
            CadCommandSession session = Plate(false, out CadDocument document);
            DxfPolyline outline = Block(document).OfType<DxfPolyline>().Single();
            Block(document)
                .AddGeometricConstraint(DxfGeometricConstraintType.Fix, DxfConstraintReference.Vertex(outline, 0));

            Run(session, "MOVE", P(50, 0), Enter, "0,0", "10,5");

            Assert.StartsWith("0,0 100,0 100,", Corners(Block(document)));
            Assert.Equal("0,0 100,0", Measured(document));
            Assert.StartsWith("0,0 150,0 150,", SetTo150(session, document));
        }

        [Fact]
        public void AnEditThatGivesASideACurve_IsTakenBack_WithTheParameterAsItWas()
        {
            CadCommandSession session = Plate(false, out CadDocument document);
            DxfPolyline outline = Block(document).OfType<DxfPolyline>().Single();

            CadEditResult bent = document.ApplyEdit(
                "BEND",
                new[] { new CadEditRecord(CadEditRecordKind.Reshaped, outline.Handle) },
                s => Block(document).OfType<DxfPolyline>().Single().SetBulgeAt(0, 0.5)
            );

            Assert.False(bent.Succeeded);
            Assert.Equal(0.0, Block(document).OfType<DxfPolyline>().Single().GetBulgeAt(0));
            Assert.Equal("0,0 100,0", Measured(document));
            Assert.Equal("0,0 150,0 150,50 0,50", SetTo150(session, document));
        }

        /// <summary>
        /// A radius, a diameter, a slanting length and an angle, each moved with what it measures: its points go with it as far,
        /// and its value is still set. The turned corner of the angle stands at (200, 0), between a level line and one at 45.
        /// </summary>
        [Theory]
        [InlineData(DxfConstraintParameterType.Radial, "15")]
        [InlineData(DxfConstraintParameterType.Diametric, "30")]
        [InlineData(DxfConstraintParameterType.Aligned, "80")]
        [InlineData(DxfConstraintParameterType.Angular, "60")]
        public void AParameterOfEachKind_GoesWithItsGeometry(DxfConstraintParameterType type, string value)
        {
            CadCommandSession session = Plate(false, out CadDocument document, false);
            DxfBlockTableRecord block = Block(document);
            var level = new DxfLine(new GeoPoint3(200, 0, 0), new GeoPoint3(300, 0, 0));
            var slanting = new DxfLine(new GeoPoint3(200, 0, 0), new GeoPoint3(270, 70, 0));
            block.AppendEntity(level);
            block.AppendEntity(slanting);
            DxfConstraintReference corner = DxfConstraintReference.StartOf(level);
            block.AddGeometricConstraint(
                DxfGeometricConstraintType.Coincident,
                corner,
                DxfConstraintReference.StartOf(slanting)
            );
            block.AddGeometricConstraint(DxfGeometricConstraintType.Horizontal, DxfConstraintReference.Object(level));
            DxfConstraintReference tip = DxfConstraintReference.EndOf(slanting);
            DxfConstraintReference circle = DxfConstraintReference.Object(block.OfType<DxfCircle>().Single());
            DxfBlockConstraintParameter made =
                type == DxfConstraintParameterType.Radial ? block.AddRadialConstraintParameter("K", "", circle, 20)
                : type == DxfConstraintParameterType.Diametric
                    ? block.AddDiametricConstraintParameter("K", "", circle, 20)
                : type == DxfConstraintParameterType.Aligned
                    ? block.AddAlignedConstraintParameter("K", "", DxfConstraintReference.StartOf(slanting), tip, 20)
                : block.AddAngularConstraintParameter("K", "", corner, DxfConstraintReference.EndOf(level), tip, 40);

            Run(session, "MOVE", "ALL", Enter, "0,0", "10,5");

            DxfBlockConstraintParameter moved = Assert.Single(Block(document).ConstraintParameters);
            var by = new GeoVector3(10, 5, 0);
            Assert.True(moved.BasePoint.DistanceTo(made.BasePoint + by) < 1E-6, moved.BasePoint.ToString());
            Assert.True(moved.EndPoint.DistanceTo(made.EndPoint + by) < 1E-6, moved.EndPoint.ToString());
            Assert.Equal(made.LabelOffset, moved.LabelOffset, 6);

            if (made.Vertex.HasValue)
            {
                Assert.True(moved.Vertex.Value.DistanceTo(made.Vertex.Value + by) < 1E-6, moved.Vertex.ToString());
            }

            Run(session, "BCLOSE", "Save");
            Run(session, "-INSERT", "PLATE", "0,0", "1", "1", "0");
            DxfBlockReference insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            Assert.True(Assert.Single(insert.GetDynamicGrips()).Position.DistanceTo(moved.EndPoint) < 1E-6);
            CadEditResult set = CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "K", value);
            Assert.True(set.Succeeded, set.Message);
        }

        [Fact]
        public void ABlockDefinedAgain_IsPlain_AndItsInsertsDrawTheNewObjects()
        {
            CadCommandSession session = Plate(false, out CadDocument document);
            SetTo150(session, document);
            Run(session, "CIRCLE", "0,0", "5");

            Run(session, "-BLOCK", "PLATE", "Yes", "0,0", P(5, 0), Enter);

            DxfBlockReference insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            Assert.False(Block(document).IsDynamicBlock);
            Assert.Empty(Block(document).ConstraintParameters);
            Assert.Empty(Block(document).GeometricConstraints);
            Assert.Equal("PLATE", insert.Name);
            Assert.Equal(5.0, Assert.IsType<DxfCircle>(Assert.Single(insert.BlockTableRecord)).Radius);

            Run(session, "UNDO", "1");
            Assert.Single(Block(document).ConstraintParameters);
            Assert.Equal(
                "0,0 150,0 150,50 0,50",
                Corners(document.Database.ModelSpace.OfType<DxfBlockReference>().Single().BlockTableRecord)
            );
        }

        [Fact]
        public void ABlockDefinedAgainFromAnInsertOfItself_IsRefused()
        {
            CadCommandSession session = Plate(false, out CadDocument document);
            SetTo150(session, document);

            Run(session, "-BLOCK", "PLATE", "Yes", "0,0", "ALL", Enter);

            Assert.Contains("Block \"PLATE\" references itself.", Said(session));
            Assert.Single(Block(document).ConstraintParameters);
        }

        [Fact]
        public void DelConstraint_InABlockWithAParameter_TakesOutWhatHoldsTheObject()
        {
            CadCommandSession session = Plate(true, out CadDocument document);

            Run(session, "DELCONSTRAINT", P(50, 50), Enter);

            // The upper side: its two joints and what held it level.
            Assert.Equal(5, Block(document).GeometricConstraints.Count);
            Assert.Equal("0,0 100,0", Measured(document));
            Assert.Contains("3 constraint(s) removed", Said(session));

            Run(session, "UNDO", "1");
            Assert.Equal(8, Block(document).GeometricConstraints.Count);

            Run(session, "DELCONSTRAINT", P(0, 25), Enter);
            Assert.Empty(Block(document).ConstraintParameters);
        }

        [Fact]
        public void AnIconOfAConstraintBar_IsDeleted_InABlockWithAParameter()
        {
            Plate(true, out CadDocument document);
            CadSpace space = document.BlockEditor.Space;
            int level = CadConstraints
                .Open(document, space)
                .Set.Geometric.FindIndex(g => g.Kind == CadGeoKind.Horizontal);

            CadEditResult deleted = document.ConstraintBars.Delete(space, level);

            Assert.True(deleted.Succeeded, deleted.Message);
            Assert.Equal(7, Block(document).GeometricConstraints.Count);
            Assert.Equal(
                1,
                Block(document).GeometricConstraints.Count(g => g.Type == DxfGeometricConstraintType.Horizontal)
            );
            Assert.Equal("0,0 100,0", Measured(document));
        }

        [Fact]
        public void ADimensionalConstraint_IsRefusedInABlockWithAParameter_InWordsThatSayWhatToUse()
        {
            CadCommandSession session = Plate(true, out CadDocument document);

            Run(session, "DIMCONSTRAINT", "Vertical", P(0, 0), P(0, 50), "-20,25", Enter);

            Assert.Contains("BCPARAMETER", session.History.Last(h => h.Contains("This block has")));
            Assert.Equal("0,0 100,0", Measured(document));
        }

        /// <summary>PLATE saved, placed at (500, 0), and open in place through REFEDIT.</summary>
        private static CadCommandSession InPlace(out CadDocument document, bool parameter)
        {
            CadCommandSession session = Plate(true, out document, parameter);
            Run(session, "BSAVE");
            Run(session, "BCLOSE");
            Run(session, "-INSERT", "PLATE", "500,0", "1", "1", "0");
            return Run(session, "-REFEDIT", P(550, 0), "All");
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ALineMovedInPlace_TakesTheOthersWithIt_AsTheReferenceIsSaved(bool parameter)
        {
            CadCommandSession session = InPlace(out CadDocument document, parameter);

            Run(session, "MOVE", P(550, 0), Enter, "0,0", "10,5");
            Run(session, "REFCLOSE", "Save");

            string[] lines = Corners(Block(document)).Split(' ');
            Assert.Equal("10,5>110,5", lines[0]);

            for (int i = 0; i < 4; i++)
            {
                Assert.Equal(lines[i].Split('>')[1], lines[(i + 1) % 4].Split('>')[0]);
            }

            if (parameter)
            {
                Assert.Equal("10,5 110,5", Measured(document));
                DxfBlockReference insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
                CadEditResult set = CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "Width", "150");
                Assert.True(set.Succeeded, set.Message);
            }
        }

        [Fact]
        public void ALineErasedInPlace_WhichTheParameterMeasures_LeavesTheParameter_WhileAnotherLineHoldsItsCorner()
        {
            CadCommandSession session = InPlace(out CadDocument document, true);

            Run(session, "ERASE", P(550, 50), Enter);
            Run(session, "REFCLOSE", "Save");

            Assert.Equal("0,0 100,0", Measured(document));
            Assert.Equal(3, Block(document).OfType<DxfLine>().Count());
        }

        [Fact]
        public void AGeometricConstraint_MovesTheObject_InABlockWithAParameter()
        {
            CadCommandSession session = Plate(false, out CadDocument document);
            Block(document).AppendEntity(new DxfLine(new GeoPoint3(200, 40, 0), new GeoPoint3(300, 60, 0)));
            Run(session, "BSAVE");
            Run(session, "BCLOSE");
            Run(session, "-BEDIT", "PLATE");
            DxfLine Slanting() => Block(document).OfType<DxfLine>().Single();
            double length = Slanting().Length;
            int held = Block(document).GeometricConstraints.Count;

            Run(session, "GCHORIZONTAL", P(250, 50));

            Assert.Equal(held + 1, Block(document).GeometricConstraints.Count);
            Assert.Equal(Slanting().StartPoint.Y, Slanting().EndPoint.Y);
            Assert.Equal(length, Slanting().Length, 6);
            Assert.Equal("0,0 100,0", Measured(document));
            DisplayFollows(document, Slanting());

            Run(session, "UNDO", "1");
            Assert.Equal(held, Block(document).GeometricConstraints.Count);
            Assert.Equal(60.0, Slanting().EndPoint.Y);
            DisplayFollows(document, Slanting());

            // Two of its sides held upright already, a third constraint of the kind says nothing new.
            Run(session, "GCVERTICAL", P(100, 25));
            Assert.Equal(held, Block(document).GeometricConstraints.Count);
            Assert.Contains("already exists", Said(session));
        }

        // The Block Editor's list draws the line where it stands now.
        private static void DisplayFollows(CadDocument document, DxfLine line) =>
            Assert.Contains(document.GetDisplay(document.BlockEditor.Space).Items, i =>
                i.Handle == line.Handle
                && Math.Abs(i.Bounds.MinY - Math.Min(line.StartPoint.Y, line.EndPoint.Y)) < 1E-6
                && Math.Abs(i.Bounds.MaxY - Math.Max(line.StartPoint.Y, line.EndPoint.Y)) < 1E-6
            );

        [Fact]
        public void AParameterFromTheMiddleOfAnArc_IsMade_AndGoesWithTheArc()
        {
            CadCommandSession session = Plate(false, out CadDocument document, false);
            DxfBlockTableRecord block = Block(document);
            var arc = new DxfArc(new GeoPoint3(400, 0, 0), 30, 0, Math.PI / 2);
            block.AppendEntity(arc);

            CadBlockAuthoring.AddConstraintParameter(
                block,
                DxfConstraintParameterType.Horizontal,
                "Reach",
                string.Empty,
                new[]
                {
                    CadBlockAuthoring.ReferenceOf(arc, new CadRef(arc.Handle, -1, CadPart.Center)),
                    CadBlockAuthoring.ReferenceOf(arc, new CadRef(arc.Handle, -1, CadPart.Mid)),
                },
                20,
                null,
                1,
                null
            );
            Assert.Equal("400,0 421.213203,21.213203", Measured(document));

            Run(session, "MOVE", "ALL", Enter, "0,0", "10,5");
            Assert.Equal("410,5 431.213203,26.213203", Measured(document));
        }

        private static string Expressions(CadDocument document) =>
            string.Join(" ", Block(document).ConstraintParameters.Select(p => p.Name + "=" + p.Expression));

        [Fact]
        public void AnExpressionStaysWritten_WhenTheGeometryIsEdited_AndWhatItReadsIsDeleted()
        {
            CadCommandSession session = Plate(false, out CadDocument document);
            Run(session, "-PARAMETERS", "New", "Gap", "10");
            Run(session, "-PARAMETERS", "Edit", "Width", "Gap*12");
            Assert.Equal("0,0 120,0", Measured(document));

            Run(session, "MOVE", "ALL", Enter, "0,0", "10,5");
            Run(session, "-PARAMETERS", "New", "Free", "3");
            Assert.Equal("Width=Gap*12", Expressions(document));

            Run(session, "-PARAMETERS", "Delete", "Gap");
            Assert.Equal("Width=120", Expressions(document));
            Assert.Equal("10,5 130,5", Measured(document));

            Run(session, "UNDO", "1");
            Assert.Equal("Width=Gap*12", Expressions(document));
        }

        [Fact]
        public void ADimensionalConstraintMadeBefore_StaysBesideTheParameter_AndTakesANewValue()
        {
            CadCommandSession session = Plate(false, out CadDocument document, false);
            Run(session, "DIMCONSTRAINT", "Horizontal", P(0, 0), P(100, 0), "50,-20", "Wide=120");
            Run(session, "BCPARAMETER", "Vertical", P(0, 49), P(0, 1), "-20,20", Enter, "High=60");

            Run(session, "-PARAMETERS", "Edit", "Wide", "140");
            Assert.Contains(
                "Wide=140",
                string.Join(" ", CadParameters.Rows(document).Select(p => p.Name + "=" + p.Value))
            );

            Run(session, "-PARAMETERS", "Edit", "High", "75");
            Assert.Equal(75.0, Block(document).ConstraintParameters.Single().Distance, 6);
        }

        // AutoCAD 2021 takes a distance below nought without a word and leaves the parameter as it was (C47).
        [Fact]
        public void ADistanceBelowNought_LeavesABlockReferenceAsItWas()
        {
            CadCommandSession session = Plate(false, out CadDocument document);
            Run(session, "BSAVE");
            Run(session, "BCLOSE");
            Run(session, "-INSERT", "PLATE", "500,0", "1", "1", "0");
            DxfBlockReference reference = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();

            CadEditResult set = CadDynamicBlocks.SetProperty(document, new[] { reference.Handle }, "Width", "-5");

            Assert.True(set.Succeeded, set.Message);
            Assert.Equal(
                100.0,
                (double)reference.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width").Value,
                6
            );
        }

        [Theory]
        [InlineData("abc", "must be a number")]
        public void AValueABlockReferenceCannotTake_IsRefusedInTheAppsWords(string value, string words)
        {
            CadCommandSession session = Plate(false, out CadDocument document);
            Run(session, "BSAVE");
            Run(session, "BCLOSE");
            Run(session, "-INSERT", "PLATE", "500,0", "1", "1", "0");
            string handle = document.Database.ModelSpace.OfType<DxfBlockReference>().Single().Handle;

            CadEditResult set = CadDynamicBlocks.SetProperty(document, new[] { handle }, "Width", value);

            Assert.False(set.Succeeded);
            Assert.Contains(words, set.Message);
            Assert.DoesNotContain("Parameter name", set.Message);
            Assert.DoesNotContain("Actual value", set.Message);
        }

        [Fact]
        public void AnExpressionThatIsNone_IsRefusedInTheAppsWords()
        {
            CadCommandSession session = Plate(false, out CadDocument document);

            Run(session, "-PARAMETERS", "Edit", "Width", "12cm");

            Assert.Equal("Width=100", Expressions(document));
            Assert.Contains("12cm", Said(session));
            Assert.DoesNotContain("the library", Said(session));
        }

        [Fact]
        public void TheKindsAreNamedAsAutoCad_AndPointsAbreastAreRefusedBeforeTheGrips()
        {
            CadCommandSession session = Plate(false, out CadDocument document, false);

            Run(session, "BCPARAMETER", "Radius", P(60, 25), "75,40", Enter, Enter);
            Assert.Contains(
                "Enter an option [Linear/Horizontal/Vertical/Aligned/ANgular/Radius/Diameter/Convert] <Linear>:",
                Said(session)
            );
            Assert.Equal("rad1", Block(document).ConstraintParameters.Single().Name);

            Run(session, "BCPARAMETER", "Horizontal", P(0, 0), P(0, 50), "-20,20");
            Assert.Contains("Zero distance", Said(session));
            Assert.Equal(string.Empty, session.PromptText);
        }

        [Fact]
        public void TheCircleMoved_WhichNothingHolds_LeavesTheConstraintsAsTheyWere()
        {
            CadCommandSession session = Plate(false, out CadDocument document);

            Run(session, "MOVE", P(60, 25), Enter, "0,0", "10,5");

            Assert.Equal("0,0 100,0", Measured(document));
            Assert.Equal("0,0 150,0 150,50 0,50", SetTo150(session, document));
        }

        [Fact]
        public void ACopyOfTheMeasuredLines_LeavesTheParameterOnTheFirst()
        {
            CadCommandSession session = Plate(true, out CadDocument document);

            Run(session, "COPY", "ALL", Enter, "0,0", "0,200", Enter);

            Assert.Equal("0,0 100,0", Measured(document));
            Assert.StartsWith("0,0>150,0 150,0>150,50 150,50>0,50 0,50>0,0 0,200>100,200", SetTo150(session, document));
        }
    }
}
