using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The preview of a fence, a crossing box and a freehand path at TRIM costs what cutting what they cross costs, at each
    /// cursor move.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class PreviewFenceSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public PreviewFenceSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        /// <summary>100 000 short lines, 400 columns by 250 rows, and two uprights across 5 rows at x = 4 990 and x = 5 020.</summary>
        private static CadDocument Field()
        {
            var database = new DxfDatabase("AC1027");

            for (int row = 0; row < 250; row++)
            {
                for (int column = 0; column < 400; column++)
                {
                    double x = column * 25.0;
                    double y = 100.0 + row * 10.0;
                    database.ModelSpace.AppendEntity(Line(x, y, x + 8, y + 3));
                }
            }

            database.ModelSpace.AppendEntity(Line(4990, 90, 4990, 150));
            database.ModelSpace.AppendEntity(Line(5020, 90, 5020, 150));
            return CadDocument.From(database, "fieldfence.dxf");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AFenceAcrossTwoHundredAndFiftyLines_PreviewsInAFewMilliseconds()
        {
            CadDocument document = Field();
            document.GetPickIndex(document.ModelSpace);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "TRIM", P(5004, 50));
            Assert.StartsWith("Specify next fence point", session.PromptText);
            CadPreview preview = session.Prompt.Preview;

            var runs = new List<double>();
            int count = 0;

            // Each cursor point is another fence; the best of six runs must be a few tens of milliseconds, where each of the
            // 250 cuts searching the whole drawing for xlines and rays took a second.
            int step = 0;
            TimeSpan best = SpeedGuard.AssertWithin(
                0.05,
                () =>
                {
                    var watch = Stopwatch.StartNew();
                    count = preview.Items(P(5004, 2700 - step++)).Count;
                    watch.Stop();
                    runs.Add(watch.Elapsed.TotalMilliseconds);
                },
                attempts: 6
            );
            Assert.Equal(250, count);

            _output.WriteLine(
                $"fence across 250 of 100 000 lines: {count} pieces, best {best.TotalMilliseconds:F1} ms, runs "
                    + string.Join(", ", runs.Select(r => r.ToString("F1", CultureInfo.InvariantCulture)))
                    + " ms"
            );
            var commit = Stopwatch.StartNew();
            Run(session, P(5004, 2700), Enter);
            commit.Stop();
            _output.WriteLine(
                "the same fence cut: "
                    + commit.Elapsed.TotalMilliseconds.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheHoverPreviewOfTrim_AmongOneHundredThousandLines_DoesNotScanTheDrawingAtEachMove()
        {
            CadDocument document = Field();
            document.GetPickIndex(document.ModelSpace);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "TRIM");
            CadPreview preview = session.Prompt.Preview;

            // Nothing cuts the line under the cursor, which Quick mode would erase whole: it is drawn.
            Assert.Single(preview.Items(P(5004, 101.5)));
            var runs = new List<double>();

            for (int i = 0; i < 20; i++)
            {
                var watch = Stopwatch.StartNew();
                preview.Items(P(5004 + (i % 2) * 0.1, 101.5 + (i % 2) * 0.04));
                watch.Stop();
                runs.Add(watch.Elapsed.TotalMilliseconds);
            }

            _output.WriteLine(
                "TRIM hover among 100 000 lines: best "
                    + runs.Min().ToString("F2", CultureInfo.InvariantCulture)
                    + " ms, median "
                    + runs.OrderBy(r => r).ElementAt(10).ToString("F2", CultureInfo.InvariantCulture)
                    + " ms"
            );
            Assert.True(
                runs.OrderBy(r => r).ElementAt(10) < 2.0,
                "the median hover took " + runs.OrderBy(r => r).ElementAt(10) + " ms"
            );
        }
    }
}
