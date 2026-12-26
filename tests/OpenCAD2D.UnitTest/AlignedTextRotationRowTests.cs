using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The two points of an aligned or fitted TEXT turn it: nothing else sets its angle.</summary>
    public class AlignedTextRotationRowTests
    {
        [Theory]
        [InlineData(DxfTextHorizontalMode.TextAlign)]
        [InlineData(DxfTextHorizontalMode.TextFit)]
        public void TheRotationRowIsReadOnly_AndNeitherItNorMatchPropTurnsTheWords(DxfTextHorizontalMode mode)
        {
            var database = new DxfDatabase("AC1032");
            var spanned = new DxfDBText
            {
                TextString = "ab",
                Height = 10.0,
                Position = new GeoPoint3(0, 0, 0),
                HorizontalMode = mode,
                AlignmentPoint = new GeoPoint3(30, 30, 0),
            };
            var level = new DxfDBText
            {
                TextString = "cd",
                Height = 10.0,
                Position = new GeoPoint3(0, 50, 0),
            };
            database.ModelSpace.AppendEntity(spanned);
            database.ModelSpace.AppendEntity(level);
            CadDocument document = CadDocument.From(database, "spanned.dxf");

            CadPropertyRow row = CadProperties
                .Describe(document, null, new[] { spanned.Handle })
                .Groups.Single(g => g.Title == "Text")
                .Rows.Single(r => r.Label == "Rotation");

            Assert.True(row.IsReadOnly);
            Assert.Equal("45", row.Value);
            Assert.False(CadPropertyEditor.Set(document, new[] { spanned.Handle }, "Rotation", "0").Succeeded);

            CadCommandSession session = Session(document);
            Run(session, "MATCHPROP", new[] { level.Handle }, new[] { spanned.Handle }, Enter);

            var after = (DxfDBText)document.FindEntity(spanned.Handle);
            Assert.Equal(Math.PI / 4.0, after.Rotation, 9);
        }
    }
}
