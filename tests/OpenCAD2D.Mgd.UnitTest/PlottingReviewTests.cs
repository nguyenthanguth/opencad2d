using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Hosting;
using OpenCAD2D.PlottingServices;
using OpenCAD2D.Runtime;
using OpenCAD2D.Wpf;
using Xunit;
using Exception = System.Exception;
using Line = OpenCAD2D.DatabaseServices.Line;
using PlotType = OpenCAD2D.DatabaseServices.PlotType;

namespace OpenCAD2D.Mgd.UnitTest
{
    // What the review of M30 attacked, in the app of PlottingWindowTests.
    public sealed partial class PlottingWindowTests
    {
        private static void Change(Database db, Action<Transaction, BlockTableRecord> change)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var space = (BlockTableRecord)
                tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
            change(tr, space);
            tr.Commit();
        }

        private static void AddCircle(Database db) => Change(db, (tr, space) =>
            {
                var circle = new Circle(new Point3d(50, 50, 0), Vector3d.ZAxis, 30);
                space.AppendEntity(circle);
                tr.AddNewlyCreatedDBObject(circle, true);
            });

        private static void EraseFirst(Database db) =>
            Change(db, (tr, space) => tr.GetObject(space.Cast<ObjectId>().First(), OpenMode.ForWrite).Erase());

        private static void FreezeLayer(Database db) => Change(db, (tr, space) =>
            {
                var layers = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                var layer = (LayerTableRecord)tr.GetObject(layers["Gone"], OpenMode.ForWrite);
                layer.IsOff = true;
            });

