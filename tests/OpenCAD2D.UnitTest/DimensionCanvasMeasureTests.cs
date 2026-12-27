using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words of a dimension with the canvas's measure of letters set, as it always is in the app: a letter the face lacks
    /// stands as high as without it.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)] // Sets the canvas's measure, which other tests read as none.
    public class DimensionCanvasMeasureTests : IDisposable
    {
        private readonly Func<string, bool, bool, string, double> _measure = CadTrueTypeFonts.MeasureWidth;

        public void Dispose() => CadTrueTypeFonts.MeasureWidth = _measure;

        [Theory]
        [InlineData("中", 2.2661)]
        [InlineData("∅", 1.9714)]
        public void WordsOfALetterArialLacks_AreSetAsHighAsAutoCADSetsThem(string word, double lift)
        {
            CadTrueTypeFonts.MeasureWidth = (family, bold, italic, text) => 0.9 * text.Length;
            CadCommandSession session = DimensionFollowUps9Tests.Probe(v => { });

            Run(session, "DLI", P(0, 0), P(100, 0), "Text", word, P(50, 20));

            DxfDimension linear = session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();
            DimensionFollowUps9Tests.Near(50, 20 + lift, DimensionFollowUps9Tests.Words(linear).Location);
        }
    }
}
