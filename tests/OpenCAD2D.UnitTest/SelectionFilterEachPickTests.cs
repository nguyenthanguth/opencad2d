using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// 'FILTER at another command's "Select objects:" filters each pick as it is made: a circle picked where lines are asked
    /// is left out at once, said after "1 found", and never joins the selection.
    /// </summary>
    public class SelectionFilterEachPickTests
    {
        [Fact]
        public void EachPickAtFiltersSelectObjects_IsFilteredAtOnce()
        {
            var database = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 5);
            var line = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0));
            database.ModelSpace.AppendEntity(circle);
            database.ModelSpace.AppendEntity(line);
            CadDocument document = CadDocument.From(database, "filter.dxf");
            CadCommandSession session = Session(document);
            session.UiRequested += (_, e) =>
            {
                if (e.Name == "FILTER" && e.Payload is CadSelectionFilter filter)
                {
                    filter.Lines.Clear();
                    filter.Lines.Add(new CadFilterLine(CadFilterProperty.Object, "Line"));
                    e.Answer = "Apply";
                    e.Handled = true;
                }
            };

            Run(session, "ERASE", "'FILTER");
            session.FeedSelection(new[] { circle.Handle });

            Assert.Equal(
                new[] { "1 found", "1 was filtered out" },
                new[] { session.History[session.History.Count - 2], session.History[session.History.Count - 1] }
            );
            Assert.Equal(">>Select objects:", session.PromptText);

            session.FeedSelection(new[] { line.Handle });
            Run(session, Enter, Enter);

            Assert.False(session.IsRunning);
            Assert.Null(document.FindEntity(line.Handle));
            Assert.NotNull(document.FindEntity(circle.Handle));
        }
    }
}
