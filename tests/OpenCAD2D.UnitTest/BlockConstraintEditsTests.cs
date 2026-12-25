using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The dimensional constraints of a block beside its parameters, BCPARAMETER's Convert, its value asked again, and the
    /// names a user parameter may not take.
    /// </summary>
    public class BlockConstraintEditsTests
    {
        /// <summary>A block PLATE, 100 by 50, open in the Block Editor: a closed polyline with its sides held level and
        /// upright, a circle of radius 10 inside.</summary>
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

            block.AppendEntity(new DxfCircle(new GeoPoint3(50, 25, 0), GeoVector3.ZAxis, 10));
            document = CadDocument.From(database, "plate.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, "-BEDIT", "PLATE");
        }

        // Wide=100 between the upper corners and rad1 of the circle, as DIMCONSTRAINT makes them.
        private static CadCommandSession Dimensioned(out CadDocument document)
        {
            CadCommandSession session = Plate(out document);
            Run(session, "DIMCONSTRAINT", "Horizontal", P(0, 50), P(100, 50), "50,70", "Wide=100");
            Run(session, "DIMCONSTRAINT", "Radius", P(60, 25), "80,40", Enter);
            return Run(session, "ZOOM", "E");
        }

        private static DxfBlockTableRecord Block(CadDocument document) => document.Database.BlockTable["PLATE"];

        private static DxfPolyline Outline(CadDocument document) => Block(document).OfType<DxfPolyline>().Single();

        private static string Said(CadCommandSession session) => string.Join("\n", session.History);

        private static DxfRotatedDimension Wide(CadDocument document) =>
            Assert.Single(Block(document).OfType<DxfRotatedDimension>());

        private static void High(CadCommandSession session) =>
            Run(session, "BCPARAMETER", "Vertical", P(0, 1), P(0, 48), "-20,25", Enter, "High=50");

        private static double Value(CadDocument document, string name) =>
            CadParameters.Rows(document).Single(r => r.Name == name).Value;

        // The block saved, placed, and a property set on the INSERT: what the INSERT then draws.
        private static DxfBlockTableRecord Set(
            CadCommandSession session,
            CadDocument document,
            string name,
            string value
        )
        {
            Run(session, "BCLOSE", "Save");
            Run(session, "-INSERT", "PLATE", "500,0", "1", "1", "0");
            DxfBlockReference insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            CadEditResult set = CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, name, value);
            Assert.True(set.Succeeded, set.Message);
            return document.Database.ModelSpace.OfType<DxfBlockReference>().Single().BlockTableRecord;
        }

        [Fact]
        public void ADimensionalConstraintBesideAParameter_TakesANewValue_AndItsDimensionIsDrawnAgain()
        {
            CadCommandSession session = Dimensioned(out CadDocument document);
            High(session);

            Run(session, "-PARAMETERS", "Edit", "Wide", "140");

            Assert.Equal(140.0, Outline(document).GetPoint2dAt(1).X - Outline(document).GetPoint2dAt(0).X, 6);
            Assert.Equal(140.0, Value(document, "Wide"), 6);
            Assert.StartsWith("Wide=140", Wide(document).DimensionText);
            Assert.Equal(140.0, Wide(document).XLine2Point.X - Wide(document).XLine1Point.X, 6);

            Run(session, "UNDO", "1");
            Assert.StartsWith("Wide=100", Wide(document).DimensionText);
            Assert.Equal(100.0, Outline(document).GetPoint2dAt(1).X, 6);
            Run(session, "REDO");
            Assert.StartsWith("Wide=140", Wide(document).DimensionText);
        }

        [Fact]
        public void ADimensionalConstraintBesideAParameter_IsRenamed_AndWhatReadsItFollows()
        {
            CadCommandSession session = Dimensioned(out CadDocument document);
            High(session);
            Run(session, "-PARAMETERS", "Edit", "High", "Wide/2");

            Run(session, "-PARAMETERS", "Rename", "Wide", "Span");

            Assert.StartsWith("Span=100", Wide(document).DimensionText);
            Assert.Equal("Span/2", Assert.Single(Block(document).ConstraintParameters).Expression);
        }

        [Fact]
        public void AValueADimensionalConstraintCannotTake_IsRefused_AndNothingIsWritten()
        {
            CadCommandSession session = Dimensioned(out CadDocument document);
            High(session);

            Run(session, "-PARAMETERS", "Edit", "Wide", "-5");

            Assert.StartsWith("Wide=100", Wide(document).DimensionText);
            Assert.Equal(100.0, Outline(document).GetPoint2dAt(1).X, 6);
            Assert.Contains("above nought", Said(session));
        }

        [Fact]
        public void AConstraintParameterSet_DrawsTheDimensionsBesideItAgain()
        {
            CadCommandSession session = Dimensioned(out CadDocument document);
            High(session);

            Run(session, "-PARAMETERS", "Edit", "High", "75");

            Assert.Equal(75.0, Wide(document).XLine1Point.Y, 6);
            Assert.Equal(75.0, Wide(document).XLine2Point.Y, 6);
        }

        [Fact]
        public void ADimensionalConstraintBesideAParameter_IsDeletedWithItsDimension()
        {
            CadCommandSession session = Dimensioned(out CadDocument document);
            High(session);

            Run(session, "DELCONSTRAINT", P(60, 25), Enter);

            Assert.Empty(Block(document).OfType<DxfRadialDimension>());
            Assert.DoesNotContain(CadParameters.Rows(document), r => r.Name == "rad1");

            Run(session, "UNDO", "1");
            Assert.Single(Block(document).OfType<DxfRadialDimension>());
        }

        [Fact]
        public void AnEditTheLibraryRefuses_IsTakenBackWhole_AndTheConstraintIsNamed()
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord { Name = "PLATE", Units = DxfUnits.Millimeters };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(10, 40, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(90, 0, 0), new GeoPoint3(90, 40, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(50, -10, 0), new GeoPoint3(50, 60, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(100, 100, 0)));
            CadDocument document = CadDocument.From(database, "plate.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-BEDIT", "PLATE");
            Run(session, "GCSYMMETRIC", P(10, 20), P(90, 20), P(50, 20));
            Run(session, "BCPARAMETER", "Horizontal", P(0, 100), P(100, 100), "50,120", Enter, "Width=100");
            double First() => Block(document).OfType<DxfLine>().First().StartPoint.X;

            Run(session, "MOVE", P(10, 20), Enter, "0,0", "5,0");

            Assert.Equal(10.0, First(), 6);
            Assert.Contains("AcSymmetricConstraint", session.History.Last(h => h.Contains("constraint")));

            // UNDO goes over the refused command, whose step holds nothing, to the parameter before it.
            Run(session, "UNDO", "2");
            Assert.Empty(Block(document).ConstraintParameters);
            Run(session, "REDO");
            Assert.Single(Block(document).ConstraintParameters);
            Assert.Equal(10.0, First(), 6);
        }

        [Fact]
        public void Convert_MakesAParameterOfEachConstraintPicked_WithItsNameValueAndOneGrip()
        {
            CadCommandSession session = Dimensioned(out CadDocument document);
            Run(session, "ZOOM", "E");

            Run(session, "BCPARAMETER", "Convert", "ALL", Enter);

            Assert.Contains("Select dimensional constraints to convert:", Said(session));
            Assert.Contains("2 dimensional constraints converted.", Said(session));
            Assert.Empty(Block(document).OfType<DxfDimension>());
            Assert.Equal(
                "Wide=100:1 rad1=10:1",
                string.Join(
                    " ",
                    Block(document)
                        .ConstraintParameters.OrderBy(p => p.Name, StringComparer.Ordinal)
                        .Select(p => p.Name + "=" + p.Expression + ":" + p.Grips)
                )
            );

            Run(session, "UNDO", "1");
            Assert.Empty(Block(document).ConstraintParameters);
            Assert.Equal(2, Block(document).OfType<DxfDimension>().Count());
            Run(session, "REDO");
            Assert.Equal(2, Block(document).ConstraintParameters.Count);
            Assert.Empty(Block(document).OfType<DxfDimension>());

            DxfBlockTableRecord drawn = Set(session, document, "Wide", "150");
            DxfPolyline outline = drawn.OfType<DxfPolyline>().Single();
            Assert.Equal(150.0, outline.GetPoint2dAt(1).X - outline.GetPoint2dAt(0).X, 6);
        }

        [Fact]
        public void Convert_OfAnAngle_KeepsItsValue_AndTheInsertTurnsTheLine()
        {
            CadCommandSession session = Plate(out CadDocument document);
            Block(document).AppendEntity(new DxfLine(new GeoPoint3(200, 0, 0), new GeoPoint3(300, 0, 0)));
            Block(document).AppendEntity(new DxfLine(new GeoPoint3(200, 0, 0), new GeoPoint3(270, 70, 0)));
            Run(session, "BSAVE");
            Run(session, "BCLOSE");
            Run(session, "-BEDIT", "PLATE");
            Run(session, "DIMCONSTRAINT", "ANgular", P(280, 0), P(250, 50), "260,20", Enter);

            Run(session, "BCPARAMETER", "Convert", P(260, 20), Enter);

            DxfBlockConstraintParameter made = Assert.Single(Block(document).ConstraintParameters);
            Assert.Equal(DxfConstraintParameterType.Angular, made.Type);
            Assert.Equal("ang1", made.Name);
            Assert.Equal(Math.PI / 4.0, made.Distance, 9);

            DxfLine turned = Set(session, document, "ang1", "60").OfType<DxfLine>().Last();
            Assert.Equal(
                Math.PI / 3.0,
                Math.Atan2(turned.EndPoint.Y - turned.StartPoint.Y, turned.EndPoint.X - turned.StartPoint.X),
                9
            );
        }

        [Fact]
        public void AValueRefused_IsToldAndAskedAgain_ThePicksKept()
        {
            CadCommandSession session = Plate(out CadDocument document);

            Run(session, "BCPARAMETER", "Horizontal", P(0, 0), P(100, 0), "50,-20", Enter, "Width=12cm");

            Assert.Contains("12cm", Said(session));
            Assert.Equal("Enter value or name and value <d1=100>:", session.PromptText.Trim());
            Assert.Empty(Block(document).ConstraintParameters);

            Run(session, "Width=120");

            DxfBlockConstraintParameter made = Assert.Single(Block(document).ConstraintParameters);
            Assert.Equal("Width", made.Name);
            Assert.Equal(120.0, made.Distance, 6);
        }

        private static string Ends(CadDocument document)
        {
            DxfBlockConstraintParameter made = Assert.Single(Block(document).ConstraintParameters);
            return string.Join(
                " ",
                new[] { made.BasePoint, made.EndPoint }.Select(p =>
                    Math.Round(p.X, 4).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + ","
                    + Math.Round(p.Y, 4).ToString(System.Globalization.CultureInfo.InvariantCulture)
                )
            );
        }

        [Fact]
        public void TheMiddleOfAPolylineSegment_AndOfAnArc_ArePickedForAParameter()
        {
            CadCommandSession session = Plate(out CadDocument document);
            Block(document).AppendEntity(new DxfArc(new GeoPoint3(400, 0, 0), 30, 0, Math.PI / 2));
            Run(session, "BSAVE");
            Run(session, "BCLOSE");
            Run(session, "-BEDIT", "PLATE");

            Run(session, "BCPARAMETER", "Horizontal", P(50, 0), P(421.2, 21.2), "200,-40", Enter, Enter);

            Assert.Equal("50,0 421.2132,21.2132", Ends(document));
        }

        [Fact]
        public void TheCentreAndTheMiddleOfAnArcSegment_ArePickedForAParameter()
        {
            CadCommandSession session = Plate(out CadDocument document);
            var slot = new DxfPolyline { Closed = false };
            slot.AddVertexAt(0, new GeoPoint2(200, 0), 0, 0, 0);
            slot.AddVertexAt(1, new GeoPoint2(300, 0), 1, 0, 0);
            slot.AddVertexAt(2, new GeoPoint2(300, 40), 0, 0, 0);
            Block(document).AppendEntity(slot);
            Run(session, "BSAVE");
            Run(session, "BCLOSE");
            Run(session, "-BEDIT", "PLATE");

            // The half circle from (300, 0) to (300, 40): its middle at (320, 20).
            Run(session, "BCPARAMETER", "Horizontal", P(320, 20), P(200, 0), "250,-20", Enter, Enter);

            Assert.Equal("320,20 200,0", Ends(document));
        }

        [Fact]
        public void TheCentreOfAnArcSegment_IsPickedForAParameter()
        {
            CadCommandSession session = Plate(out CadDocument document);

            // A half circle of radius 0.5, whose centre at (300, 0.5) is within the pick box of its curve.
            var slot = new DxfPolyline { Closed = false };
            slot.AddVertexAt(0, new GeoPoint2(200, 0), 0, 0, 0);
            slot.AddVertexAt(1, new GeoPoint2(300, 0), 1, 0, 0);
            slot.AddVertexAt(2, new GeoPoint2(300, 1), 0, 0, 0);
            Block(document).AppendEntity(slot);
            Run(session, "BSAVE");
            Run(session, "BCLOSE");
            Run(session, "-BEDIT", "PLATE");

            Run(session, "BCPARAMETER", "Horizontal", P(300, 0.5), P(200, 0), "250,-20", Enter, Enter);

            Assert.Equal("300,0.5 200,0", Ends(document));
        }

        [Fact]
        public void APieceOfAnExplodedDynamicInsert_NamesItselfInItsTag_WhenTheBlockIsPurged()
        {
            CadCommandSession session = Plate(out CadDocument document);
            Run(session, "BCPARAMETER", "Horizontal", P(0, 0), P(100, 0), "50,-20", Enter, "Width=100");
            Set(session, document, "Width", "130");
            string handle = document.Database.ModelSpace.OfType<DxfBlockReference>().Single().Handle;

            Run(session, "EXPLODE", new[] { handle }, Enter, "-PURGE", "ALL", "*", "N");

            Assert.False(document.Database.BlockTable.Has("PLATE"));
            // A tag left naming the purged block's entity is what AutoCAD's AUDIT reports.
            Assert.All(document.Database.ModelSpace, e =>
                Assert.All(e.GetXDataForApplication("AcDbBlockRepETag").Where(g => g.TypeCode == 1005), g =>
                    Assert.Equal(e.Handle, g.Value.ToString().Trim())
                )
            );
        }

        [Fact]
        public void AUserParameter_BesideAnAttributeOfItsName_IsRenamedInCaseAlone()
        {
            CadCommandSession session = Plate(out CadDocument document);
            Run(session, "-PARAMETERS", "New", "Mark", "10");
            Block(document)
                .AppendEntity(
                    new DxfAttributeDefinition
                    {
                        Tag = "MARK",
                        Prompt = "p",
                        TextString = "A",
                    }
                );

            Run(session, "-PARAMETERS", "Rename", "Mark", "MARK");

            Assert.Equal("MARK", Assert.Single(Block(document).UserParameters).Name);
        }

        [Fact]
        public void AUserParameter_TakesNoNameAnAttributeHas()
        {
            CadCommandSession session = Plate(out CadDocument document);
            Block(document)
                .AppendEntity(
                    new DxfAttributeDefinition
                    {
                        Tag = "MARK",
                        Prompt = "p",
                        TextString = "A",
                    }
                );

            Run(session, "-PARAMETERS", "New", "Mark", "10");
            Assert.Empty(Block(document).UserParameters);
            Assert.Contains("A parameter with that name already exists in the block.", Said(session));

            Run(session, "-PARAMETERS", "New", "Gap", "10");
            Run(session, "-PARAMETERS", "Rename", "Gap", "MARK");
            Assert.Equal("Gap", Assert.Single(Block(document).UserParameters).Name);
        }
    }
}
