using System;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// PREVIEWFILTER, as AutoCAD 2021's: the objects the highlight under the cursor and the selection preview leave out, 3 by
    /// default (objects on locked layers and in external references).
    /// </summary>
    public sealed class PreviewFilterTests
    {
        private const int Width = 800;
        private const int Height = 600;

        /// <summary>Runs a test on an STA thread with a canvas of the drawing showing -10, -50 to 110, 50.</summary>
        private static void OnCanvas(CadDocument document, Action<CadCanvas> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    var view = new CadView(Width, Height);
                    view.ZoomTo(new DisplayBox(-10, -50, 110, 50), 0.0);
                    var canvas = new CadCanvas
                    {
                        Document = document,
                        Space = document.ModelSpace,
                        View = view,
                        SelectByDragging = true,
                    };

                    try
                    {
                        canvas.Measure(new Size(Width, Height));
                        canvas.Arrange(new Rect(0, 0, Width, Height));
                        canvas.RenderNow();
                        test(canvas);
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }

        /// <summary>The cursor moved to a point of the drawing, and the handle of what is highlighted under it, or null.</summary>
        private static string HoverAt(CadCanvas canvas, double x, double y)
        {
            CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(0, 0));
            CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, CanvasMouseTests.At(canvas, x, y));
            return canvas.Options.Hover;
        }

        private static DxfLine Line(DxfDatabase database, string layer = null)
        {
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));

            if (layer != null)
            {
                line.Layer = layer;
            }

            database.ModelSpace.AppendEntity(line);
            return line;
        }

        /// <summary>A drawing that attaches a drawing of a line from (0, 0) to (100, 0) as an external reference.</summary>
        private static CadDocument WithXref(TestFolder folder, bool attached, out string handle)
        {
            var xref = new DxfDatabase("AC1027");
            var dep = new DxfBlockTableRecord { Name = "DEP" };
            xref.BlockTable.Add(dep);
            dep.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            xref.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), dep));
            folder.Write("xref.dxf", xref);

            var host = new DxfDatabase("AC1027");
            DxfBlockTableRecord block;

            if (attached)
            {
                block = host.AttachXref("xref.dxf", "xref");
            }
            else
            {
                block = new DxfBlockTableRecord { Name = "PLAIN" };
                host.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            }

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            host.ModelSpace.AppendEntity(insert);
            handle = insert.Handle;
            return CadDocument.Open(folder.Write("host.dxf", host));
        }

        [Fact]
        public void ByDefault_AReferenceToAnExternalReference_IsNotHighlightedUnderTheCursor()
        {
            using (var folder = new TestFolder())
            {
                CadDocument document = WithXref(folder, true, out string handle);
                Assert.True(((DxfBlockReference)document.FindEntity(handle)).BlockTableRecord.IsFromExternalReference);

                OnCanvas(document, canvas =>
                {
                    Assert.Equal(3, canvas.PreviewFilter);
                    Assert.Null(HoverAt(canvas, 50, 0));
                });
            }
        }

        [Fact]
        public void WithoutBit2_AReferenceToAnExternalReference_IsHighlightedUnderTheCursor()
        {
            using (var folder = new TestFolder())
            {
                CadDocument document = WithXref(folder, true, out string handle);

                OnCanvas(document, canvas =>
                {
                    canvas.PreviewFilter = 1;
                    Assert.Equal(handle, HoverAt(canvas, 50, 0));
                });
            }
        }

        [Fact]
        public void ByDefault_APlainBlockReference_IsHighlightedUnderTheCursor()
        {
            using (var folder = new TestFolder())
            {
                CadDocument document = WithXref(folder, false, out string handle);
                OnCanvas(document, canvas => Assert.Equal(handle, HoverAt(canvas, 50, 0)));
            }
        }

        [Fact]
        public void ALineOnALockedLayer_IsHighlightedOnlyWithoutBit1()
        {
            var database = new DxfDatabase("AC1027");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            DxfLine line = Line(database, "LOCKED");
            CadDocument document = CadDocument.From(database, "locked.dxf");

            OnCanvas(document, canvas =>
            {
                Assert.Null(HoverAt(canvas, 50, 0));
                canvas.PreviewFilter = 2;
                Assert.Equal(line.Handle, HoverAt(canvas, 50, 0));
                canvas.PreviewFilter = 3;
                Assert.Null(HoverAt(canvas, 50, 0));
            });
        }

        [Fact]
        public void AHatch_IsHighlightedOnlyWithoutBit16_AndAnMTextWithoutBit8()
        {
            var database = new DxfDatabase("AC1027");
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(40, 0), new GeoPoint2(40, 30), new GeoPoint2(0, 30) },
                null
            );
            database.ModelSpace.AppendEntity(hatch);
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(60, 20, 0),
                TextHeight = 8.0,
                Width = 40.0,
                Contents = "Plate",
            };
            database.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(database, "kinds.dxf");

            OnCanvas(document, canvas =>
            {
                Assert.Equal(hatch.Handle, HoverAt(canvas, 20, 0));
                Assert.Equal(mtext.Handle, HoverAt(canvas, 65, 16));
                canvas.PreviewFilter = 3 | 16;
                Assert.Null(HoverAt(canvas, 20, 0));
                Assert.Equal(mtext.Handle, HoverAt(canvas, 65, 16));
                canvas.PreviewFilter = 3 | 8;
                Assert.Equal(hatch.Handle, HoverAt(canvas, 20, 0));
                Assert.Null(HoverAt(canvas, 65, 16));
            });
        }

        [Fact]
        public void AMemberOfAGroup_IsHighlightedOnlyWithoutBit32_AndATableWithoutBit4()
        {
            var database = new DxfDatabase("AC1027");
            DxfLine grouped = Line(database);
            var other = new DxfLine(new GeoPoint3(0, 30, 0), new GeoPoint3(100, 30, 0));
            database.ModelSpace.AppendEntity(other);
            var group = new DxfGroup("Pair", true);
            database.GroupDictionary.SetAt("PAIR", group);
            group.Append(new DxfEntity[] { grouped });
            var table = new DxfTable(new GeoPoint3(20, -10, 0), 2, 2, 10.0, 20.0);
            database.ModelSpace.AppendEntity(table);
            CadDocument document = CadDocument.From(database, "group-table.dxf");

            OnCanvas(document, canvas =>
            {
                Assert.Equal(grouped.Handle, HoverAt(canvas, 80, 0));
                canvas.PreviewFilter = 3 | 32;
                Assert.Null(HoverAt(canvas, 80, 0));
                Assert.Equal(other.Handle, HoverAt(canvas, 80, 30));
                canvas.PreviewFilter = 3;
                Assert.Equal(grouped.Handle, HoverAt(canvas, 80, 0));

                Assert.Equal(table.Handle, HoverAt(canvas, 30, -10));
                canvas.PreviewFilter = 3 | 4;
                Assert.Null(HoverAt(canvas, 30, -10));
                Assert.Equal(grouped.Handle, HoverAt(canvas, 80, 0));
            });
        }

        [Fact]
        public void ABoxOverAReferenceToAnExternalReference_PreviewsItOnlyWithoutBit2()
        {
            using (var folder = new TestFolder())
            {
                CadDocument document = WithXref(folder, true, out string handle);

                OnCanvas(document, canvas =>
                {
                    Point start = CanvasMouseTests.At(canvas, -5, -30);
                    Point end = CanvasMouseTests.At(canvas, 105, 30);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, start);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, start);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, end);
                    canvas.RenderNow();
                    Assert.Empty(canvas.Options.Preview);

                    canvas.PreviewFilter = 1;
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, end);
                    canvas.RenderNow();
                    Assert.Contains(handle, canvas.Options.Preview);
                });
            }
        }

        [Fact]
        public void PreviewFilter_SetInTheSession_IsKeptInTheSettings_AndStartsAt3()
        {
            var model = new MainViewModel();
            DxfDatabase database = CadTemplate.CreateMetric();
            model.OpenDocument(CadDocument.From(database, "filter.dxf"), "filter.dxf");
            CadSystemVariable variable = model.Session.Registry.FindVariable("PREVIEWFILTER");

            Assert.Equal("3", variable.GetValue(model.Session));
            Assert.Equal(3, model.Settings.SavedWhole("PREVIEWFILTER", 3));
            Assert.Null(variable.SetFromText(model.Session, "35"));
            Assert.Equal(35, model.Settings.SavedWhole("PREVIEWFILTER", 3));
        }
    }

    /// <summary>The cost of PREVIEWFILTER's bit 32 (objects in groups) over many groups.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class PreviewFilterSpeedTests
    {
        private readonly ITestOutputHelper _output;

        /// <summary>Initializes the timing test with xUnit output.</summary>
        public PreviewFilterSpeedTests(ITestOutputHelper output) => _output = output;

        /// <summary>
        /// A crossing box over 10 000 lines, every one a member of one of 1 000 groups of 10, with bit 32 on: the preview of a
        /// tick is made from one set of the grouped handles, where asking each line whether it is in a group went over the
        /// members of every group (10 000 lines by 10 000 members: 3.3 s a tick, 0.15 s the limit).
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void ACrossingBoxOverTenThousandGroupedLines_WithBit32_IsPreviewedInOneSetOfTheGroupedHandles()
        {
            var database = new DxfDatabase("AC1027");
            var lines = new System.Collections.Generic.List<DxfEntity>();

            for (int i = 0; i < 10000; i++)
            {
                double x = (i % 100) * 10.0;
                double y = (i / 100) * 10.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y, 0));
                database.ModelSpace.AppendEntity(line);
                lines.Add(line);
            }

            for (int g = 0; g < 1000; g++)
            {
                var group = new DxfGroup("G" + g, true);
                database.GroupDictionary.SetAt("G" + g, group);
                group.Append(lines.GetRange(g * 10, 10).ToArray());
            }

            CadDocument document = CadDocument.From(database, "grouped-10k.dxf");
            document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    var view = new CadView(Width, Height);
                    view.ZoomTo(document.GetDisplay(document.ModelSpace).Bounds);
                    var canvas = new CadCanvas
                    {
                        Document = document,
                        Space = document.ModelSpace,
                        View = view,
                        SelectByDragging = true,
                        PreviewFilter = 35,
                    };

                    try
                    {
                        canvas.Measure(new Size(Width, Height));
                        canvas.Arrange(new Rect(0, 0, Width, Height));
                        canvas.RenderNow();
                        var start = new Point(750, 550);
                        var near = new Point(60, 60);
                        CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, start);
                        CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, start);
                        CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, near);
                        canvas.RenderNow();

                        TimeSpan best = SpeedGuard.AssertWithin(
                            0.15,
                            () =>
                            {
                                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, near);
                                canvas.RenderNow();
                            },
                            attempts: 5
                        );

                        // Every line is grouped, so none is previewed.
                        Assert.Empty(canvas.Options.Preview);
                        _output.WriteLine(
                            "bit 32 box preview tick: best " + best.TotalMilliseconds.ToString("0.0") + " ms"
                        );
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }

        private const int Width = 800;
        private const int Height = 600;
    }
}
