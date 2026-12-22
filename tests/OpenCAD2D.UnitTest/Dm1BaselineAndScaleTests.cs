using System;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Package dm1: the spacing of DIMBASELINE's lines under annotative styles, as measured in accoreconsole of AutoCAD 2021
    /// at CANNOSCALE 1:50 with DIMDLI 3.75 and the first line at y = 8.
    /// </summary>
    public sealed class Dm1BaselineSpacingTests
    {
        /// <summary>PLN plain and ANN annotative (both of DIMSCALE 1), the template's Annotative (DIMSCALE 0), at 1:50.</summary>
        private static CadDocument Drawing()
        {
            CadDocument document = Blank();
            DxfDatabase database = document.Database;
            Add(database, "PLN", false, 1.0);
            Add(database, "ANN", true, 1.0);
            Add(database, "Template", true, 0.0);
            database
                .ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                .AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:50",
                        PaperUnits = 1,
                        DrawingUnits = 50,
                    }
                );
            database.Cannoscale = "1:50";
            return document;
        }

        private static void Add(DxfDatabase database, string name, bool annotative, double scale)
        {
            var style = new DxfDimStyleTableRecord
            {
                Name = name,
                Dimtxsty = database.TextStyleTable["Standard"],
                Dimtxt = 2.5,
                Dimasz = 2.5,
                Dimscale = scale,
                Dimdli = 3.75,
            };
            database.DimStyleTable.Add(style);

            if (annotative)
            {
                style.Annotative = DxfAnnotativeStates.True;
            }
        }

        private static double[] LineHeights(CadDocument document) =>
            document.Database.ModelSpace.OfType<DxfRotatedDimension>().Select(d => d.DimLinePoint.Y).ToArray();

        /// <summary>A linear dimension in one style, then, with another current, a baseline row to 400 and 600.</summary>
        private static double[] Row(CadDocument document, string first, string current, string mode = "1")
        {
            CadCommandSession session = Session(document);
            Assert.True(CadDimStyleEditor.SetCurrent(document, first).Succeeded);
            Run(session, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 8));
            Assert.True(CadDimStyleEditor.SetCurrent(document, current).Succeeded);
            Run(session, "DIMCONTINUEMODE", mode);
            Run(session, "DIMBASELINE", P(40, 0), P(60, 0), Esc);
            return LineHeights(document);
        }

        private static void AssertSpaced(double spacing, double[] heights)
        {
            Assert.Equal(3, heights.Length);
            Assert.Equal(8.0, heights[0], 6);
            Assert.Equal(8.0 + spacing, heights[1], 6);
            Assert.Equal(8.0 + 2.0 * spacing, heights[2], 6);
        }

        [Theory]
        [InlineData("ANN", "PLN", 3.75)]
        [InlineData("ANN", "ANN", 187.5)]
        [InlineData("PLN", "ANN", 187.5)]
        [InlineData("PLN", "PLN", 3.75)]
        [InlineData("Template", "PLN", 3.75)]
        public void TheLines_AreSpacedByTheAnnotationScale_WhereTheCurrentStyleIsAnnotative(
            string first,
            string current,
            double spacing
        )
        {
            AssertSpaced(spacing, Row(Drawing(), first, current));
        }

        [Theory]
        [InlineData(true, "1", 187.5)]
        [InlineData(true, "0", 187.5)]
        [InlineData(false, "1", 3.75)]
        [InlineData(false, "0", 3.75)]
        public void TheCurrentStyleDecides_NotItsChild(bool parentAnnotative, string mode, double spacing)
        {
            CadDocument document = Drawing();
            Add(document.Database, "ABC", parentAnnotative, 1.0);
            Add(document.Database, "ABC$0", !parentAnnotative, 1.0);

            AssertSpaced(spacing, Row(document, "ABC", "ABC", mode));
        }

        [Fact]
        public void AnAnnotativeChildOfAPlainStyle_SpacesByItsOwnDimscale_UnderDimcontinuemode0()
        {
            CadDocument document = Drawing();
            Add(document.Database, "ABC", false, 2.0);
            Add(document.Database, "ABC$0", true, 1.0);

            AssertSpaced(3.75, Row(document, "ABC", "ABC", "0"));
        }

        [Fact]
        public void ThePreview_StandsWhereTheRowIsMade()
        {
            CadDocument document = Drawing();
            CadCommandSession session = Session(document);
            Assert.True(CadDimStyleEditor.SetCurrent(document, "PLN").Succeeded);
            Run(session, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 8));
            Assert.True(CadDimStyleEditor.SetCurrent(document, "ANN").Succeeded);
            Run(session, "DIMBASELINE");

            double top = session.Prompt.Preview.Items(P(40, 0)).OfType<DisplayText2>().Select(t => t.Y).Single();

            // The words stand DIMGAP and half their height over the line at 195.5.
            Assert.InRange(top, 195.5, 199.0);
        }
    }

    /// <summary>
    /// Package dm1: the time of what reads every dimension style grows with their number, not with its square. Each case
    /// compares 100 pairs of a style and its child with 400 pairs on the same machine: four times the styles, at most
    /// ten times the time (the square would be sixteen).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Dm1ManyStylesSpeedTests
    {
        private static CadDocument Pairs(int count, bool dimensions)
        {
            CadDocument document = Blank();
            DxfDatabase database = document.Database;

            for (int i = 0; i < count; i++)
            {
                database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "S" + i });
                database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "S" + i + "$0" });

                if (dimensions)
                {
                    var block = new DxfBlockTableRecord { Name = "*D" };
                    database.BlockTable.Add(block);
                    database.ModelSpace.AppendEntity(
                        new DxfRotatedDimension { DimensionStyleName = "S" + i + "$0", DimBlock = block }
                    );
                }
            }

            return document;
        }

        private static double Best(Func<Action> prepare)
        {
            double best = double.MaxValue;

            for (int i = 0; i < 3 && (i == 0 || best < 1000.0); i++)
            {
                Action run = prepare();
                var watch = Stopwatch.StartNew();
                run();
                best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
            }

            return best;
        }

        [Fact]
        public void TheStylesToChoose_AreReadInTimeWithTheirNumber()
        {
            double Time(int count)
            {
                CadDocument document = Pairs(count, false);
                return Best(() => () => Assert.Equal(count, CadDimStyleEditor.Styles(document.Database).Count - 2));
            }

            double few = Time(100);
            double many = Time(400);

            Assert.True(many < 10.0 * Math.Max(few, 0.5), $"100 pairs {few:F2} ms, 400 pairs {many:F2} ms");
        }

        [Fact]
        public void Purge_TakesTimeWithTheNumberOfStyles()
        {
            double Time(int count) =>
                Best(() =>
                {
                    CadDocument document = Pairs(count, true);
                    CadCommandSession session = Session(document);
                    return () => Run(session, "-PURGE", "Dimstyles", "*", "No");
                });

            double few = Time(100);
            double many = Time(400);

            Assert.True(many < 10.0 * Math.Max(few, 5.0), $"100 pairs {few:F1} ms, 400 pairs {many:F1} ms");
        }
    }
}
