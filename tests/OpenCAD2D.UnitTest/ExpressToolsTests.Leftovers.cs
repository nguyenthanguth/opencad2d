using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What the review of the Express Tools left: PSBSCALE of an annotative block, LAYOUTMERGE refused.</summary>
    public partial class ExpressToolsTests
    {
        private sealed class KeepsOne : ICadEditGate
        {
            public string Handle;

            public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string reason)
            {
                reason = "That one stays.";
                return entity.Handle != Handle;
            }
        }

        // The X scale an annotative INSERT holds for each of its annotation scales, the smallest first.
        private static double[] ScaleOfEachContext(DxfBlockReference insert) =>
            CadCommands
                .ReadAnnotationScaleContexts(insert)
                .Select(c => CadCommands.ReadContextValues(c.Item, "AcDbAnnotScaleObjectContextData", new[] { 41 })[41])
                .Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture))
                .OrderBy(v => v)
                .ToArray();

        // The X scale (41) the record of an INSERT holds, read from the drawing as written.
        private static double RecordScale(CadDocument document, string handle)
        {
            List<string> lines = document
                .Database.ToText()
                .Replace("\r", "")
                .Split('\n')
                .Select(l => l.Trim())
                .ToList();
            int at = Enumerable
                .Range(0, lines.Count - 3)
                .First(i =>
                    lines[i] == "0" && lines[i + 1] == "INSERT" && lines[i + 2] == "5" && lines[i + 3] == handle
                );

            for (int i = at + 2; i < lines.Count - 1 && lines[i] != "0"; i += 2)
            {
                if (lines[i] == "41")
                {
                    return double.Parse(lines[i + 1], System.Globalization.CultureInfo.InvariantCulture);
                }
            }

            return 1.0;
        }

        [Theory]
        [InlineData("1:50", "1:1", 1.0)]
        [InlineData("1:2", "1:50", 2.0)]
        public void PsBScale_OfAnAnnotativeBlock_WritesTheScaleShownAlone(string madeAt, string added, double other)
        {
            // AutoCAD 2021 writes 41 by entmod, which writes the context of the current scale alone: at 1:50 a block set at 1
            // stays 50 there, set at 2 is 100, and the other scales stay.
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "psb-anno.dxf");
            CadCommandSession session = Session(document);
            Add(document, Line(0, 0, 10, 0));
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;
            Run(session, "-BLOCK", "AN", "A", "Y", "N", P(0, 0), new[] { line }, Enter);
            Run(session, "CANNOSCALE", madeAt);
            Run(session, "-INSERT", "AN", P(100, 0), "1", "0");
            string handle = All<DxfBlockReference>(document.ModelSpace).Single().Handle;
            Run(session, "-OBJECTSCALE", new[] { handle }, Enter, "A", added, Enter);
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            Assert.True(document.ShowSpace(layout).Succeeded);
            Run(session, "MVIEW", P(20, 20), P(150, 120));
            DxfViewport viewport = layout.Layout.GetViewports().First(v => v.Number != 1 && !v.IsErased);
            document.ApplyEdit(
                "scale",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, viewport.Handle, "Scale") },
                s => viewport.CustomScale = 0.02
            );
            document.WorkThrough(viewport.Handle, "MSPACE");
            session = Session(document);
            Run(session, "CANNOSCALE", "1:50");
            DxfBlockReference Now() => (DxfBlockReference)document.FindEntity(handle);
            double[] before = new[] { other, 50.0 }.OrderBy(v => v).ToArray();
            double[] after = new[] { other, 100.0 }.OrderBy(v => v).ToArray();
            Assert.Equal(before, ScaleOfEachContext(Now()));
            double record = RecordScale(document, handle);

            Run(session, "PSBSCALE", new[] { handle }, Enter, "Set", "1", Enter);
            Assert.Equal(before, ScaleOfEachContext(Now()));
            Assert.Equal(record, RecordScale(document, handle), 6);

            Run(session, "PSBSCALE", new[] { handle }, Enter, "Set", "2", Enter);
            Assert.Equal(after, ScaleOfEachContext(Now()));
            Assert.Equal(madeAt == "1:50" ? 100.0 : record, RecordScale(document, handle), 6);
            Assert.True(document.Undo());
            Assert.Equal(before, ScaleOfEachContext(Now()));
            Assert.True(document.Redo());
            Assert.Equal(after, ScaleOfEachContext(Now()));
            AssertReopens(document);
        }

        [Fact]
        public void LayoutMerge_WhereAMoveIsRefused_LeavesEveryLayoutAsItWas()
        {
            CadDocument document = Metric();
            CadCommandSession session = Session(document);
            Run(session, "LAYOUT", "New", "Two");
            Run(session, "LAYOUT", "New", "Three");
            DxfLine first = null;
            DxfLine second = null;
            document.ApplyEdit("draw", null, s => s.Append(Sheet(document, "Two"), first = Line(0, 0, 40, 30)));
            document.ApplyEdit("draw", null, s => s.Append(Sheet(document, "Three"), second = Line(0, 0, 40, 30)));
            document.EditGate = new KeepsOne { Handle = second.Handle };

            Run(session, "LAYOUTMERGE", "Two,Three", "Layout1", Enter);

            Assert.False(session.IsRunning);
            Assert.Contains("That one stays.", session.History);
            Assert.DoesNotContain(session.History, l => l.EndsWith("layouts merged.", System.StringComparison.Ordinal));
            Assert.Single(All<DxfLine>(Sheet(document, "Two")));
            Assert.Single(All<DxfLine>(Sheet(document, "Three")));
            Assert.Empty(All<DxfLine>(Sheet(document, "Layout1")));
        }
    }

    /// <summary>TEXTUNMASK of many texts takes their masks off in one pass.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class TextUnmaskSpeedTests
    {
        [Fact]
        public void TextUnmask_OfAThousandTexts_InWellUnderASecond()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "unmask.dxf");
            CadCommandSession session = Session(document);
            var texts = Enumerable
                .Range(0, 1000)
                .Select(i => new DxfDBText
                {
                    Position = new GeoPoint3(30 * (i % 40), 5 * (i / 40), 0),
                    TextString = "Plate",
                    Height = 2.5,
                })
                .ToList();
            document.ApplyEdit("draw", null, s => texts.ForEach(t => s.Append(document.ModelSpace, t)));
            string[] handles = texts.Select(t => t.Handle).ToArray();
            Run(session, "TEXTMASK", handles, Enter);
            Assert.Equal(1000, All<DxfWipeout>(document.ModelSpace).Count);
            var watch = Stopwatch.StartNew();

            Run(session, "TEXTUNMASK", handles, Enter);

            watch.Stop();
            Assert.Contains("Removed mask from 1000 text objects.", session.History);
            Assert.Empty(All<DxfWipeout>(document.ModelSpace));
            Assert.Empty(document.Groups());
            Assert.True(watch.Elapsed.TotalSeconds < 0.6, watch.Elapsed.TotalSeconds + " s");
            Assert.True(document.Undo());
            Assert.Equal(1000, All<DxfWipeout>(document.ModelSpace).Count);
        }
    }
}
