using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>MIRROR's preview keeps words readable with MIRRTEXT 0, as AutoCAD 2021 and the result do.</summary>
    public sealed class MirrorPreviewReadableTests
    {
        private static CadCommandSession Start(bool mirrtext, out string text, out string line)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.Mirrtext = mirrtext;
            var word = new DxfDBText
            {
                Position = new GeoPoint3(10, 0, 0),
                Height = 2.5,
                TextString = "ABC",
            };
            var drawn = new DxfLine(new GeoPoint3(10, -5, 0), new GeoPoint3(20, -5, 0));
            database.ModelSpace.AppendEntity(word);
            database.ModelSpace.AppendEntity(drawn);
            CadCommandSession session = Session(CadDocument.From(database, "mirror.dxf"));
            session.Tolerance = Tolerance.Default;
            text = word.Handle;
            line = drawn.Handle;
            Run(session, "MIRROR", new[] { text, line }, Enter, P(0, 0));
            return session;
        }

        [Fact]
        public void TheWordsOfThePreviewAreThoseOfTheResult()
        {
            CadCommandSession session = Start(false, out string text, out string line);
            CadPreview preview = session.Prompt.Preview;

            Assert.Equal(new[] { line }, preview.Handles);
            DisplayText2 shown = Assert.Single(preview.Items(P(0, 10)).OfType<DisplayText2>());

            Run(session, P(0, 10), "N");
            DisplayText2 made = session
                .Document.GetDisplay(session.Document.ModelSpace)
                .Items.OfType<DisplayText2>()
                .Single(t => t.Handle != text);

            Assert.Equal(made.X, shown.X, 6);
            Assert.Equal(made.Y, shown.Y, 6);
            Assert.Equal(made.Rotation, shown.Rotation, 6);
        }

        // 1,000 texts drawn readable took 45 ms a cursor move: above 200 they are mirrored as they are.
        [Theory]
        [InlineData(200, 0, 200)]
        [InlineData(201, 201, 0)]
        public void AboveTheLimitTheWordsAreMirroredAsTheyAre(int count, int moved, int drawn)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.Mirrtext = false;

            for (int i = 0; i < count; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(10 * i, 0, 0),
                        Height = 2.5,
                        TextString = "A",
                    }
                );
            }

            CadCommandSession session = Session(CadDocument.From(database, "many.dxf"));
            string[] words = database.ModelSpace.Select(e => e.Handle).ToArray();
            Run(session, "MIRROR", words, Enter, P(0, 0));
            CadPreview preview = session.Prompt.Preview;

            Assert.Equal(moved, preview.Handles.Count);
            Assert.Equal(drawn, preview.Items(P(0, 10)).OfType<DisplayText2>().Count());
        }

        [Fact]
        public void WithMirrtextOneTheWordsAreMirroredWithTheRest()
        {
            CadCommandSession session = Start(true, out string text, out string line);

            Assert.Equal(2, session.Prompt.Preview.Handles.Count);
            Assert.Empty(session.Prompt.Preview.Items(P(0, 10)));
        }
    }
}