        // A layer of its own holding the first line, and in Layout1 a viewport on model space.
        private static void WithViewport(Database db)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var layers = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForWrite);
            var layer = new LayerTableRecord { Name = "Gone" };
            layers.Add(layer);
            tr.AddNewlyCreatedDBObject(layer, true);
            var model = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            var line = new Line(new Point3d(0, 20, 0), new Point3d(200, 20, 0)) { Layer = "Gone" };
            model.AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
            new LayoutManager(db).CurrentLayout = "Layout1";
            var sheet = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            var viewport = new Viewport
            {
                CenterPoint = new Point3d(140, 100, 0),
                Width = 250,
                Height = 180,
            };
            sheet.AppendEntity(viewport);
            tr.AddNewlyCreatedDBObject(viewport, true);
            viewport.ViewCenter = new Point2d(100, 50);
            viewport.ViewHeight = 150;
            viewport.On = true;
            tr.Commit();
        }

        // A PDF numbers its graphics states across the pages of a file, so the same page reads /G3 in one file and /G4 in
        // another.
        private static string Unnamed(string page) =>
            System.Text.RegularExpressions.Regex.Replace(page, @"/G\d+ gs", "/G gs");

        [Theory]
        [InlineData("Model", false, "add")]
        [InlineData("Model", true, "add")]
        [InlineData("Model", true, "erase")]
        [InlineData("Model", true, "freeze")]
        [InlineData("Model", false, "freeze")]
        [InlineData("Layout1", false, "add")]
        [InlineData("Layout1", true, "add")]
        [InlineData("Layout1", true, "erase")]
        [InlineData("Layout1", true, "freeze")]
        [InlineData("Layout1", false, "freeze")]
        public void TheNextPageShowsWhatTheToolChanged(string layout, bool transparent, string change) =>
            InApp(app =>
            {
                string both = app.At("both.pdf");
                string after = app.At("after.pdf");
                app.Tool(WithViewport);
                app.Tool(db =>
                {
                    new LayoutManager(db).CurrentLayout = layout;
                    PlotInfo info;

                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        PlotSettings setup = Setup(db, tr, layout, Fit);

                        if (layout != "Model")
                        {
                            PlotSettingsValidator.Current.SetPlotType(setup, PlotType.Layout);
                        }

                        setup.PlotTransparency = transparent;
                        info = Info(db, layout, setup);
                        tr.Commit();
                    }

                    using (PlotEngine engine = PlotFactory.CreatePublishEngine())
                    {
                        engine.BeginPlot(null, null);
                        engine.BeginDocument(info, "plan", null, 1, true, both);
                        var page = new PlotPageInfo();
                        engine.BeginPage(page, info, false, null);
                        engine.BeginGenerateGraphics(null);
                        engine.EndGenerateGraphics(null);
                        engine.EndPage(null);
                        engine.BeginPage(page, info, true, null);
                        // Between BeginPage and the drawing of the page.
                        (
                            change == "add" ? AddCircle
                            : change == "erase" ? (Action<Database>)EraseFirst
                            : FreezeLayer
                        )(db);
                        engine.BeginGenerateGraphics(null);
                        engine.EndGenerateGraphics(null);
                        engine.EndPage(null);
                        engine.EndDocument(null);
                        engine.EndPlot(null);
                    }

                    Plot(info, after);
                });
                IReadOnlyList<string> pages = Pages(both);
                IReadOnlyList<string> final = Pages(after);
                Assert.Equal(2, pages.Count);
                Assert.True(final[0] != pages[0], "the change does not show at all");
                Assert.True(Unnamed(final[0]) == Unnamed(pages[1]), "the second page is not the drawing as it is then");
            });

        [Fact]
        public void TheAppsPlotsOnSeveralThreads_LeaveNoPlotUnderWay()
        {
            var listener = AppPlots.Instance;
            Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ =>
            {
                for (int i = 0; i < 200_000; i++)
                {
                    listener.BeginPlot();
                    listener.EndPlot(false);
                }
            });
            Assert.Equal(0, AppPlots.UnderWay);
        }

        // Every public call of the engine in every state, in random orders: what is in order is done, what is not is
        // eInvalidEngineState (a disposed engine's NullReferenceException), a file is there only once its document ended,
        // and the next engine works.
        [Fact]
        public void EveryCallInEveryState_IsDoneOrRefused_AndNeverBlocksTheNextPlot() =>
            InApp(app =>
            {
                string[] calls =
                {
                    "BeginPlot",
                    "BeginDocument",
                    "BeginPage",
                    "BeginGenerateGraphics",
                    "EndGenerateGraphics",
                    "EndPage",
                    "EndDocument",
                    "EndPlot",
                    "Destroy",
                    "Dispose",
                    "get_IsBackgroundPackaging",
                };
                Assert.Equal(
                    calls.OrderBy(c => c, StringComparer.Ordinal),
                    typeof(PlotEngine)
                        .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                        .Select(m => m.Name)
                        .Append("Dispose")
                        .OrderBy(c => c, StringComparer.Ordinal)
                );
                string file = app.At("state.pdf");
                app.Tool(db =>
                {
                    PlotInfo info;

                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        info = Info(db, "Model", Setup(db, tr, "Model", Fit));
                        tr.Commit();
                    }

                    var random = new Random(30);
                    int files = 0;

                    for (int run = 0; run < 2000; run++)
                    {
                        File.Delete(file);
                        PlotEngine engine = PlotFactory.CreatePublishEngine();
                        string state = "Made";
                        bool last = false;
                        int pages = 0;
                        bool written = false;
                        var done = new List<string>();

                        for (int step = 0; step < 40; step++)
                        {
                            string next =
                                state == "Made" ? "BeginPlot"
                                : state == "Plot" ? (random.Next(3) == 0 ? "EndPlot" : "BeginDocument")
                                : state == "Document" ? (last || random.Next(3) == 0 ? "EndDocument" : "BeginPage")
                                : state == "Page" ? "BeginGenerateGraphics"
                                : state == "Graphics" ? "EndGenerateGraphics"
                                : "EndPage";
                            string call = random.Next(4) == 0 ? calls[random.Next(calls.Length)] : next;

                            if ((call == "Destroy" || call == "Dispose") && random.Next(5) != 0)
                            {
                                call = next;
                            }

                            bool lastPage = random.Next(2) == 0;
                            bool allowed =
                                state != "Disposed"
                                && call switch
                                {
                                    "BeginPlot" => state == "Made",
                                    "BeginDocument" => state == "Plot",
                                    "BeginPage" => state == "Document" && !last,
                                    "BeginGenerateGraphics" => state == "Page",
                                    "EndGenerateGraphics" => state == "Graphics",
                                    "EndPage" => state is "Page" or "Drawn",
                                    "EndDocument" => state == "Document",
                                    "EndPlot" => state == "Plot",
                                    _ => true,
                                };
                            object[] args = call switch
                            {
                                "BeginPlot" => new object[] { null, null },
                                "BeginDocument" => new object[] { info, "plan", null, 1, true, file },
                                "BeginPage" => new object[] { new PlotPageInfo(), info, lastPage, null },
                                "Destroy" or "Dispose" or "get_IsBackgroundPackaging" => Array.Empty<object>(),
                                _ => new object[] { null },
                            };
                            MethodInfo method = typeof(PlotEngine).GetMethod(call)
                                ?? typeof(DisposableWrapper).GetMethod(call);
                            done.Add(call);
                            Exception thrown = null;

                            try
                            {
                                method.Invoke(engine, args);
                            }
                            catch (TargetInvocationException e)
                            {
                                thrown = e.InnerException;
                            }

                            string told = "run " + run + ": " + string.Join(" ", done) + " in " + state + ": " + thrown;

                            if (call is "Destroy" or "Dispose")
                            {
                                Assert.True(thrown == null, told);
                                state = "Disposed";
                            }
                            else if (state == "Disposed")
                            {
                                Assert.True(thrown is NullReferenceException, told);
                            }
                            else if (!allowed)
                            {
                                Assert.True(
                                    thrown is Runtime.Exception r
                                        && r.ErrorStatus == Runtime.ErrorStatus.InvalidEngineState,
                                    told
                                );
                            }
                            else
                            {
                                Assert.True(thrown == null, told);

                                if (call == "BeginDocument")
                                {
                                    last = false;
                                    pages = 0;
                                    File.Delete(file);
                                    written = false;
                                }
                                else if (call == "BeginPage")
                                {
                                    last = lastPage;
                                }
                                else if (call == "EndGenerateGraphics" || (call == "EndPage" && state == "Page"))
                                {
                                    pages++;
                                }
                                else if (call == "EndDocument" && pages > 0)
                                {
                                    written = true;
                                    files++;
                                }

                                state = call switch
                                {
                                    "BeginPlot" => "Plot",
                                    "BeginDocument" => "Document",
                                    "BeginPage" => "Page",
                                    "BeginGenerateGraphics" => "Graphics",
                                    "EndGenerateGraphics" => "Drawn",
                                    "EndPage" => "Document",
                                    "EndDocument" => "Plot",
                                    "EndPlot" => "Made",
                                    _ => state,
                                };
                            }

                            Assert.True(written == File.Exists(file), "file: " + told);
                        }

                        engine.Dispose();
                        Assert.Equal(ProcessPlotState.NotPlotting, PlotFactory.ProcessPlotState);
                    }

                    Assert.True(files > 500, "files written " + files);
                });
                Assert.Empty(Directory.GetFiles(app.Folder, "*.tmp"));
            });

        [Fact]
        public void AChangeInATransactionStillOpen_IsOnTheNextPage() =>
            InApp(app =>
            {
                string both = app.At("both.pdf");
                string after = app.At("after.pdf");
                app.Tool(db =>
                {
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    PlotSettings setup = Setup(db, tr, "Model", Fit);
                    setup.PlotTransparency = true;
                    PlotInfo info = Info(db, "Model", setup);

                    using (PlotEngine engine = PlotFactory.CreatePublishEngine())
                    {
                        engine.BeginPlot(null, null);
                        engine.BeginDocument(info, "plan", null, 1, true, both);
                        Page(engine, info, false);
                        var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                        var circle = new Circle(new Point3d(50, 50, 0), Vector3d.ZAxis, 30);
                        space.AppendEntity(circle);
                        tr.AddNewlyCreatedDBObject(circle, true);
                        Page(engine, info, true);
                        engine.EndDocument(null);
                        engine.EndPlot(null);
                    }

                    tr.Commit();
                    Plot(info, after);
                });
                Assert.NotEqual(Pages(both)[0], Pages(both)[1]);
                Assert.Equal(Pages(after)[0], Pages(both)[1]);
            });

        // A page stopped half way, as by Esc: the pages drawn so far are not written as if they were whole.
        [Fact]
        public void APageThatFailsHalfWay_WritesNoFile() =>
            InApp(app =>
            {
                app.Tool(db => Change(db, (tr, space) =>
                    {
                        for (int i = 0; i < 20_000; i++)
                        {
                            var line = new Line(new Point3d(0, i * 0.01, 0), new Point3d(200, i * 0.01, 0));
                            space.AppendEntity(line);
                            tr.AddNewlyCreatedDBObject(line, true);
                        }
                    }));
                CadDocument document = app.Model.Document;
                var settings = CadPlotSettings.Read(document, document.CurrentSpace);
                settings.UseDevice(CadPlotSettings.PdfDevice);
                var job = new CadPlotJob(document.CurrentSpace, settings, new DisplayBox(0, 0, 200, 200), null);
                var output = new CadPlotOutputRequest();
                app.Session.Request("PLOTOUTPUT", document, output);
                using ICadPlotPages pages = output.Pages;

                Exception stopped = null;

                // The first page takes the meter to stop by; the second is drawn once it is cancelled, on a thread that has
                // no meter of its own, so that the page is laid and then stopped as it is drawn.
                using (CadProgressMeter meter = app.Session.Progress.Start("x", null, true).MakeCurrent())
                {
                    pages.Add(document, job, true);
                    meter.Cancel();
                    var other = new System.Threading.Thread(() =>
                        stopped = Record.Exception(() => pages.Add(document, job, false))
                    );
                    other.Start();
                    other.Join();
                }

                Assert.IsAssignableFrom<OperationCanceledException>(stopped);
                string file = app.At("half.pdf");
                Assert.Throws<InvalidOperationException>(() => pages.Write(file));
                Assert.False(File.Exists(file));
            });

        // What every plot event of one document and one page is told as, the file's name by itself.
        private static List<string> Hear(Action plot, bool throwing = false)
        {
            var heard = new List<string>();
            var manager = new PlotReactorManager();
            BeginPlotEventHandler begin = (s, e) => heard.Add("BeginPlot");
            BeginDocumentEventHandler document = (s, e) =>
                heard.Add("BeginDocument " + System.IO.Path.GetFileName(e.FileName));
            BeginPageEventHandler page = (s, e) =>
            {
                heard.Add(
                    "BeginPage " + (e.PlotInfo.Layout.IsNull ? "?" : LayoutName(e.PlotInfo.Layout)) + " " + e.LastPage
                );

                if (throwing)
                {
                    throw new InvalidOperationException("a handler of a tool");
                }
            };
            EndPageEventHandler pageEnd = (s, e) => heard.Add("EndPage " + e.Status);
            EndDocumentEventHandler documentEnd = (s, e) => heard.Add("EndDocument " + e.Status);
            EndPlotEventHandler end = (s, e) => heard.Add("EndPlot " + e.Status);
            manager.BeginPlot += begin;
            manager.BeginDocument += document;
            manager.BeginPage += page;
            manager.EndPage += pageEnd;
            manager.EndDocument += documentEnd;
            manager.EndPlot += end;

            try
            {
                plot();
            }
            finally
            {
                manager.BeginPlot -= begin;
                manager.BeginDocument -= document;
                manager.BeginPage -= page;
                manager.EndPage -= pageEnd;
                manager.EndDocument -= documentEnd;
                manager.EndPlot -= end;
            }

            return heard;
        }

        private static string LayoutName(ObjectId id)
        {
            using Transaction tr = id.Database.TransactionManager.StartOpenCloseTransaction();
            return ((Layout)tr.GetObject(id, OpenMode.ForRead)).LayoutName;
        }

        private static string[] OneDocument(string file, params string[] layouts) =>
            new[] { "BeginPlot", "BeginDocument " + file }
                .Concat(
                    layouts.SelectMany(
                        (name, i) => new[] { "BeginPage " + name + " " + (i == layouts.Length - 1), "EndPage Continue" }
                    )
                )
                .Concat(new[] { "EndDocument Continue", "EndPlot Continue" })
                .ToArray();

        [Fact]
        public void PublishToAPrinter_IsToldOfEachSheet() =>
            InApp(app =>
            {
                app.Tool(db =>
                {
                    foreach (string name in new[] { "Model", "Layout1" })
                    {
                        new LayoutManager(db).CurrentLayout = name;
                        using Transaction tr = db.TransactionManager.StartTransaction();
                        var layout = (Layout)tr.GetObject(LayoutId(db, name), OpenMode.ForWrite);
                        PlotSettingsValidator.Current.SetPlotConfigurationName(layout, "Office printer", null);
                        var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                        var line = new Line(new Point3d(20, 20, 0), new Point3d(100, 80, 0));
                        space.AppendEntity(line);
                        tr.AddNewlyCreatedDBObject(line, true);
                        tr.Commit();
                    }

                    new LayoutManager(db).CurrentLayout = "Model";
                });
                app.Model.ShowPublish = dialog =>
                {
                    dialog.Options.PublishTo = CadPublishTo.PlotterNamedInPageSetup;
                    return true;
                };
                List<string> heard = Hear(() => app.Session.Feed("PUBLISH"), throwing: true);
                string said = string.Join("\n", app.Session.History);
                Assert.True(app.Printer.Jobs.Count == 2, said);
                Assert.Equal(OneDocument(string.Empty, "Model").Concat(OneDocument(string.Empty, "Layout1")), heard);
                Assert.Equal(ProcessPlotState.NotPlotting, PlotFactory.ProcessPlotState);
            });

        [Fact]
        public void PublishToOnePdf_IsToldOnce_AlsoWithAHandlerThatThrows() =>
            InApp(app =>
            {
                app.Tool(db =>
                {
                    new LayoutManager(db).CurrentLayout = "Layout1";
                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                        var line = new Line(new Point3d(20, 20, 0), new Point3d(100, 80, 0));
                        space.AppendEntity(line);
                        tr.AddNewlyCreatedDBObject(line, true);
                        tr.Commit();
                    }

                    new LayoutManager(db).CurrentLayout = "Model";
                });
                var list = new CadPublishList(app.Model.Document) { Session = app.Session };
                list.AddCurrentDrawing();
                list.Options.OutputFolder = app.Folder;
                CadPublishResult result = null;
                List<string> heard = Hear(
                    () => result = CadPublisher.Publish(list, Array.Empty<IPlotPrinter>(), null, default),
                    throwing: true
                );
                Assert.Single(result.Files);
                Assert.Equal(OneDocument(System.IO.Path.GetFileName(result.Files[0]), "Model", "Layout1"), heard);
            });

        // As AutoCAD 2021's CommandFlags.Session command and as a command that has asked, both off the window's thread.
        [Theory]
        [InlineData(CommandFlags.Session)]
        [InlineData(CommandFlags.Modal)]
        public void APrinterAndAPreview_FromACommandThatAsked(CommandFlags flags) =>
            InApp(app =>
            {
                var heard = new List<string>();
                app.Session.Registry.Add(new CadCommand("ASKPLOT", c => CadCodeRun.Body(c, () => ToolRun.Run(
                                () =>
                                {
                                    ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Editor.GetString(
                                        "\nName: "
                                    );
                                    Database db = app.Database;
                                    using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
                                    var own = (Layout)tr.GetObject(LayoutId(db, "Model"), OpenMode.ForRead);
                                    var setup = new PlotSettings(true);
                                    setup.CopyFrom(own);
                                    PlotSettingsValidator v = PlotSettingsValidator.Current;
                                    v.SetPlotConfigurationName(setup, "Office printer", null);
                                    Fit(v, setup);
                                    PlotInfo info = Info(db, "Model", setup);
                                    heard.AddRange(Hear(() => Plot(info, null, 1, false)));
                                    var answer = new PreviewEndPlotInfo();
                                    using PlotEngine engine = PlotFactory.CreatePreviewEngine(0);
                                    engine.BeginPlot(null, null);
                                    engine.BeginDocument(info, "plan", null, 1, false, null);
                                    engine.BeginPage(new PlotPageInfo(), info, true, null);
                                    engine.BeginGenerateGraphics(null);
                                    engine.EndGenerateGraphics(null);
                                    engine.EndPage(answer);
                                    engine.EndDocument(null);
                                    engine.EndPlot(null);
                                },
                                flags
                            ))));
                app.Session.Feed("ASKPLOT");
                app.Session.Feed("x");
                string said = string.Join("\n", app.Session.History);
                Assert.False(app.Session.IsRunning, said);
                Assert.True(app.Printer.Jobs.Count == 1 && app.Previews.Count == 1, said);
                Assert.Equal(OneDocument(string.Empty, "Model"), heard);
                Assert.Equal("Model", new LayoutManager(app.Database).CurrentLayout);
            });

        [Fact]
        public void ADrawingReadInTheBackground_WithAPictureAndAnXref_PlotsAsTheOneOpen() =>
            InApp(app =>
            {
                string png = app.At("picture.png");
                string part = app.At("part.dwg");
                string dwg = app.At("main.dwg");
                string open = app.At("open.pdf");
                string sidePdf = app.At("side.pdf");
                app.Tool(db =>
                {
                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        PlotSettings image = Setup(db, tr, "Model", Fit);
                        PlotSettingsValidator.Current.SetPlotConfigurationName(image, "PublishToWeb PNG.pc3", null);
                        Plot(Info(db, "Model", image), png);
                        tr.Commit();
                    }

                    db.SaveAs(part, DwgVersion.Current);
                });
                app.Tool(db =>
                {
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                    ObjectId xref = db.AttachXref(part, "part");
                    var insert = new BlockReference(new Point3d(300, 0, 0), xref);
                    space.AppendEntity(insert);
                    tr.AddNewlyCreatedDBObject(insert, true);
                    var definition = new RasterImageDef { SourceFileName = png };
                    definition.Load();
                    ObjectId dictionaryId = RasterImageDef.GetImageDictionary(db);

                    if (dictionaryId.IsNull)
                    {
                        dictionaryId = RasterImageDef.CreateImageDictionary(db);
                    }

                    var dictionary = (DBDictionary)tr.GetObject(dictionaryId, OpenMode.ForWrite);
                    ObjectId definitionId = dictionary.SetAt("picture", definition);
                    tr.AddNewlyCreatedDBObject(definition, true);
                    var raster = new RasterImage { ImageDefId = definitionId };
                    raster.Orientation = new CoordinateSystem3d(
                        new Point3d(0, 150, 0),
                        new Vector3d(100, 0, 0),
                        new Vector3d(0, 70, 0)
                    );
                    space.AppendEntity(raster);
                    tr.AddNewlyCreatedDBObject(raster, true);
                    raster.AssociateRasterDef(definition);
                    tr.Commit();
                });
                app.Tool(db =>
                {
                    db.SaveAs(dwg, DwgVersion.Current);

                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        Plot(Info(db, "Model", Setup(db, tr, "Model", Fit)), open);
                        tr.Commit();
                    }

                    using var side = new Database(false, true);
                    side.ReadDwgFile(dwg, FileOpenMode.OpenForReadAndAllShare, true, null);
                    side.ResolveXrefs(true, false);
                    PlotSettings setup;

                    using (Transaction tr = side.TransactionManager.StartTransaction())
                    {
                        setup = Setup(side, tr, "Model", Fit);
                        tr.Commit();
                    }

                    HostApplicationServices.WorkingDatabase = side;

                    try
                    {
                        Plot(Info(side, "Model", setup), sidePdf);
                    }
                    finally
                    {
                        HostApplicationServices.WorkingDatabase = null;
                    }
                });
                Assert.Equal(Unnamed(Pages(open)[0]), Unnamed(Pages(sidePdf)[0]));
                long whole = new FileInfo(open).Length;
                Assert.InRange(new FileInfo(sidePdf).Length, whole - 200, whole + 200);
                Assert.Equal("Model", new LayoutManager(app.Database).CurrentLayout);
            });

        [Fact]
        public void ADrawingClosedInTheMiddle_LeavesNoFile_AndTheNextPlotWorks() =>
            InApp(app =>
            {
                string file = app.At("gone.pdf");
                string next = app.At("next.pdf");
                app.Tool(db =>
                {
                    string dwg = app.At("side.dwg");
                    db.SaveAs(dwg, DwgVersion.Current);
                    var side = new Database(false, true);
                    side.ReadDwgFile(dwg, FileOpenMode.OpenForReadAndAllShare, true, null);
                    PlotSettings setup;

                    using (Transaction tr = side.TransactionManager.StartTransaction())
                    {
                        setup = Setup(side, tr, "Model", Fit);
                        tr.Commit();
                    }

                    HostApplicationServices.WorkingDatabase = side;
                    PlotInfo info = Info(side, "Model", setup);
                    Exception thrown;

                    using (PlotEngine engine = PlotFactory.CreatePublishEngine())
                    {
                        engine.BeginPlot(null, null);
                        engine.BeginDocument(info, "plan", null, 1, true, file);
                        engine.BeginPage(new PlotPageInfo(), info, true, null);
                        HostApplicationServices.WorkingDatabase = null;
                        side.Dispose();
                        thrown = Record.Exception(() =>
                        {
                            engine.BeginGenerateGraphics(null);
                            engine.EndGenerateGraphics(null);
                        });
                    }

                    Assert.True(thrown is null or Runtime.Exception, thrown?.ToString());
                    using Transaction own = db.TransactionManager.StartTransaction();
                    Plot(Info(db, "Model", Setup(db, own, "Model", Fit)), next);
                });
                Assert.False(File.Exists(file));
                Assert.True(File.Exists(next));
            });

        [Fact]
        public void APlotOfATransactionThenAborted_LeavesNothingBehind() =>
            InApp(app =>
            {
                string before = app.At("before.pdf");
                string within = app.At("within.pdf");
                string after = app.At("after.pdf");
                app.Tool(db =>
                {
                    PlotInfo info;

                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        info = Info(db, "Model", Setup(db, tr, "Model", Fit));
                        tr.Commit();
                    }

                    Plot(info, before);

                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                        var circle = new Circle(new Point3d(50, 50, 0), Vector3d.ZAxis, 30);
                        space.AppendEntity(circle);
                        tr.AddNewlyCreatedDBObject(circle, true);
                        Plot(info, within);
                        tr.Abort();
                    }

                    Plot(info, after);
                });
                Assert.NotEqual(Pages(before)[0], Pages(within)[0]);
                Assert.Equal(Pages(before)[0], Pages(after)[0]);
            });

        // AutoCAD 2021's answers for the same source on a rectangle 200 by 100: the sheet, and the box of the rectangle on
        // the sheet in millimetres as a viewer shows it (left, bottom, right, top; its PDF of the second is turned by /Rotate 270).
        [Theory]
        [InlineData(200, 113.283740701382, 100, 50, "842 595", 4.939, 33.189, 291.874, 176.657)]
        [InlineData(1765.47842401501, 1000, 100, 500, "3370 2384", 529.054, 93.331, 659.864, 158.736)]
        public void TheWindowOfTheViewToTheClosestSheet_IsWhereAutoCadPutsIt(
            double width,
            double height,
            double x,
            double y,
            string sheet,
            double left,
            double bottom,
            double right,
            double top
        ) =>
            InApp(app =>
            {
                string file = app.At("view.pdf");
                app.Tool(db => Change(db, (tr, space) =>
                    {
                        foreach (ObjectId id in space)
                        {
                            tr.GetObject(id, OpenMode.ForWrite).Erase();
                        }

                        Point3d[] corners = { new(0, 0, 0), new(200, 0, 0), new(200, 100, 0), new(0, 100, 0) };

                        for (int i = 0; i < 4; i++)
                        {
                            var line = new Line(corners[i], corners[(i + 1) % 4]);
                            space.AppendEntity(line);
                            tr.AddNewlyCreatedDBObject(line, true);
                        }
                    }));
                app.Tool(db =>
                {
                    var editor = ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Editor;
                    using ViewTableRecord view = editor.GetCurrentView();
                    view.CenterPoint = new Point2d(x, y);
                    view.Width = width;
                    view.Height = height;
                    editor.SetCurrentView(view);
                });
                app.Session.Registry.Add(
                    new CadCommand("PLOTVIEW", c =>
                        CadCodeRun.Body(c, () => ToolRun.Run(() => new PlotViewSample.Commands().PlotView()))
                    )
                );
                app.Session.Feed("PLOTVIEW");
                app.Session.Feed(file);
                string said = string.Join("\n", app.Session.History);
                Assert.True(File.Exists(file), said);
                Assert.Equal(new[] { sheet }, Sheets(file));
                double[] box = Box(Pages(file)[0]);
                // AutoCAD 2021's PDF holds a rectangle of 287 mm as 286.935, so its right side is 0.126 mm short of the exact
                // place: the size and the middle of the box are compared, each within 0.1 mm.
                double[] expected = { left, bottom, right, top };
                Assert.True(
                    Enumerable
                        .Range(0, 2)
                        .All(i =>
                            Math.Abs(box[i + 2] - box[i] - (expected[i + 2] - expected[i])) <= 0.1
                            && Math.Abs(box[i + 2] + box[i] - (expected[i + 2] + expected[i])) / 2 <= 0.1
                        ),
                    "box " + string.Join(" ", box.Select(v => v.ToString("0.###"))) + "\n" + said
                );
            });

        // The box in millimetres of what a page strokes, through its transformations.
        private static double[] Box(string page)
        {
            double[] ctm = { 1, 0, 0, 1, 0, 0 };
            var stack = new Stack<double[]>();
            var numbers = new List<double>();
            var path = new List<(double, double)>();
            var stroked = new List<(double, double)>();

            foreach (string token in page.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (
                    double.TryParse(
                        token,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out double number
                    )
                )
                {
                    numbers.Add(number);
                    continue;
                }

                if (token == "q")
                {
                    stack.Push(ctm);
                }
                else if (token == "Q")
                {
                    ctm = stack.Pop();
                }
                else if (token == "cm")
                {
                    double[] m = numbers.ToArray();
                    ctm = new[]
                    {
                        m[0] * ctm[0] + m[1] * ctm[2],
                        m[0] * ctm[1] + m[1] * ctm[3],
                        m[2] * ctm[0] + m[3] * ctm[2],
                        m[2] * ctm[1] + m[3] * ctm[3],
                        m[4] * ctm[0] + m[5] * ctm[2] + ctm[4],
                        m[4] * ctm[1] + m[5] * ctm[3] + ctm[5],
                    };
                }
                else if (token is "m" or "l")
                {
                    double px = numbers[^2];
                    double py = numbers[^1];
                    path.Add((px * ctm[0] + py * ctm[2] + ctm[4], px * ctm[1] + py * ctm[3] + ctm[5]));
                }
                else if (token == "S")
                {
                    stroked.AddRange(path);
                    path.Clear();
                }
                else if (token is "n" or "f")
                {
                    path.Clear();
                }

                numbers.Clear();
            }

            const double Millimetres = 25.4 / 72;
            return new[]
            {
                stroked.Min(p => p.Item1) * Millimetres,
                stroked.Min(p => p.Item2) * Millimetres,
                stroked.Max(p => p.Item1) * Millimetres,
                stroked.Max(p => p.Item2) * Millimetres,
            };
        }

        // A command that fails with its engine and its progress never let go of does not hold up the next plot.
        [Fact]
        public void AnEngineACommandLeftBehind_DoesNotStopTheNextPlot() =>
            InApp(app =>
            {
                string file = app.At("next.pdf");
                var held = new List<PlotEngine>();
                app.Tool(db =>
                {
                    PlotEngine engine = PlotFactory.CreatePublishEngine();
                    engine.BeginPlot(null, null);
                    held.Add(engine);
                    Assert.Equal(ProcessPlotState.ForegroundPlotting, PlotFactory.ProcessPlotState);
                });
                app.Tool(db =>
                {
                    Assert.Equal(ProcessPlotState.NotPlotting, PlotFactory.ProcessPlotState);
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    Plot(Info(db, "Model", Setup(db, tr, "Model", Fit)), file);
                });
                Assert.True(File.Exists(file));
                GC.KeepAlive(held);
            });

        [Fact]
        public void TheProgressDialog_HasATextForEveryIndex() =>
            InApp(app =>
                app.Tool(db =>
                {
                    using var dialog = new PlotProgressDialog(false, 3, true);

                    for (int i = 0; i < (int)PlotMessageIndex.MessageCount; i++)
                    {
                        Assert.NotEmpty(dialog.get_PlotMsgString((PlotMessageIndex)i));
                        dialog.set_PlotMsgString((PlotMessageIndex)i, "n" + i);
                        Assert.Equal("n" + i, dialog.get_PlotMsgString((PlotMessageIndex)i));
                    }

                    var refused = Assert.Throws<Runtime.Exception>(() =>
                        dialog.get_PlotMsgString(PlotMessageIndex.MessageCount)
                    );
                    Assert.Equal(Runtime.ErrorStatus.InvalidInput, refused.ErrorStatus);
                    dialog.OnBeginPlot();
                    dialog.IsVisible = true;
                    Assert.Equal("n0", app.Session.Progress.Shown?.Label);
                    dialog.OnEndPlot();
                    Assert.Null(app.Session.Progress.Shown);
                })
            );

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void LeaveADocumentOpen(PlotInfo info, string file)
        {
            PlotEngine engine = PlotFactory.CreatePublishEngine();
            engine.BeginPlot(null, null);
            engine.BeginDocument(info, "plan", null, 1, true, file);
            Page(engine, info, false);
        }

        // A tool that never lets go of its engine, a document open: the garbage collector must not end the app (it did: the
        // PDF still writing into a stream already finalized).
        [Fact]
        public void AnEngineNeverDisposed_WithADocumentOpen_IsCollected_AndTheNextPlotWorks() =>
            InApp(app =>
            {
                string next = app.At("next.pdf");

                for (int i = 0; i < 20; i++)
                {
                    app.Tool(db =>
                    {
                        using Transaction tr = db.TransactionManager.StartTransaction();
                        LeaveADocumentOpen(Info(db, "Model", Setup(db, tr, "Model", Fit)), app.At("left.pdf"));
                    });
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                app.Tool(db =>
                {
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    Plot(Info(db, "Model", Setup(db, tr, "Model", Fit)), next);
                });
                Assert.True(File.Exists(next));
                Assert.False(File.Exists(app.At("left.pdf")));
            });
    }
}
