using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// MVIEW and -VPORTS with viewports selected before the command: they ask "Select objects:" all the same, as AutoCAD 2021
    /// with PICKFIRST 1 (measured).
    /// </summary>
    public sealed class MViewSelectionTests
    {
        [Theory]
        [InlineData("-VPORTS", "Lock")]
        [InlineData("MVIEW", "Lock")]
        [InlineData("MVIEW", "OFF")]
        public void AViewportSelectedBeforeIsNotTaken_SelectObjectsIsAsked(string command, string option)
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            Run(session, "CTAB", "Layout1", "MVIEW", P(10, 10), P(90, 70));
            DxfViewport viewport = doc.CurrentSpace.Block.OfType<DxfViewport>().Single(v => v.Number != 1);
            doc.Selection.Set(new[] { viewport.Handle });

            Run(session, command, option);
            if (option == "Lock")
            {
                Run(session, "ON");
            }

            Assert.True(session.IsRunning);
            Assert.StartsWith("Select objects", session.Prompt.Message);
            var now = (DxfViewport)doc.FindEntity(viewport.Handle);
            Assert.False(now.Locked);
        }
    }
}
