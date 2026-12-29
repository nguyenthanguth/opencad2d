using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>Replace All of Find and Replace stopped by Esc at any moment replaces all or nothing and throws nothing.</summary>
    public sealed class FindStopReviewC59Tests
    {
        // Replace All over 40 texts, Esc pressed at the given ask of it (never for 0); how often it was asked.
        private static int Replace(CadDocument document, int escapeAt)
        {
            var session = new CadCommandSession(document);
            int now = 0;
            int asked = 0;
            session.Progress.Clock = () => now += 100;
            var dialog = new FindReplaceViewModel(document, session, null, null)
            {
                FindWhat = "abc",
                ReplaceWith = "xyz",
            };
            session.Progress.CancelPoll = () => ++asked == escapeAt;
            dialog.ReplaceAll();
            return asked;
        }

        private static CadDocument Texts()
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

            return CadDocument.From(database, "find.dxf");
        }

        [Fact]
        public void ReplaceAll_StoppedByEscAtAnyMoment_ReplacesAllOrNothing()
        {
            int all = Replace(Texts(), 0);
            Assert.True(all > 0);

            for (int moment = 1; moment <= all; moment++)
            {
                CadDocument document = Texts();

                Replace(document, moment);

                int left = document.ModelSpace.Block.OfType<DxfDBText>().Count(t => t.TextString.StartsWith("abc"));
                Assert.True(left == 0 || left == 40, "stopped at " + moment + " of " + all + " it left " + left);
                Assert.Equal(left == 0, document.CanUndo);
            }
        }
    }
}
