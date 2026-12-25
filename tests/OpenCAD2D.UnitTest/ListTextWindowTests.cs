using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>LIST of many objects asks the window for its text window; of one it does not.</summary>
    public sealed class ListTextWindowTests
    {
        private static List<string> Listed(int lines)
        {
            CadDocument document = Blank();
            var handles = new List<string>();
            document.ApplyEdit("add", null, s =>
            {
                for (int i = 0; i < lines; i++)
                {
                    var line = new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0));
                    s.Append(document.ModelSpace, line);
                }
            });
            handles.AddRange(document.ModelSpace.Block.Select(e => e.Handle));
            CadCommandSession session = Session(document);
            var asked = new List<string>();
            session.UiRequested += (sender, e) =>
            {
                asked.Add(e.Name);
                e.Handled = true;
            };
            Run(session, "LIST", handles.ToArray(), Enter);
            return asked;
        }

        [Fact]
        public void ALongListingOpensTheTextWindow() => Assert.Equal(new[] { "TEXTSCR" }, Listed(12));

        [Fact]
        public void OneObjectStaysOnTheCommandLine() => Assert.Empty(Listed(1));
    }
}
