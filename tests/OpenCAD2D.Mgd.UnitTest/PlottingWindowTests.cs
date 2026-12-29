using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Hosting;
using OpenCAD2D.PlottingServices;
using OpenCAD2D.Wpf;
using Xunit;
using Exception = System.Exception;
using Line = OpenCAD2D.DatabaseServices.Line;
using Path = System.IO.Path;
using PlotType = OpenCAD2D.DatabaseServices.PlotType;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// A tool's plots in the app: the view model of the window on a drawing file, no window made and no printer but a fake
    /// one. A page a tool plots is the PDF, byte for byte, that -PLOT writes of the same page setup.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class PlottingWindowTests
    {
        private const string A4 = "ISO_A4_(210.00_x_297.00_MM)";
        private const string A3 = "ISO_A3_(420.00_x_297.00_MM)";

        private sealed class NamedPrinter : IPlotPrinter
        {
            public List<PlotPrintJob> Jobs { get; } = new List<PlotPrintJob>();

            public string Name => "Office printer";

            public bool IsNetwork => false;

            public IReadOnlyList<CadPaper> GetPapers() => CadPaper.Standard.Where(p => p.Name == "ISO A4").ToList();

            public void Print(PlotPrintJob job) => Jobs.Add(job);
        }

        private sealed class App
        {
            public MainViewModel Model;
            public string Folder;
            public readonly NamedPrinter Printer = new NamedPrinter();
            public readonly List<PlotPreviewViewModel> Previews = new List<PlotPreviewViewModel>();

            public CadCommandSession Session => Model.Session;

            public Database Database => HostApplicationServices.WorkingDatabase;

            public string At(string name) => Path.Combine(Folder, name);

            // Runs the code as a command of a tool.
            public void Tool(Action<Database> code)
            {
                Exception thrown = null;
                string name = "Q" + Guid.NewGuid().ToString("N");
                Session.Registry.Add(new CadCommand(name, c => CadCodeRun.Body(c, () => ToolRun.Run(() =>
                            {
                                try
                                {
                                    code(Database);
                                }
                                catch (Exception e)
                                {
                                    thrown = e;
                                }
                            }))));
                Session.Feed(name);
                Assert.False(Session.IsRunning);

                if (thrown != null)
                {
                    ExceptionDispatchInfo.Capture(thrown).Throw();
                }
            }

            // -PLOT of a page setup of the drawing to a file.
            public string CommandPlot(string space, string setup, string file)
            {
                int from = Session.History.Count;

                foreach (string line in new[] { "-PLOT", "N", space, setup, string.Empty, file, "N", "Y" })
                {
                    if (line.Length == 0)
                    {
                        Session.Enter();
                    }
                    else
                    {
                        Session.Feed(line);
                    }
                }

                string said = string.Join("\n", Session.History.Skip(from));
                Assert.False(Session.IsRunning, said);
                Assert.True(File.Exists(file), said);
                return said;
            }
        }

        // Two lines, a circle and a text, one line red and 1 mm wide.
        private static void Draw(Database db)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            var red = new Line(new Point3d(0, 0, 0), new Point3d(200, 100, 0))
            {
                ColorIndex = 1,
                LineWeight = LineWeight.LineWeight100,
            };
            var circle = new Circle(new Point3d(100, 50, 0), Vector3d.ZAxis, 40) { ColorIndex = 5 };
            var text = new DBText
            {
                Position = new Point3d(10, 80, 0),
                TextString = "Plan",
                Height = 8,
            };

            foreach (
                Entity entity in new Entity[]
                {
                    red,
                    new Line(new Point3d(0, 100, 0), new Point3d(200, 0, 0)),
                    circle,
                    text,
                }
            )
            {
                space.AppendEntity(entity);
                tr.AddNewlyCreatedDBObject(entity, true);
            }

            tr.Commit();
        }

        // The drawing instructions of each page of a PDF, in the order of the pages: the streams that draw lines.
        private static IReadOnlyList<string> Pages(string file)
        {
            byte[] pdf = File.ReadAllBytes(file);
            string text = System.Text.Encoding.Latin1.GetString(pdf);
            var pages = new List<string>();

            for (int at = text.IndexOf("stream\n", StringComparison.Ordinal); at >= 0; )
            {
                int from = at + "stream\n".Length;
                int to = text.IndexOf("endstream", from, StringComparison.Ordinal);
                var read = new MemoryStream();

                try
                {
                    using var packed = new System.IO.Compression.ZLibStream(
                        new MemoryStream(pdf, from, to - from),
                        System.IO.Compression.CompressionMode.Decompress
                    );
                    packed.CopyTo(read);
                    string content = System.Text.Encoding.Latin1.GetString(read.ToArray());

                    if (content.Contains(" l\n"))
                    {
                        pages.Add(content);
                    }
                }
                catch (InvalidDataException)
                {
                    // Not packed: no page's content.
                }

                at = text.IndexOf("stream\n", to + "endstream".Length, StringComparison.Ordinal);
            }

            return pages;
        }

        private static void InApp(Action<App> test)
        {
            ExceptionDispatchInfo failure = null;
            var thread = new Thread(() =>
            {
                var app = new App
                {
                    Folder = Path.Combine(Path.GetTempPath(), "m30plot" + Guid.NewGuid().ToString("N")),
                };
                Directory.CreateDirectory(app.Folder);

                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    MgdHost.Register();
                    var model = new MainViewModel { SettingsPath = app.At("settings.json") };
                    model.ShowMissingShx = null;
                    model.WindowsPrinters = () => new IPlotPrinter[] { app.Printer };
                    model.ShowPlotPreview = preview =>
                    {
                        app.Previews.Add(preview);
                        return false;
                    };
                    app.Model = model;
                    string path = app.At("plan.dxf");
                    new DxfDatabase("AC1032").Save(path);
                    Assert.True(model.Open(path));
                    HostApplicationServices.ActiveDocument = () => model.Document;
                    HostApplicationServices.SessionOf = d => d == model.Document ? model.Session : null;
                    CadCodeHost.ActiveSession = () => model.Session;
                    app.Tool(Draw);
                    test(app);
                }
                catch (Exception e)
                {
                    failure = ExceptionDispatchInfo.Capture(e);
                }
                finally
                {
                    HostApplicationServices.ActiveDocument = null;
                    HostApplicationServices.SessionOf = null;
                    CadCodeHost.ActiveSession = null;

                    try
                    {
                        Directory.Delete(app.Folder, true);
                    }
                    catch (IOException) { }
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(120)), "the plot did not end");
            failure?.Throw();
        }

        private static ObjectId LayoutId(Database db, string name) => new LayoutManager(db).GetLayoutId(name);

        private static PlotSettings Setup(
            Database db,
            Transaction tr,
            string layout,
            Action<PlotSettingsValidator, PlotSettings> change
        )
        {
            var own = (Layout)tr.GetObject(LayoutId(db, layout), OpenMode.ForRead);
            var setup = new PlotSettings(own.ModelType);
            setup.CopyFrom(own);
            PlotSettingsValidator validator = PlotSettingsValidator.Current;
            validator.SetPlotConfigurationName(setup, "DWG To PDF.pc3", A4);
            change(validator, setup);
            return setup;
        }

        private static PlotInfo Info(Database db, string layout, PlotSettings setup)
        {
            var info = new PlotInfo { Layout = LayoutId(db, layout), OverrideSettings = setup };
            new PlotInfoValidator { MediaMatchingPolicy = MatchingPolicy.MatchEnabled }.Validate(info);
            return info;
        }

        private static void Page(PlotEngine engine, PlotInfo info, bool last)
        {
            var page = new PlotPageInfo();
            engine.BeginPage(page, info, last, null);
            engine.BeginGenerateGraphics(null);
            engine.EndGenerateGraphics(null);
            engine.EndPage(null);
        }

        private static void Plot(PlotInfo info, string file, int copies = 1, bool toFile = true)
        {
            using PlotEngine engine = PlotFactory.CreatePublishEngine();
            engine.BeginPlot(null, null);
            engine.BeginDocument(info, "plan", null, copies, toFile, file);
            Page(engine, info, true);
            engine.EndDocument(null);
            engine.EndPlot(null);
        }

        // The page plotted by the engine and by -PLOT of a page setup made the same are one file.
        private static void Same(App app, string layout, Action<PlotSettingsValidator, PlotSettings> change)
        {
            string tool = app.At("tool.pdf");
            app.Tool(db =>
            {
                new LayoutManager(db).CurrentLayout = layout;

                using Transaction tr = db.TransactionManager.StartTransaction();
                PlotSettings named = Setup(db, tr, layout, change);
                named.PlotSettingsName = "Case";
                named.AddToPlotSettingsDictionary(db);
                tr.AddNewlyCreatedDBObject(named, true);
                Plot(Info(db, layout, Setup(db, tr, layout, change)), tool);
                tr.Commit();
            });
            app.CommandPlot(layout, "Case", app.At("command.pdf"));
            byte[] expected = File.ReadAllBytes(app.At("command.pdf"));
            byte[] actual = File.ReadAllBytes(tool);
            Assert.True(expected.Length > 400, "size " + expected.Length);
            Assert.True(
                expected.SequenceEqual(actual),
                "the files differ: " + expected.Length + " bytes of -PLOT, " + actual.Length + " of the tool"
            );
        }

        private static void Fit(PlotSettingsValidator v, PlotSettings s)
        {
            v.SetPlotType(s, PlotType.Extents);
            v.SetUseStandardScale(s, true);
            v.SetStdScaleType(s, StdScaleType.ScaleToFit);
            v.SetPlotCentered(s, true);
        }

        [Fact]
        public void ModelByExtents_IsThePdfOfMinusPlot() => InApp(app => Same(app, "Model", Fit));

        [Fact]
        public void AWindowAtOneToTwo_IsThePdfOfMinusPlot() => InApp(app => Same(app, "Model", (v, s) =>
                {
                    v.SetPlotWindowArea(s, new Extents2d(10, 10, 160, 90));
                    v.SetPlotType(s, PlotType.Window);
                    v.SetCustomPrintScale(s, new CustomScale(1, 2));
                    v.SetPlotOrigin(s, new Point2d(7, 9));
                }));

        [Fact]
        public void ANamedView_IsThePdfOfMinusPlot() =>
            InApp(app =>
            {
                app.Tool(db =>
                {
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    var views = (ViewTable)tr.GetObject(db.ViewTableId, OpenMode.ForWrite);
                    var view = new ViewTableRecord
                    {
                        Name = "part",
                        CenterPoint = new Point2d(85, 55),
                        Width = 130,
                        Height = 70,
                    };
                    views.Add(view);
                    tr.AddNewlyCreatedDBObject(view, true);
                    tr.Commit();
                });
                Same(app, "Model", (v, s) =>
                {
                    v.SetPlotViewName(s, "part");
                    v.SetPlotType(s, PlotType.View);
                    v.SetStdScaleType(s, StdScaleType.ScaleToFit);
                });
            });

        [Fact]
        public void ALayoutAtOneToOne_IsThePdfOfMinusPlot() =>
            InApp(app =>
            {
                app.Tool(db =>
                {
                    new LayoutManager(db).CurrentLayout = "Layout1";
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                    var line = new Line(new Point3d(20, 20, 0), new Point3d(300, 200, 0));
                    space.AppendEntity(line);
                    tr.AddNewlyCreatedDBObject(line, true);
                    tr.Commit();
                });
                Same(app, "Layout1", (v, s) =>
                {
                    v.SetPlotConfigurationName(s, "DWG To PDF.pc3", A3);
                    v.SetPlotType(s, PlotType.Layout);
                    v.SetStdScaleType(s, StdScaleType.StdScale1To1);
                });
            });

        [Fact]
        public void TurnedAndMonochrome_IsThePdfOfMinusPlot() => InApp(app => Same(app, "Model", (v, s) =>
                {
                    Fit(v, s);
                    v.SetPlotRotation(s, PlotRotation.Degrees090);
                    v.SetCurrentStyleSheet(s, "monochrome.ctb");
                }));

        [Fact]
        public void ANamedPlotStyleTable_IsThePdfOfMinusPlot() =>
            InApp(app =>
            {
                app.Model.Document.Database.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
                Assert.False(app.Model.Document.Database.PlotStyleMode);
                Same(
                    app,
                    "Model",
                    (v, s) =>
                    {
                        Fit(v, s);
                        v.SetCurrentStyleSheet(s, "monochrome.stb");
                        Assert.Equal("monochrome.stb", s.CurrentStyleSheet);
                    }
                );
            });

        [Fact]
        public void ScaledLineweightsAndTransparency_IsThePdfOfMinusPlot() =>
            InApp(app =>
            {
                app.Tool(db =>
                {
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);

                    foreach (ObjectId id in space)
                    {
                        var entity = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                        entity.Transparency = new Colors.Transparency((byte)100);
                    }

                    tr.Commit();
                });
                Same(app, "Model", (v, s) =>
                {
                    v.SetPlotType(s, PlotType.Extents);
                    v.SetCustomPrintScale(s, new CustomScale(1, 2));
                    s.ScaleLineweights = true;
                    s.PlotTransparency = true;
                    Assert.True(s.PlotTransparency);
                });
            });

        [Fact]
        public void FivePages_AreTheFileOfPublish() =>
            InApp(app =>
            {
                var names = new[] { "Layout1", "B", "C", "D", "E" };
                app.Tool(db =>
                {
                    var manager = new LayoutManager(db);

                    foreach (string name in names.Skip(1))
                    {
                        manager.CreateLayout(name);
                    }

                    using Transaction tr = db.TransactionManager.StartTransaction();

                    for (int i = 0; i < names.Length; i++)
                    {
                        var layout = (Layout)tr.GetObject(LayoutId(db, names[i]), OpenMode.ForWrite);
                        var space = (BlockTableRecord)tr.GetObject(layout.BlockTableRecordId, OpenMode.ForWrite);
                        var line = new Line(new Point3d(10, 10, 0), new Point3d(50 + i * 20, 100, 0));
                        space.AppendEntity(line);
                        tr.AddNewlyCreatedDBObject(line, true);
                        PlotSettingsValidator validator = PlotSettingsValidator.Current;
                        validator.SetPlotConfigurationName(layout, "DWG To PDF.pc3", A3);
                        validator.SetPlotType(layout, PlotType.Layout);
                        validator.SetStdScaleType(layout, StdScaleType.StdScale1To1);
                    }

                    tr.Commit();
                });
                string tool = app.At("tool.pdf");
                app.Tool(db =>
                {
                    var manager = new LayoutManager(db);
                    using PlotEngine engine = PlotFactory.CreatePublishEngine();
                    engine.BeginPlot(null, null);

                    for (int i = 0; i < names.Length; i++)
                    {
                        manager.CurrentLayout = names[i];
                        PlotInfo info = Info(db, names[i], null);

                        if (i == 0)
                        {
                            engine.BeginDocument(info, "plan", null, 1, true, tool);
                        }

                        Page(engine, info, i == names.Length - 1);
                    }

                    engine.EndDocument(null);
                    engine.EndPlot(null);
                });
                var list = new CadPublishList(app.Model.Document) { Session = app.Session };
                list.AddCurrentDrawing();
                List<CadPublishStep> steps = list.Plan(null).Where(s => !s.Sheet.IsModel).ToList();
                Assert.Equal(names, steps.Select(s => s.Sheet.LayoutName));
                string published = app.At("published.pdf");
                CadPdfWriter.WritePages(
                    published,
                    steps.Select(s => s.Sheet.Document).ToList(),
                    steps.Select(s => new CadPlotJob(s.Sheet.Space, s.Settings, s.Display, published)).ToList()
                );
                Assert.Equal(File.ReadAllBytes(published), File.ReadAllBytes(tool));
            });

        [Fact]
        public void APageIsDrawnAsTheDrawingIsThen() =>
            InApp(app =>
            {
                // A circle added after the first page is on the second alone: a page is drawn at its EndGenerateGraphics.
                string both = app.At("both.pdf");
                string second = app.At("second.pdf");
                app.Tool(db =>
                {
                    PlotInfo info;

                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        info = Info(db, "Model", Setup(db, tr, "Model", Fit));
                        tr.Commit();
                    }

                    using (PlotEngine engine = PlotFactory.CreatePublishEngine())
                    {
                        engine.BeginPlot(null, null);
                        engine.BeginDocument(info, "plan", null, 1, true, both);
                        Page(engine, info, false);

                        using (Transaction tr = db.TransactionManager.StartTransaction())
                        {
                            var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                            var circle = new Circle(new Point3d(50, 50, 0), Vector3d.ZAxis, 30);
                            space.AppendEntity(circle);
                            tr.AddNewlyCreatedDBObject(circle, true);
                            tr.Commit();
                        }

                        Page(engine, info, true);
                        engine.EndDocument(null);
                        engine.EndPlot(null);
                    }

                    Plot(info, second);
                });
                IReadOnlyList<string> pages = Pages(both);
                IReadOnlyList<string> final = Pages(second);
                Assert.Equal(2, pages.Count);
                Assert.Single(final);
                Assert.Equal(final[0], pages[1]);
                Assert.NotEqual(final[0], pages[0]);
            });

        [Fact]
        public void APng_AndAPrinter_GoTheWayOfMinusPlot() =>
            InApp(app =>
            {
                string png = app.At("tool.png");
                app.Tool(db =>
                {
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    Assert.Equal(
                        new[]
                        {
                            "None",
                            "Office printer",
                            "DWG To PDF.pc3",
                            "PublishToWeb PNG.pc3",
                            "PublishToWeb JPG.pc3",
                        },
                        PlotSettingsValidator.Current.GetPlotDeviceList().Cast<string>()
                    );
                    PlotSettings image = Setup(db, tr, "Model", Fit);
                    PlotSettingsValidator.Current.SetPlotConfigurationName(image, "PublishToWeb PNG.pc3", null);
                    Fit(PlotSettingsValidator.Current, image);
                    Plot(Info(db, "Model", image), png);

                    PlotSettings paper = Setup(db, tr, "Model", Fit);
                    PlotSettingsValidator.Current.SetPlotConfigurationName(paper, "Office printer", null);
                    Assert.Equal(
                        "ISO A4",
                        CadPaper.Standard.First(p => p.CanonicalName == paper.CanonicalMediaName).Name
                    );
                    PlotInfo printed = Info(db, "Model", paper);
                    var refused = Assert.Throws<Runtime.Exception>(() => Plot(printed, app.At("no.pdf")));
                    Assert.Equal(Runtime.ErrorStatus.NotApplicable, refused.ErrorStatus);
                    Plot(printed, null, 2, false);
                });
                byte[] image = File.ReadAllBytes(png);
                Assert.Equal((byte)0x89, image[0]);
                Assert.Equal(1920, (image[16] << 24) | (image[17] << 16) | (image[18] << 8) | image[19]);
                Assert.Equal(2, app.Printer.Jobs.Count);
            });

        [Fact]
        public void APreview_ShowsTheAppsPreviewAndWritesNothing() =>
            InApp(app =>
            {
                app.Tool(db =>
                {
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    PlotInfo info = Info(db, "Model", Setup(db, tr, "Model", Fit));
                    var answer = new PreviewEndPlotInfo();
                    using PlotEngine engine = PlotFactory.CreatePreviewEngine((int)PreviewEngineFlags.Plot);
                    engine.BeginPlot(null, null);
                    engine.BeginDocument(info, "plan", null, 1, false, null);
                    engine.BeginPage(new PlotPageInfo(), info, true, null);
                    engine.BeginGenerateGraphics(null);
                    engine.EndGenerateGraphics(null);
                    engine.EndPage(answer);
                    engine.EndDocument(null);
                    engine.EndPlot(null);
                    Assert.Equal(PreviewEndPlotStatus.Normal, answer.Status);
                });
                Assert.Single(app.Previews);
                Assert.Empty(Directory.GetFiles(app.Folder, "*.pdf"));
            });

        [Fact]
        public void AFileThatIsHeld_IsRefused_AndTheNextPlotWorks() =>
            InApp(app =>
            {
                string held = app.At("held.pdf");
                string next = app.At("next.pdf");
                app.Tool(db =>
                {
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    PlotInfo info = Info(db, "Model", Setup(db, tr, "Model", Fit));

                    using (new FileStream(held, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        var refused = Assert.Throws<Runtime.Exception>(() => Plot(info, held));
                        Assert.Equal(Runtime.ErrorStatus.GraphicsNotGenerated, refused.ErrorStatus);
                    }

                    var missing = Assert.Throws<Runtime.Exception>(() => Plot(info, app.At("nowhere\\a.pdf")));
                    Assert.Equal(Runtime.ErrorStatus.GraphicsNotGenerated, missing.ErrorStatus);
                    Assert.Equal(ProcessPlotState.NotPlotting, PlotFactory.ProcessPlotState);
                    Plot(info, next);
                });
                Assert.True(new FileInfo(next).Length > 1000);
            });

        [Fact]
        public void TheAppsOwnMinusPlot_IsToldToTheReactors() =>
            InApp(app =>
            {
                var heard = new List<string>();
                var manager = new PlotReactorManager();
                BeginPlotEventHandler begin = (s, e) =>
                    heard.Add("BeginPlot " + e.PlotType + " " + PlotFactory.ProcessPlotState);
                BeginDocumentEventHandler document = (s, e) =>
                    heard.Add("BeginDocument " + e.DocumentName + " " + e.PlotToFile + " " + e.PlotInfo.IsValidated);
                BeginPageEventHandler page = (s, e) =>
                    heard.Add("BeginPage " + e.LastPage + " " + e.PlotPageInfo.EntityCount);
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
                    app.Tool(db =>
                    {
                        using Transaction tr = db.TransactionManager.StartTransaction();
                        PlotSettings named = Setup(db, tr, "Model", Fit);
                        named.PlotSettingsName = "Case";
                        named.AddToPlotSettingsDictionary(db);
                        tr.AddNewlyCreatedDBObject(named, true);
                        tr.Commit();
                    });
                    app.CommandPlot("Model", "Case", app.At("command.pdf"));
                    string[] expected =
                    {
                        "BeginPlot BackgroundPlot ForegroundPlotting",
                        "BeginDocument " + app.Model.Document.Title + " True True",
                        "BeginPage True 5",
                        "EndPage Continue",
                        "EndDocument Continue",
                        "EndPlot Continue",
                    };
                    Assert.Equal(expected, heard);

                    // A tool's own plot is told once, not also as the app's.
                    heard.Clear();
                    app.Tool(db =>
                    {
                        using Transaction tr = db.TransactionManager.StartTransaction();
                        Plot(Info(db, "Model", Setup(db, tr, "Model", Fit)), app.At("own.pdf"));
                    });
                    Assert.Equal(6, heard.Count);
                    Assert.Equal(ProcessPlotState.NotPlotting, PlotFactory.ProcessPlotState);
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
            });

        [Fact]
        public void APlotFromAClickOutsideACommand_IsPlotted() =>
            InApp(app =>
            {
                // As a button of a tool's palette calls it: no command runs.
                Database db = app.Database;
                string file = app.At("click.pdf");

                PlotSettings setup;

                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    setup = Setup(db, tr, "Model", Fit);
                    tr.Commit();
                }

                Plot(Info(db, "Model", setup), file);
                Assert.NotEmpty(Pages(file));
            });

        [Fact]
        public void ADrawingReadInTheBackground_IsPlottedAsTheWorkingDatabase() =>
            InApp(app =>
            {
                string dwg = app.At("side.dwg");
                string file = app.At("side.pdf");
                app.Tool(db =>
                {
                    db.SaveAs(dwg, DwgVersion.Current);
                    using var side = new Database(false, true);
                    side.ReadDwgFile(dwg, FileOpenMode.OpenForReadAndAllShare, true, null);
                    PlotSettings setup;

                    using (Transaction tr = side.TransactionManager.StartTransaction())
                    {
                        setup = Setup(side, tr, "Model", Fit);
                        tr.Commit();
                    }

                    // AutoCAD 2021: eLayoutNotCurrent until the side drawing is the working one.
                    var refused = Assert.Throws<Runtime.Exception>(() => Info(side, "Model", setup));
                    Assert.Equal(Runtime.ErrorStatus.LayoutNotCurrent, refused.ErrorStatus);
                    HostApplicationServices.WorkingDatabase = side;

                    try
                    {
                        Plot(Info(side, "Model", setup), file);
                    }
                    finally
                    {
                        // Back to the drawing shown, not pinned to this one.
                        HostApplicationServices.WorkingDatabase = null;
                    }
                });
                Assert.NotEmpty(Pages(file));
            });

        [Fact]
        public void TheAppsCancel_CancelsTheToolsPlot_AndNoFileIsWritten() =>
            InApp(app =>
            {
                string file = app.At("cancel.pdf");
                var heard = new List<string>();
                var manager = new PlotReactorManager();
                PlotCancelledEventHandler cancelled = (s, e) => heard.Add("PlotCancelled");
                EndDocumentEventHandler ended = (s, e) => heard.Add("EndDocument " + e.Status);
                manager.PlotCancelled += cancelled;
                manager.EndDocument += ended;

                try
                {
                    app.Tool(db =>
                    {
                        Assert.Equal(
                            (short)2,
                            ApplicationServices.Core.Application.GetSystemVariable("BACKGROUNDPLOT")
                        );
                        Assert.Equal((short)2, ApplicationServices.Core.Application.GetSystemVariable("PLOTROTMODE"));
                        ApplicationServices.Core.Application.SetSystemVariable("BACKGROUNDPLOT", (short)0);
                        using Transaction tr = db.TransactionManager.StartTransaction();
                        PlotInfo info = Info(db, "Model", Setup(db, tr, "Model", Fit));
                        using var progress = new PlotProgressDialog(false, 1, false);
                        using PlotEngine engine = PlotFactory.CreatePublishEngine();
                        progress.OnBeginPlot();
                        progress.IsVisible = true;
                        engine.BeginPlot(progress, null);
                        engine.BeginDocument(info, "plan", null, 1, true, file);
                        Page(engine, info, true);
                        Assert.False(progress.IsPlotCancelled);
                        app.Session.Progress.Shown.Cancel();
                        Assert.True(progress.IsPlotCancelled);
                        engine.EndDocument(null);
                        engine.EndPlot(null);
                        progress.OnEndPlot();
                    });
                }
                finally
                {
                    manager.PlotCancelled -= cancelled;
                    manager.EndDocument -= ended;
                }

                Assert.False(File.Exists(file));
                Assert.Equal(new[] { "PlotCancelled", "EndDocument CanceledByCancelAllButton" }, heard);
                Assert.Null(app.Session.Progress.Shown);
            });

        // The routine as a command that asks for its file, as a user types it.
        private static void RunSample(App app, string name, Action<PlotSamples.PlotRoutines> code, string file)
        {
            app.Session.Registry.Add(
                new CadCommand(name, c =>
                    CadCodeRun.Body(c, () => ToolRun.Run(() => code(new PlotSamples.PlotRoutines())))
                )
            );
            app.Session.Feed(name);
            app.Session.Feed(file);
            Assert.False(app.Session.IsRunning, string.Join("\n", app.Session.History));
        }

        [Fact]
        public void ThePublicStyleRoutines_RunUnchanged() =>
            InApp(app =>
            {
                string one = app.At("one.pdf");
                string all = app.At("all.pdf");
                app.Tool(db =>
                {
                    var manager = new LayoutManager(db);
                    manager.CreateLayout("Layout2");

                    foreach (string name in new[] { "Layout1", "Layout2" })
                    {
                        manager.CurrentLayout = name;
                        using Transaction tr = db.TransactionManager.StartTransaction();
                        var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                        var line = new Line(new Point3d(20, 20, 0), new Point3d(300, 200, 0));
                        space.AppendEntity(line);
                        tr.AddNewlyCreatedDBObject(line, true);
                        tr.Commit();
                    }

                    manager.CurrentLayout = "Model";
                });
                RunSample(app, "PLOTONE", c => c.PlotOne(), one);
                RunSample(app, "PLOTALL", c => c.PlotAll(), all);
                string said = string.Join("\n", app.Session.History);
                Assert.True(File.Exists(one) && File.Exists(all), said);
                Assert.Contains("Plotted 2 sheet(s).", said);

                // AutoCAD 2021 writes one page of ISO A4 and two of ISO A3, the same sizes.
                Assert.Equal(new[] { "595 842" }, Sheets(one));
                Assert.Equal(new[] { "1191 842", "1191 842" }, Sheets(all));
                Assert.Equal("Model", new LayoutManager(app.Database).CurrentLayout);
            });

        private static string[] Sheets(string file) =>
            System
                .Text.RegularExpressions.Regex.Matches(
                    System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(file)),
                    @"/MediaBox\s*\[\s*0\s+0\s+([0-9.]+)\s+([0-9.]+)\s*\]"
                )
                .Select(m =>
                    Math.Round(double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
                    + " "
                    + Math.Round(double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture))
                )
                .ToArray();

        private static void PageSetups(Database db)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            PlotSettingsValidator validator = PlotSettingsValidator.Current;
            var layout = (Layout)tr.GetObject(LayoutId(db, "Layout1"), OpenMode.ForWrite);
            validator.SetPlotConfigurationName(layout, "DWG To PDF.pc3", A3);
            layout.PlotTransparency = true;
            layout.SetShadePlot(PlotSettingsShadePlotType.Hidden, ObjectId.Null);
            var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
            Assert.Equal(LayoutId(db, "Model"), space.LayoutId);

            var image = new PlotSettings(true) { PlotSettingsName = "Image" };
            validator.SetPlotConfigurationName(image, "PublishToWeb PNG.pc3", null);
            image.AddToPlotSettingsDictionary(db);
            tr.AddNewlyCreatedDBObject(image, true);
            var model = new PlotSettings(true) { PlotSettingsName = "Model A4" };
            validator.SetPlotConfigurationName(model, "DWG To PDF.pc3", A4);
            model.PlotTransparency = true;
            model.AddToPlotSettingsDictionary(db);
            tr.AddNewlyCreatedDBObject(model, true);
            Assert.True(model.ModelType);
            tr.Commit();
        }

        private static (bool, string, string) PlotState(Database db)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var layout = (Layout)tr.GetObject(LayoutId(db, "Layout1"), OpenMode.ForRead);
            string named = db.PlotSettingsDictionaryId.IsNull
                ? string.Empty
                : string.Join(
                    ",",
                    ((DBDictionary)tr.GetObject(db.PlotSettingsDictionaryId, OpenMode.ForRead))
                        .Cast<System.Collections.DictionaryEntry>()
                        .Select(e => (string)e.Key)
                );
            return (layout.PlotTransparency, layout.ShadePlot.ToString(), named);
        }

        [Fact]
        public void WhatAToolSetsOfAPlot_IsOneStepU_TakesBack_AndIsSaved() =>
            InApp(app =>
            {
                (bool, string, string) before = default;
                app.Tool(db => before = PlotState(db));
                app.Tool(PageSetups);
                app.Session.Feed("U");
                app.Tool(db => Assert.Equal(before, PlotState(db)));

                // The look above is a step of its own, which U takes back before the plot's can be.
                app.Tool(PageSetups);
                app.Session.Feed("U");
                app.Session.Feed("REDO");
                (bool, string, string) after = default;
                app.Tool(db => after = PlotState(db));
                Assert.Equal((true, "Hidden", "Image,Model A4"), after);
                string folder = Environment.GetEnvironmentVariable("M30_AUDIT") ?? app.Folder;
                app.Tool(db =>
                {
                    foreach (
                        (DwgVersion version, string name) in new[]
                        {
                            (DwgVersion.AC1024, "2010"),
                            (DwgVersion.AC1032, "2018"),
                        }
                    )
                    {
                        db.SaveAs(Path.Combine(folder, "plot" + name + ".dwg"), version);
                        db.DxfOut(Path.Combine(folder, "plot" + name + ".dxf"), 16, version);
                    }
                });

                using var read = new Database(false, true);
                read.ReadDwgFile(Path.Combine(folder, "plot2018.dwg"), FileOpenMode.OpenForReadAndAllShare, true, null);
                Assert.Equal(after, PlotState(read));
            });

        [Fact]
        public void AnImageFromACommandThatAsked_IsToldOnce() =>
            InApp(app =>
            {
                // The command waits and so runs on a thread of its own: the window writes the image on the window's.
                var heard = new List<string>();
                var manager = new PlotReactorManager();
                BeginPlotEventHandler begin = (s, e) => heard.Add("BeginPlot");
                manager.BeginPlot += begin;

                try
                {
                    string png = app.At("asked.png");
                    app.Session.Registry.Add(new CadCommand("ASKED", c => CadCodeRun.Body(c, () => ToolRun.Run(() =>
                                {
                                    var document = ApplicationServices
                                        .Core
                                        .Application
                                        .DocumentManager
                                        .MdiActiveDocument;
                                    document.Editor.GetString("\nName: ");
                                    Database db = app.Database;
                                    using Transaction tr = db.TransactionManager.StartTransaction();
                                    PlotSettings image = Setup(db, tr, "Model", Fit);
                                    PlotSettingsValidator.Current.SetPlotConfigurationName(
                                        image,
                                        "PublishToWeb PNG.pc3",
                                        null
                                    );
                                    Plot(Info(db, "Model", image), png);
                                }))));
                    app.Session.Feed("ASKED");
                    app.Session.Feed("x");
                    Assert.False(app.Session.IsRunning, string.Join("\n", app.Session.History));
                    Assert.True(File.Exists(png), string.Join("\n", app.Session.History));
                    Assert.Equal(new[] { "BeginPlot" }, heard);
                }
                finally
                {
                    manager.BeginPlot -= begin;
                }
            });
    }
}
