using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>(ssget "X" filter)</c> with a filter on the colour (62), on the applications that have extended data (-3) or on the layer
    /// or the colour, on a drawing of 100 000 lines: each line was judged on the whole list <c>entget</c> gives (every group
    /// read, the owner, the subclass markers and the defaults of its type made), so that a filter on colour took 0.28 s here
    /// (about 4 times what a filter on the type took), one on extended data 0.34 s and one on the type and on the layer or the
    /// colour 0.25 s. The groups the filter names are now read from the record alone: 0.12 s (about 2 times), 0.17 s and 0.15 s,
    /// the rest being the record read from the file's bytes, which a filter on the type does too. The same objects are found
    /// (<see cref="Sp11SsgetNamedGroupsTests"/> compares the two over random filters). Each bound is a multiple of the time of
    /// the filter on the type on the same drawing, so that a slow machine does not fail it; the drawing is made, and the first
    /// <c>ssget</c> made, before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Sp11SsgetFilterSpeedTests : IDisposable
    {
        private const int Lines = 100000;
        private readonly ITestOutputHelper _output;

        public Sp11SsgetFilterSpeedTests(ITestOutputHelper output) => _output = output;

        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>100 000 lines on three layers: every 100th of colour 1, every 250th with extended data of the application APPX.</summary>
        private static CadCommandSession Drawn()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "B" });

            for (int i = 0; i < Lines; i++)
            {
                var line = new DxfLine(new GeoPoint3(i % 500, i / 500, 0), new GeoPoint3(i % 500 + 1, i / 500 + 1, 0))
                {
                    Layer =
                        i % 3 == 0 ? "A"
                        : i % 3 == 1 ? "B"
                        : "0",
                };

                if (i % 100 == 0)
                {
                    line.ColorIndex = 1;
                }

                if (i % 250 == 0)
                {
                    line.XData = new[] { new DxfTypedValue(1001, "APPX"), new DxfTypedValue(1000, "x") };
                }

                db.ModelSpace.AppendEntity(line);
            }

            CadCommandSession session = Session(CadDocument.From(db, "sp11.dxf"));
            Value(session, "(sslength (ssget \"X\" '((0 . \"LINE\"))))");
            return session;
        }

        private static void Found(CadCommandSession session, string form, string expected) =>
            Assert.Equal(expected, Value(session, "(sslength (ssget \"X\" '" + form + "))"));

        /// <summary>The filter takes no more than <paramref name="times"/> the time of a filter on the type, the best of three runs of each on a drawing of its own.</summary>
        private void AtMost(double times, string form, string expected)
        {
            TimeSpan floor = SpeedGuard.AssertWithin(60.0, Drawn, session =>
                Found(session, "((0 . \"LINE\"))", Lines.ToString())
            );
            TimeSpan best = SpeedGuard.AssertWithin(floor.TotalSeconds * times, Drawn, session =>
                Found(session, form, expected)
            );
            _output.WriteLine(
                "filter on the type "
                    + floor.TotalMilliseconds.ToString("0")
                    + " ms, this filter "
                    + best.TotalMilliseconds.ToString("0")
                    + " ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AnSsgetFilterOnColour_ReadsOnlyTheColourOfEachLine() => AtMost(3.0, "((62 . 1))", "1000");

        [Fact]
        [Trait("Category", "Timing")]
        public void AnSsgetFilterOnAnApplicationWithExtendedData_ReadsOnlyTheApplicationsOfEachLine() =>
            AtMost(3.2, "((-3 (\"APPX\")))", "400");

        [Fact]
        [Trait("Category", "Timing")]
        public void AnSsgetFilterOnTypeAndOnLayerOrColour_ReadsOnlyThoseGroupsOfEachLine() =>
            AtMost(3.3, "((0 . \"LINE\") (-4 . \"<OR\") (8 . \"A\") (62 . 1) (-4 . \"OR>\"))", "34000");

        [Fact]
        public void AnSsgetFilterOnColourAndExtendedData_FindsTheSameLinesAsTheWholeList()
        {
            CadCommandSession session = Drawn();
            Found(session, "((-4 . \"<OR\") (62 . 1) (-3 (\"APPX\")) (-4 . \"OR>\"))", "1200");
            Found(session, "((-4 . \"<OR\") (62 . 1) (-3 (\"APPX\")) (410 . \"NOPE-NEVER\") (-4 . \"OR>\"))", "1200");
        }
    }
}
