using System.Linq;
using System.Windows.Media;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Viewer.UnitTest
{
    /// <summary>A letter a TEXT takes from the font Windows links to its face, drawn by the viewer as wide as it is measured.</summary>
    public class LinkedLetterTests
    {
        // Tahoma has no diameter sign: a TEXT draws that of MS UI Gothic. AutoCAD 2021's textbox of "%%c%%c%%c40" 100 high in
        // tahoma.ttf is (0, -2.0819) to (350.9066, 102.0148) (probe l2/ac/f6): at 10 high the ink ends 35.09 past the point.
        [Fact]
        public void TheDiameterSignOfTahomaIsTheLinkedFontsAsAutoCadDrawsIt()
        {
            var database = new DxfDatabase("AC1032");
            database.TextStyleTable["Standard"].FileName = "tahoma.ttf";
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "%%c%%c%%c40",
                    Height = 10.0,
                    Position = new GeoPoint3(100, 0, 0),
                }
            );
            CadDocument document = CadDocument.From(database, "linked.dxf");
            DisplayList2 list = document.GetDisplay(document.ModelSpace);

            Sta.Run(() =>
            {
                DrawingGroup group = CadDrawing.ToWpf(list, 1.0, Colors.Black);
                Assert.InRange(group.Bounds.Width, 35.0, 35.2);
            });
        }
    }
}
