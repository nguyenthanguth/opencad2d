using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The magnifier of the style preview shows what it magnifies whole: its zoom is the largest of 2, 3, 4 and 8 at which the
    /// distance, its callout and the lit things at it stand inside it with a margin.
    /// </summary>
    public sealed class StylePreviewMagnifierTests
    {
        private static void OnView(double width, double height, Action<DimStyleEditViewModel, StylePreviewView> test) =>
            PythonWindowKit.OnWindowThread(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "magnifier.dxf");
                var editor = new DimStyleEditViewModel(
                    document,
                    DimStyleEditMode.Modify,
                    CadDimStyleEditor.Current(document.Database)
                );
                var view = new StylePreviewView { Model = editor.PreviewModel, DpiOverride = 1.0 };
                view.Measure(new Size(width, height));
                view.Arrange(new Rect(0, 0, width, height));
                view.Redraw();
                test(editor, view);
            });

        private static void Focus(DimStyleEditViewModel editor, string tab, string key, StylePreviewView view)
        {
            editor.Tab = tab;
            editor.SetFocused(editor.Fields.First(f => f.PreviewKey == key), true);
            view.Redraw();
        }

        [Theory]
        [InlineData(298, 166)]
        [InlineData(298, 188)]
        public void TheTextWhoseHeightIsSetStandsWholeInTheMagnifier(double width, double height)
        {
            OnView(width, height, (editor, view) =>
            {
                Focus(editor, "Text", "DIMTXT", view);
                Assert.NotNull(view.Magnified);
                CadStyleSample sample = editor.PreviewModel.Sample;
                CadDocument document = CadStylePreview.DocumentOf(sample, editor.PreviewModel.Fonts);
                var words = new HashSet<string>(
                    sample.Parts.Where(p => p.Part == CadStylePart.Text).SelectMany(p => p.Handles),
                    StringComparer.Ordinal
                );
                double x = (view.Magnified.From.X + view.Magnified.To.X) / 2.0;
                double y = (view.Magnified.From.Y + view.Magnified.To.Y) / 2.0;

                // The words the callout measures: those nearest the middle of the distance.
                DisplayBox text = document
                    .GetDisplay(document.ModelSpace)
                    .Items.Where(i => words.Contains(i.Handle))
                    .GroupBy(i => i.Handle)
                    .Select(g => g.Aggregate(DisplayBox.Empty, (box, i) => box.Union(i.Bounds)))
                    .OrderBy(b => Math.Pow((b.MinX + b.MaxX) / 2.0 - x, 2) + Math.Pow((b.MinY + b.MaxY) / 2.0 - y, 2))
                    .First();
                view.InsetView.DrawingToPixel(text.MinX, text.MaxY, out double x0, out double y0);
                view.InsetView.DrawingToPixel(text.MaxX, text.MinY, out double x1, out double y1);
                string shown = $"{x0},{y0} {x1},{y1} at x{view.InsetZoom} in {view.InsetFrame}";

                Assert.True(x0 >= 5.0 && y0 >= 5.0, shown);
                Assert.True(x1 <= view.InsetFrame.Width - 5.0 && y1 <= view.InsetFrame.Height - 5.0, shown);
            });
        }

        [Theory]
        [InlineData(298, 166, 1.0)]
        [InlineData(298, 188, 1.5)]
        [InlineData(432, 340, 1.0)]
        public void EveryFieldsDistanceStandsInItsMagnifierAtOneOfTheFourZooms(double width, double height, double dpi)
        {
            OnView(width, height, (editor, view) =>
            {
                view.DpiOverride = dpi;
                view.Redraw();
                var faults = new List<string>();
                int shown = 0;

                foreach (string tab in editor.TabChips.Select(t => t.Name).ToList())
                {
                    editor.Tab = tab;

                    foreach (
                        string key in editor
                            .Fields.Where(f => f.Kind != DimFieldKind.Header)
                            .Select(f => f.PreviewKey)
                            .ToList()
                    )
                    {
                        Focus(editor, tab, key, view);

                        if (view.Magnified == null)
                        {
                            continue;
                        }

                        shown++;
                        CadStyleMeasure m = view.Magnified;
                        view.InsetView.DrawingToPixel(m.From.X, m.From.Y, out double x0, out double y0);
                        view.InsetView.DrawingToPixel(m.To.X, m.To.Y, out double x1, out double y1);
                        var inset = new Rect(0, 0, view.InsetFrame.Width * dpi, view.InsetFrame.Height * dpi);

                        if (
                            !inset.Contains(new Point(x0, y0))
                            || !inset.Contains(new Point(x1, y1))
                            || !new[] { 2.0, 3.0, 4.0, 8.0 }.Contains(view.InsetZoom)
                        )
                        {
                            faults.Add($"{tab} {key} x{view.InsetZoom}: {x0},{y0} {x1},{y1} in {inset}");
                        }
                    }
                }

                Assert.True(faults.Count == 0, string.Join("\n", faults));
                Assert.True(shown >= 5, "magnified " + shown);
            });
        }
    }
}
