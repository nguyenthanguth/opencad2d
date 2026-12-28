using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>Esc pressed during Replace All of Find and Replace leaves the texts as they were, with no undo step.</summary>
    public sealed class FindStopC59Tests
    {
        [Fact]
        public void ReplaceAll_StoppedByEsc_ReplacesNothing()
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 40; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(0, i * 3, 0),
                        TextString = "abc " + i,
                        Height = 1.0,
                    }
                );
            }

            var document = CadDocument.From(database, "find.dxf");
            var session = new CadCommandSession(document);
            int now = 0;
            bool pressed = false;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () => pressed;
            var dialog = new FindReplaceViewModel(document, session, null, null)
            {
                FindWhat = "abc",
                ReplaceWith = "xyz",
            };
            dialog.Search();
            Assert.Equal(40, dialog.Results.Count);
            pressed = true;

            dialog.ReplaceAll();

            Assert.All(database.ModelSpace.OfType<DxfDBText>(), t =>
                Assert.StartsWith("abc", t.TextString, System.StringComparison.Ordinal)
            );
            Assert.False(document.CanUndo);
            Assert.Equal("The search was cancelled", dialog.Summary);
        }
    }
}
