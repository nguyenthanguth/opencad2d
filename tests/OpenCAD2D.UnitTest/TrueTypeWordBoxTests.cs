using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The frame of TCIRCLE, TEXTMASK and TEXTFIT round a TrueType TEXT is the box of its ink, as (textbox) gives it.</summary>
    public class TrueTypeWordBoxTests
    {
        // AutoCAD 2021, (bns_tcircle all "Variable" "Rectangles" nil 0.35) of texts 5 high: arial.ttf but "f." of timesi.ttf.
        [Theory]
        [InlineData("AB", "AR", 10.0, 0.0, "Left", 8.23977, 18.25, 20.6961, 26.75)]
        [InlineData("Hello gyp", "AR", 100.0, 30.0, "Left", 95.5939, 16.6161, 128.102, 41.1409)]
        [InlineData("f.", "TI", 200.0, 0.0, "Left", 196.963, 16.6566, 204.782, 26.8762)]
        [InlineData("Ag W", "AR", 300.0, 0.0, "MiddleCenter", 289.706, 14.28, 310.215, 24.25)]
        [InlineData("AB", "AR", 400.0, 0.0, "Backward", 389.304, 18.25, 401.76, 26.75)]
        [InlineData("AV", "AR", 500.0, 0.0, "Oblique", 498.242, 18.25, 510.5, 26.75)]
        public void TCircle_RectangleRoundATrueTypeText_IsAutoCadsBoxOfItsInk(
            string words,
            string style,
            double x,
            double degrees,
            string kind,
            double minX,
            double minY,
            double maxX,
            double maxY
        )
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "AR", FileName = "arial.ttf" });
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "TI", FileName = "timesi.ttf" });
            var text = new DxfDBText
            {
                TextString = words,
                TextStyleName = style,
                Height = 5.0,
                Position = new GeoPoint3(x, 20, 0),
                Rotation = degrees * System.Math.PI / 180.0,
            };
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, text));
            document.ApplyEdit(
                "shape",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, text.Handle, "Justify") },
                s =>
                {
                    if (kind == "MiddleCenter")
                    {
                        text.HorizontalMode = DxfTextHorizontalMode.TextCenter;
                        text.VerticalMode = DxfTextVerticalMode.TextVerticalMid;
                        text.AlignmentPoint = new GeoPoint3(x, 20, 0);
                        CadCommands.RealignDbText(document, text);
                    }
                    else if (kind == "Backward")
                    {
                        text.IsMirroredInX = true;
                    }
                    else if (kind == "Oblique")
                    {
                        text.Oblique = 15.0 * System.Math.PI / 180.0;
                        text.WidthFactor = 0.8;
                    }
                }
            );

            Run(Session(document), "TCIRCLE", new[] { text.Handle }, Enter, "0.35", "Rectangles", "Variable");

            GeoAabb3 frame = All<DxfPolyline>(document.ModelSpace).Single().GeometricExtents;
            Assert.Equal(minX, frame.Min.X, 0.01);
            Assert.Equal(minY, frame.Min.Y, 0.01);
            Assert.Equal(maxX, frame.Max.X, 0.01);
            Assert.Equal(maxY, frame.Max.Y, 0.01);
        }
    }
}
