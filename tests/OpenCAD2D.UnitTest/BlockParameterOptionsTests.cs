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
    /// The options of block parameters and actions: a polar parameter's base location, a rotation parameter's base angle, the
    /// base point type of a scale or rotate action and the distance type of a move of an XY parameter.
    /// </summary>
    public sealed class BlockParameterOptionsTests
    {
        private static CadCommandSession Edit(out CadDocument document, out string[] lines)
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "PART", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            var line = new DxfLine(new GeoPoint3(30, 20, 0), new GeoPoint3(60, 20, 0));
            block.AppendEntity(line);
            lines = new[] { line.Handle };
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 500, 0), block));
            document = CadDocument.From(db, "part.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, "-BEDIT", "PART");
        }

        private static string Row(CadDocument document, int index, string label) =>
            CadBlockAuthoring
                .Describe(document.BlockEditor.Elements[index])
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == label)
                .Value;

        private static CadEditResult Set(CadDocument document, int index, string label, string text) =>
            CadBlockAuthoring.SetProperty(document, document.BlockEditor.Elements[index].Handle, label, text);

        [Fact]
        public void APolarParameterHasABaseLocation()
        {
            CadCommandSession session = Edit(out CadDocument document, out _);

            Run(session, "BPARAMETER", "Polar", "Base", "Midpoint", P(0, 0), P(100, 0), P(50, -20));

            Assert.Equal("Midpoint", Row(document, 0, "Base location"));
            Assert.True(Set(document, 0, "Base location", "Startpoint").Succeeded);
            document.Undo();
            Assert.Equal("Midpoint", Row(document, 0, "Base location"));
        }

        [Fact]
        public void ARotationParameterHasABaseAngle()
        {
            CadCommandSession session = Edit(out CadDocument document, out _);

            Run(session, "BPARAMETER", "Rotation", P(0, 0), "50", "Base angle", "90", "0", P(60, 60));

            Assert.Contains(session.History, l => l.StartsWith("Specify default rotation angle or [Base angle] <0>"));
            Assert.Contains(session.History, l => l.StartsWith("Specify base angle <0>"));
            Assert.Equal("90.0000", Row(document, 0, "Base angle"));
            Assert.True(Set(document, 0, "Base angle", "45").Succeeded);
            Assert.False(Set(document, 0, "Base angle", "x").Succeeded);
        }

        [Theory]
        [InlineData("Scale")]
        [InlineData("Rotate")]
        public void AScaleAndARotateActionHaveABasePointType(string kind)
        {
            CadCommandSession session = Edit(out CadDocument document, out string[] lines);

            if (kind == "Scale")
            {
                Run(session, "BPARAMETER", "Linear", P(0, 0), P(100, 0), P(50, -20));
            }
            else
            {
                Run(session, "BPARAMETER", "Rotation", P(0, 0), "50", "0", P(60, 60));
            }

            Run(session, "BACTION", kind, P(50, 0), lines, Enter, "Base type", "Independent", P(5, 0), P(80, -40));

            Assert.Contains(session.History, l => l.StartsWith("Specify action location or [Base type]"));
            Assert.Contains(session.History, l =>
                l.StartsWith("Enter base point type [Dependent/Independent] <Dependent>")
            );
            Assert.Equal("Independent", Row(document, 1, "Base type"));
            Assert.Equal("5.0000", Row(document, 1, "Base X"));
            Assert.True(Set(document, 1, "Base Y", "7").Succeeded);
            Assert.True(Set(document, 1, "Base type", "Dependent").Succeeded);
            Assert.Equal("Dependent", Row(document, 1, "Base type"));
            document.Undo();
            Assert.Equal("7.0000", Row(document, 1, "Base Y"));
        }

        [Fact]
        public void AMoveOfAnXyParameterHasADistanceType()
        {
            CadCommandSession session = Edit(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Xy", P(0, 0), P(100, 50), P(50, -20));

            Run(session, "BACTION", "Move", P(50, 0), Enter, lines, Enter, "XY", "X", P(80, -40));

            Assert.Contains(session.History, l => l.StartsWith("Specify action location or [Multiplier/Offset/XY]"));
            Assert.Contains(session.History, l => l.StartsWith("Enter XY distance to apply to action [X/Y/XY] <XY>"));
            Assert.Equal("X Distance", Row(document, 1, "Distance type"));
            Assert.True(Set(document, 1, "Distance type", "Y Distance").Succeeded);
            document.Undo();
            Assert.Equal("X Distance", Row(document, 1, "Distance type"));
        }
    }
}
