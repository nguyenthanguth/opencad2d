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
    /// The base angle of a rotation parameter.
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
        public void ARotationParameterHasABaseAngle()
        {
            CadCommandSession session = Edit(out CadDocument document, out _);

            Run(session, "BPARAMETER", "Rotation", P(0, 0), "50", "Base angle", "90", "0", P(60, 60), Enter);

            Assert.Contains(session.History, l => l.StartsWith("Specify default rotation angle or [Base angle] <0>"));
            Assert.Contains(session.History, l => l.StartsWith("Specify base angle <0>"));
            Assert.Equal("90", Row(document, 0, "Base angle"));
            Assert.True(Set(document, 0, "Base angle", "45").Succeeded);
            Assert.False(Set(document, 0, "Base angle", "x").Succeeded);
        }
    }
}
