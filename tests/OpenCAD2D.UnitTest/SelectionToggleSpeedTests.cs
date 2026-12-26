using System.Globalization;
using System.Linq;
using GeometryHelper.UnitTest;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Objects taken out of and put into a big selection one by one.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class SelectionToggleSpeedTests
    {
        private static string[] Handles(int count) =>
            Enumerable.Range(1, count).Select(i => i.ToString("X", CultureInfo.InvariantCulture)).ToArray();

        [Fact]
        public void HandlesTakenOutAndPutBack_GoLastAndKeepTheOrderOfTheRest()
        {
            var selection = new CadSelection();
            selection.Add(Handles(4));
            selection.Toggle("2");
            selection.Toggle("2");
            selection.Remove(new[] { "1" });
            selection.Add(new[] { "1", "3" });

            Assert.Equal(new[] { "3", "4", "2", "1" }, selection.InOrder);
            Assert.True(selection.Contains("2"));
            Assert.Equal(4, selection.Count);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void EightThousandTogglesInFortyThousandSelected_DoNotWalkThemAll()
        {
            var selection = new CadSelection();
            string[] handles = Handles(40000);
            selection.Add(handles);

            SpeedGuard.AssertWithin(0.5, () =>
            {
                // Out and back, so that each run starts from the same selection.
                for (int i = 0; i < 4000; i++)
                {
                    selection.Toggle(handles[i * 7]);
                    selection.Toggle(handles[i * 7]);
                }
            });
        }
    }
}
