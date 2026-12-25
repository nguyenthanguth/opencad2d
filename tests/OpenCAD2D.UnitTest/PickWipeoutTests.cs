using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A wipeout is picked by its outline only, as AutoCAD 2021 picks it at every value of WIPEOUTFRAME: a click inside
    /// takes nothing of it, and neither does a crossing box, fence or crossing polygon that lies wholly inside it.
    /// </summary>
    public class PickWipeoutTests
    {
        private static CadDocument Masked(int frames, out string line, out string wipeout)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", "220,50", "280,50", Enter);
            line = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "WIPEOUT", "200,0", "300,0", "300,100", "200,100", "C");
            wipeout = All<DxfWipeout>(document.ModelSpace).Single().Handle;
            Run(session, "WIPEOUTFRAME", frames.ToString());
            return document;
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public void AClickInsideAWipeoutTakesNothingOfItAndAClickOnItsEdgeTakesIt(int frames)
        {
            CadDocument document = Masked(frames, out string line, out string wipeout);
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Empty(index.Pick(250, 65, 1));
            Assert.Equal(new[] { wipeout }, index.Pick(200, 50, 1));
            Assert.Equal(new[] { line }, index.Pick(250, 50, 1));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void ABoxFenceOrPolygonWhollyInsideAWipeoutDoesNotTakeIt(int frames)
        {
            CadDocument document = Masked(frames, out _, out string wipeout);
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var inside = new[] { P(230, 60), P(260, 60), P(260, 70), P(230, 70) };

            Assert.Empty(index.Crossing(new DisplayBox(230, 60, 260, 70)));
            Assert.Empty(index.CrossingPolygon(inside));
            Assert.Empty(index.Fence(new[] { P(230, 60), P(260, 70) }));
            Assert.Equal(new[] { wipeout }, index.Crossing(new DisplayBox(190, 60, 210, 70)));
            Assert.Equal(new[] { wipeout }, index.Fence(new[] { P(190, 60), P(210, 70) }));
            Assert.Contains(wipeout, index.Window(new DisplayBox(195, -5, 305, 105)));
        }

        [Fact]
        public void AClickInsideAnMTextMaskStillTakesTheText()
        {
            DxfDatabase database = PlanDatabase();
            var text = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                Contents = "A B",
                TextHeight = 5,
                Width = 100,
                BackgroundFill = true,
                BackgroundFillColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
            };
            database.ModelSpace.AppendEntity(text);
            CadDocument document = CadDocument.From(database, "mask.dxf");
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Assert.Equal(new[] { text.Handle }, index.Pick(60, -2, 0.5));
        }
    }
}
