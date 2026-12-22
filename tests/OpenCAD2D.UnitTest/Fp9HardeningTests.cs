using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A crafted drawing must not hang the app: a FIELD that points back at itself, and a DIESEL variable that doubles itself;
    /// and what the canvas draws on several threads must not share what is not safe to share: the gradients of a highlight, the
    /// plot style resolver of a plot preview. It runs with no other test beside it: the render worker pool is one for the whole
    /// process, and a highlight that finds it held by another test's drawing is drawn by one thread, not by tiles.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Fp9HardeningTests
    {
        private static readonly DateTime Moment = new DateTime(2026, 11, 17, 3, 21, 5);

        /// <summary>Runs an action on its own thread and says whether it finished within the time.</summary>
        private static bool Finishes(Action action, TimeSpan limit)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            })
            {
                IsBackground = true,
            };
            thread.Start();
            bool done = thread.Join(limit);

            if (failure != null)
            {
                throw failure;
            }

            return done;
        }

        private static CadFieldContext Context(CadDocument document) =>
            new CadFieldContext(document, CadFieldContexts.Demand)
            {
                Now = Moment,
                Culture = CultureInfo.InvariantCulture,
            };

        /// <summary>
        /// A drawing holding a TEXT of the given fields, saved as DXF text, changed by <paramref name="craft"/> (given the text, the
        /// handle of the text's FIELD and those of its children) and read again.
        /// </summary>
        private static CadDocument Crafted(string codes, Func<string, string, string[], string> craft)
        {
            var database = new DxfDatabase("AC1032");
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "x",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 2.5,
                }
            );
            CadDocument made = CadDocument.From(database, "crafted.dxf");
            DxfDBText text = made.Database.ModelSpace.OfType<DxfDBText>().First();
            Assert.True(CadFields.Set(text, codes, Context(made)));
            DxfField field = text.GetField();
            string crafted = craft(
                made.Database.ToText(),
                field.Handle,
                field.GetChildren().Select(child => child.Handle).ToArray()
            );
            return CadDocument.From(DxfDatabase.Parse(crafted), "crafted.dxf");
        }

        /// <summary>The record of a FIELD in DXF text, from its <c>0 FIELD</c> group to the end of its last one: its start, and where it ends.</summary>
        private static void RecordOf(string saved, string handle, out int start, out int end)
        {
            start = saved.IndexOf("  0\nFIELD\n  5\n" + handle + "\n", StringComparison.Ordinal);
            Assert.True(start >= 0);
            end = saved.IndexOf("\n  0\n", start + 10, StringComparison.Ordinal) + 1;
        }

        private static string Links(string handle, int count) =>
            string.Concat(Enumerable.Repeat("360\n" + handle + "\n", count));

        [Fact]
        public void ACyclicFieldWhoseChildPointsBackAtItself_IsUpdatedInUnderASecond_AndKeepsItsWords()
        {
            const string codes = "Drawn %<\\AcVar Date \\f \"dd/MM/yyyy\">%";

            // The child's record gets four links to the root, so that each turn round the cycle reads the child four times.
            CadDocument document = Crafted(codes, (saved, root, children) =>
            {
                RecordOf(saved, children[0], out _, out int end);
                return saved.Substring(0, end) + Links(root, 4) + saved.Substring(end);
            });
            DxfDBText text = document.Database.ModelSpace.OfType<DxfDBText>().First();
            CadFieldContext context = Context(document);

            Assert.True(Finishes(() => CadFields.Update(text, context), TimeSpan.FromSeconds(5)));
            Assert.Equal("Drawn 17/11/2026", text.TextString);
        }

        [Fact]
        public void AFieldChildThatTwoReferencesShare_IsReadForEachOfThem()
        {
            const string codes = "A %<\\AcVar Date \\f \"dd/MM/yyyy\">% B %<\\AcVar Date \\f \"dd/MM/yyyy\">%";

            // The second reference of the text's FIELD names the first one's child.
            CadDocument document = Crafted(codes, (saved, root, children) =>
            {
                Assert.Equal(2, children.Length);
                return saved.Replace("360\n" + children[1] + "\n", "360\n" + children[0] + "\n");
            });
            DxfDBText text = document.Database.ModelSpace.OfType<DxfDBText>().First();

            CadFields.Update(text, Context(document));

            Assert.Equal("A 17/11/2026 B 17/11/2026", text.TextString);
            Assert.Equal(2, text.GetField().GetChildren().Length);
        }

        [Fact]
        public void AChainOfSharedFieldChildren_IsReadNoFurtherThanItsLimit()
        {
            const string codes = "Drawn %<\\AcVar Date \\f \"dd/MM/yyyy\">%";

            // 30 copies of the child, each naming the next twice, and the child naming the first twice: 2 to the 30th ways down.
            CadDocument document = Crafted(codes, (saved, root, children) =>
            {
                RecordOf(saved, children[0], out int start, out int end);
                string record = saved.Substring(start, end - start);
                var copies = new System.Text.StringBuilder();

                for (int i = 0; i < 30; i++)
                {
                    string copy = record.Replace("  5\n" + children[0] + "\n", "  5\nEEE0" + i.ToString("X2") + "\n");
                    copies.Append(copy).Append(i < 29 ? Links("EEE0" + (i + 1).ToString("X2"), 2) : string.Empty);
                }

                return saved.Substring(0, end) + Links("EEE000", 2) + copies + saved.Substring(end);
            });
            int reads = -1;

            Assert.True(
                Finishes(
                    () =>
                    {
                        CadFields.UpdateAll(document, CadFieldContexts.Open);
                        reads = CadFields.LastUpdateRecordReads;
                    },
                    TimeSpan.FromSeconds(5)
                )
            );
            Assert.Equal(4096, reads);
        }

        [Fact]
        public void ADieselVariableThatEvaluatesItselfTwiceOver_StopsAtItsCallBudget()
        {
            const string doubling = "$(eval,$(getvar,v))$(eval,$(getvar,v))";
            var diesel = new CadDiesel(name => name == "v" ? doubling : null, Moment, CultureInfo.InvariantCulture);
            string result = null;

            Assert.True(Finishes(() => result = diesel.Evaluate("$(eval,$(getvar,v))"), TimeSpan.FromSeconds(5)));
            Assert.NotNull(result);
        }

        /// <summary>A drawing of 16 000 lines and 1 200 gradient fills, each fill a small square of its own, over 1 600 by 1 000 mm.</summary>
        private static CadDocument LinesAndGradients(out List<string> handles)
        {
            var database = new DxfDatabase("AC1027");
            handles = new List<string>();

            for (int k = 0; k < 16000; k++)
            {
                double x = 10 + (k % 100) * 15.0;
                double y = 10 + (k / 100) * 6.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 12, y + 4, 0));
                database.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            for (int k = 0; k < 1200; k++)
            {
                double x = 10 + (k % 40) * 37.0;
                double y = 10 + (k / 40) * 30.0;
                var hatch = new DxfHatch();
                hatch.SetGradient(DxfGradientPatternType.PreDefinedGradient, k % 2 == 0 ? "LINEAR" : "CYLINDER");
                hatch.GradientAngle = k * 0.01;
                hatch.AppendLoop(
                    DxfHatchLoopTypes.External,
                    new[]
                    {
                        new GeoPoint2(x, y),
                        new GeoPoint2(x + 30, y),
                        new GeoPoint2(x + 30, y + 25),
                        new GeoPoint2(x, y + 25),
                    },
                    null
                );
                database.ModelSpace.AppendEntity(hatch);
                handles.Add(hatch.Handle);
            }

            return CadDocument.From(database, "gradients.dxf");
        }

        [Fact]
        public void ManyGradientsHighlightedByThreads_ArePixelForPixelThoseOfOneThread()
        {
            CadDocument document = LinesAndGradients(out List<string> handles);
            var view = new CadView(1600, 1000);
            view.ZoomTo(new DisplayBox(0, 0, 1600, 1000), 0.0);
            var options = new CanvasOptions();

            using (var bitmap = new SKBitmap(1600, 1000))
            using (var canvas = new SKCanvas(bitmap))
            using (SKPixmap pixels = bitmap.PeekPixels())
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.RenderScene(canvas, document, document.ModelSpace, view, options);
                byte[] scene = bitmap.Bytes;
                renderer.RenderHighlight(canvas, document, document.ModelSpace, view, options, handles, true);
                byte[] alone = bitmap.Bytes;
                Assert.NotEqual(scene, alone);

                for (int run = 0; run < 5; run++)
                {
                    System.Runtime.InteropServices.Marshal.Copy(scene, 0, bitmap.GetPixels(), scene.Length);
                    renderer.RenderHighlight(
                        canvas,
                        document,
                        document.ModelSpace,
                        view,
                        options,
                        handles,
                        true,
                        pixels
                    );
                    Assert.Equal(alone, bitmap.Bytes);

                    // The threaded path ran, not the calling thread alone (below four processors it leaves the whole to one).
                    if (Environment.ProcessorCount >= 4)
                    {
                        Assert.True(
                            renderer.LastHighlightTiles > 1,
                            "the highlight was drawn by one thread, not by tiles"
                        );
                    }
                }
            }
        }

        [Fact]
        public void APlotPreviewIsNotDrawnInBands_ForItsResolverIsNotSafeToShare()
        {
            CadDocument document = LinesAndGradients(out _);
            var view = new CadView(800, 500);
            view.ZoomTo(new DisplayBox(0, 0, 1600, 1000), 0.0);
            var options = new CanvasOptions { PlotPreview = CadPlotStyleResolver.Create(document, string.Empty) };

            using (var bitmap = new SKBitmap(800, 500))
            using (var renderer = new SkiaCanvasRenderer { ForceBands = 4 })
            {
                renderer.RenderSceneBanded(
                    bitmap.Info,
                    bitmap.GetPixels(),
                    bitmap.RowBytes,
                    document,
                    document.ModelSpace,
                    view,
                    options
                );
                Assert.Equal(1, renderer.LastBands);
            }
        }
    }
}
