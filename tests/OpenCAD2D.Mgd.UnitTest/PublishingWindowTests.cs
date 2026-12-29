using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.PlottingServices;
using OpenCAD2D.Publishing;
using OpenCAD2D.Runtime;
using OpenCAD2D.Wpf;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Application;
using Exception = System.Exception;
using Line = OpenCAD2D.DatabaseServices.Line;
using Path = System.IO.Path;
using PlotType = OpenCAD2D.DatabaseServices.PlotType;

namespace OpenCAD2D.Mgd.UnitTest
{
    public sealed partial class PlottingWindowTests
    {
        private const string A4Landscape = "ISO_A4_(297.00_x_210.00_MM)";
        private const string A2 = "ISO_A2_(594.00_x_420.00_MM)";

        // A drawing file of a line in model space and in each layout, each layout on its sheet, and a page setup "Big" of A2.
        private static string SheetsDrawing(App app, string folder, string name, params (string, string)[] layouts)
        {
            string file = Path.Combine(folder, name);
            app.Tool(_ =>
            {
                using var db = new Database(true, true);

                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var manager = new LayoutManager(db);
                    var validator = PlotSettingsValidator.Current;

                    foreach ((string layoutName, string media) in layouts)
                    {
                        var layout = (Layout)tr.GetObject(manager.CreateLayout(layoutName), OpenMode.ForWrite);
                        var space = (BlockTableRecord)tr.GetObject(layout.BlockTableRecordId, OpenMode.ForWrite);
                        var line = new Line(new Point3d(10, 10, 0), new Point3d(150, 100, 0));
                        space.AppendEntity(line);
                        tr.AddNewlyCreatedDBObject(line, true);
                        validator.SetPlotConfigurationName(layout, "DWG To PDF.pc3", media);
                        validator.SetPlotType(layout, PlotType.Layout);
                    }

                    manager.DeleteLayout("Layout1");
                    if (manager.LayoutExists("Layout2"))
                    {
                        manager.DeleteLayout("Layout2");
                    }
                    var big = new PlotSettings(false) { PlotSettingsName = "Big" };
                    validator.SetPlotConfigurationName(big, "DWG To PDF.pc3", A2);
                    big.AddToPlotSettingsDictionary(db);
                    tr.AddNewlyCreatedDBObject(big, true);
                    tr.Commit();
                }

                db.SaveAs(file, DwgVersion.Current);
            });
            return file;
        }

        // a.dwg of One (A4) and Two (A3), b.dwg of Plan (A4 landscape), as AutoCAD's run of the sample read them.
        private static (string Folder, string A, string B) TwoDrawings(App app)
        {
            string folder = app.At("set");
            Directory.CreateDirectory(folder);
            return (
                folder,
                SheetsDrawing(app, folder, "a.dwg", ("One", A4), ("Two", A3)),
                SheetsDrawing(app, folder, "b.dwg", ("Plan", A4Landscape))
            );
        }

        private static DsdData Sheets(SheetType type, string folder, params DsdEntry[] entries)
        {
            var sheets = new DsdEntryCollection();
            entries.ToList().ForEach(e => sheets.Add(e));
            var data = new DsdData
            {
                SheetType = type,
                ProjectPath = folder,
                DestinationName = Path.Combine(folder, "all.pdf"),
                NoOfCopies = 1,
                PromptForDwfName = false,
            };
            data.SetDsdEntryCollection(sheets);
            return data;
        }

        private static DsdEntry Sheet(
            string drawing,
            string layout,
            string title,
            string setup = "",
            string from = ""
        ) =>
            new DsdEntry
            {
                DwgName = drawing,
                Layout = layout,
                Title = title,
                Nps = setup,
                NpsSourceDwg = from,
            };

        private static void Publish(App app, DsdData data) =>
            app.Tool(_ =>
                Application.Publisher.PublishExecute(data, PlotConfigManager.SetCurrentConfig("DWG To PDF.pc3"))
            );

        private static string Said(App app) => string.Join("\n", app.Session.History);

        // What the publisher and the plots tell, until disposed.
        private sealed class Events : IDisposable
        {
            private readonly PlotReactorManager _plots = new PlotReactorManager();
            private readonly Publisher _publisher = Application.Publisher;
            private readonly List<Action> _off = new List<Action>();

            public List<string> Log { get; } = new List<string>();

            public List<int> Threads { get; } = new List<int>();

            private void Say(string what)
            {
                Log.Add(what);
                Threads.Add(Environment.CurrentManagedThreadId);
            }

            public Events()
            {
                AboutToBeginPublishingEventHandler begin = (s, e) =>
                    Say(
                        "AboutToBeginPublishing " + e.DsdData.SheetType + " " + e.DsdData.GetDsdEntryCollection().Count
                    );
                BeginPublishingSheetEventHandler sheet = (s, e) =>
                    Say(
                        "BeginPublishingSheet "
                            + e.DsdEntry.Title
                            + " "
                            + Path.GetFileName(e.DsdEntry.DwgName)
                            + " "
                            + e.DsdEntry.Layout
                    );
                BeginSheetEventHandler drawn = (s, e) => Say("BeginSheet " + e.CanonicalMediaName);
                EndSheetEventHandler done = (s, e) => Say("EndSheet");
                AboutToEndPublishingEventHandler ending = (s, e) => Say("AboutToEndPublishing");
                EndPublishEventHandler end = (s, e) =>
                    Say("EndPublish " + Path.GetFileName(e.DwfFileName) + " " + e.IsMultiSheetDwf);
                CancelledOrFailedPublishingEventHandler failed = (s, e) => Say("CancelledOrFailedPublishing");
                _publisher.AboutToBeginPublishing += begin;
                _publisher.BeginPublishingSheet += sheet;
                _publisher.BeginSheet += drawn;
                _publisher.EndSheet += done;
                _publisher.AboutToEndPublishing += ending;
                _publisher.EndPublish += end;
                _publisher.CancelledOrFailedPublishing += failed;
                BeginPlotEventHandler plot = (s, e) => Say("BeginPlot");
                BeginDocumentEventHandler document = (s, e) => Say("BeginDocument");
                BeginPageEventHandler page = (s, e) => Say("BeginPage " + e.LastPage);
                EndPageEventHandler paged = (s, e) => Say("EndPage");
                EndDocumentEventHandler documented = (s, e) => Say("EndDocument");
                EndPlotEventHandler plotted = (s, e) => Say("EndPlot");
                _plots.BeginPlot += plot;
                _plots.BeginDocument += document;
                _plots.BeginPage += page;
                _plots.EndPage += paged;
                _plots.EndDocument += documented;
                _plots.EndPlot += plotted;
                _off.Add(() =>
                {
                    _publisher.AboutToBeginPublishing -= begin;
                    _publisher.BeginPublishingSheet -= sheet;
                    _publisher.BeginSheet -= drawn;
                    _publisher.EndSheet -= done;
                    _publisher.AboutToEndPublishing -= ending;
                    _publisher.EndPublish -= end;
                    _publisher.CancelledOrFailedPublishing -= failed;
                    _plots.BeginPlot -= plot;
                    _plots.BeginDocument -= document;
                    _plots.BeginPage -= page;
                    _plots.EndPage -= paged;
                    _plots.EndDocument -= documented;
                    _plots.EndPlot -= plotted;
                });
            }

            public void Dispose() => _off.ForEach(off => off());
        }

        [Fact]
        public void TheForumsRoutine_PublishesThePagesAutoCADPublishes() =>
            InApp(app =>
            {
                (string folder, _, _) = TwoDrawings(app);
                app.Session.Registry.Add(
                    new CadCommand("PUBLISHFOLDER", c =>
                        CadCodeRun.Body(c, () => ToolRun.Run(() => new PublishSample.Commands().PublishFolder()))
                    )
                );
                app.Session.Feed("PUBLISHFOLDER");
                app.Session.Feed(folder);

                Assert.False(app.Session.IsRunning, Said(app));
                string all = Path.Combine(folder, "all.pdf");
                Assert.True(File.Exists(all), Said(app));
                // AutoCAD 2021's three pages of the same drawings: the sheets of a.dwg, then b.dwg's.
                Assert.Equal(new[] { "595 842", "1191 842", "842 595" }, Sheets(all));
                Assert.Contains("Published 3 sheets.", Said(app));
                Assert.Equal((short)2, Application.GetSystemVariable("BACKGROUNDPLOT"));
            });

        [Fact]
        public void APublish_TellsItsEventsInAutoCADsOrder() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                using var events = new Events();
                Publish(app, Sheets(SheetType.MultiPdf, folder, Sheet(a, "Two", "second"), Sheet(a, "One", "first")));

                Assert.Equal(
                    new[]
                    {
                        "AboutToBeginPublishing MultiPdf 2",
                        "BeginPlot",
                        "BeginDocument",
                        "BeginPublishingSheet second a.dwg Two",
                        "BeginPage False",
                        "BeginSheet " + A3,
                        "EndSheet",
                        "EndPage",
                        "BeginPublishingSheet first a.dwg One",
                        "BeginPage True",
                        "BeginSheet " + A4,
                        "EndSheet",
                        "EndPage",
                        "EndDocument",
                        "EndPlot",
                        "AboutToEndPublishing",
                        "EndPublish all.pdf True",
                    },
                    events.Log
                );
                Assert.Equal(new[] { "1191 842", "595 842" }, Sheets(Path.Combine(folder, "all.pdf")));
            });

        [Fact]
        public void ASheetsIds_AreTheSameInItsEventsAndAtTheNextPublish() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                var ids = new List<string>();
                var drawn = new List<PublishSheetEventArgs>();
                BeginPublishingSheetEventHandler sheet = (s, e) => ids.Add(e.UniqueId);
                BeginSheetEventHandler begins = (s, e) =>
                {
                    ids.Add(e.UniqueLayoutId);
                    drawn.Add(e);
                };
                Application.Publisher.BeginPublishingSheet += sheet;
                Application.Publisher.BeginSheet += begins;

                try
                {
                    Publish(app, Sheets(SheetType.SinglePdf, folder, Sheet(a, "One", "s")));
                    Publish(app, Sheets(SheetType.SinglePdf, folder, Sheet(app.At("plan.dxf"), "Model", "m")));
                }
                finally
                {
                    Application.Publisher.BeginPublishingSheet -= sheet;
                    Application.Publisher.BeginSheet -= begins;
                }

                Assert.Equal(4, ids.Count);
                Assert.Equal(ids[0], ids[1]);
                Assert.Equal(ids[2], ids[3]);
                Assert.NotEqual(ids[0], ids[2]);
                Assert.True(Guid.TryParse(ids[0], out _));
                PublishSheetEventArgs one = drawn[0];
                Assert.Equal("DWG To PDF.pc3", one.Configuration);
                Assert.Equal(A4, one.CanonicalMediaName);
                Assert.False(one.IsModelLayout);
                Assert.Equal(PlotType.Layout, one.PlotType);
                Assert.Equal(1.0, one.DrawingScale, 9);
                Assert.Equal("s.pdf", one.PlotToFileName);
                Assert.Equal(folder + "\\", one.PlotToFilePath);
                Assert.True(drawn[1].IsModelLayout);
            });

        [Fact]
        public void ASheetThatCannotBePlotted_IsPassedOverAndTold() =>
            InApp(app =>
            {
                (string folder, string a, string b) = TwoDrawings(app);
                File.WriteAllText(Path.Combine(folder, "broken.dwg"), "not a drawing");
                Publish(
                    app,
                    Sheets(
                        SheetType.SinglePdf,
                        folder,
                        Sheet(a, "One", "s1"),
                        Sheet(a, "Nope", "s2"),
                        Sheet(Path.Combine(folder, "gone.dwg"), "One", "s3"),
                        Sheet(Path.Combine(folder, "broken.dwg"), "One", "s4"),
                        Sheet(b, "Plan", "s5", "NoSetup"),
                        Sheet(b, "Plan", "s6")
                    )
                );

                // As AutoCAD 2021 for single sheets: s1 and s6 are written, the others are not.
                Assert.Equal(
                    new[] { "s1.pdf", "s6.pdf" },
                    Directory.GetFiles(folder, "*.pdf").Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal)
                );
                string said = Said(app);
                Assert.Contains("s2: Layout not found. Not published.", said);
                Assert.Contains("s3: Drawing not found. Not published.", said);
                Assert.Contains("s4: Drawing failed to load. Not published.", said);
                Assert.Contains("s5: Page setup not found. Not published.", said);
                Assert.Contains("Publish complete: 2 sheets published, 4 sheets not published.", said);
            });

        [Fact]
        public void PageSetupsOfTheDrawingOrOfAnother_AreTheSheets() =>
            InApp(app =>
            {
                (string folder, string a, string b) = TwoDrawings(app);
                Publish(
                    app,
                    Sheets(
                        SheetType.MultiPdf,
                        folder,
                        Sheet(a, "One", "n1", "Big"),
                        Sheet(a, "Two", "n2", "Big", b),
                        Sheet(a, "Two", "n2")
                    )
                );

                Assert.Equal(new[] { "1684 1191", "1684 1191", "1191 842" }, Sheets(Path.Combine(folder, "all.pdf")));
            });

        [Fact]
        public void ANameAskedForIsAsked_AndACancelPublishesNothing() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                DsdData data = Sheets(SheetType.MultiPdf, folder, Sheet(a, "One", "s"));
                data.PromptForDwfName = true;
                var asked = new List<string>();
                app.Model.AskSheetSetPublishFile = offered =>
                {
                    asked.Add(offered);
                    return asked.Count == 1 ? null : app.At("chosen.pdf");
                };

                Publish(app, data);
                Assert.Empty(Directory.GetFiles(folder, "*.pdf"));
                Assert.Contains("The publishing operation was canceled.", Said(app));
                Publish(app, data);
                Assert.True(File.Exists(app.At("chosen.pdf")));
                Assert.Equal(new[] { Path.Combine(folder, "all.pdf"), Path.Combine(folder, "all.pdf") }, asked);
            });

        [Fact]
        public void TheOriginalDevice_SendsASheetToThePrinterItsPageSetupNames() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                app.Tool(db =>
                {
                    using var side = new Database(false, true);
                    side.ReadDwgFile(a, FileOpenMode.OpenForReadAndAllShare, true, null);

                    using (Transaction tr = side.TransactionManager.StartTransaction())
                    {
                        var layout = (Layout)tr.GetObject(LayoutId(side, "One"), OpenMode.ForWrite);
                        PlotSettingsValidator.Current.SetPlotConfigurationName(layout, "Office printer", null);
                        tr.Commit();
                    }

                    side.SaveAs(app.At("printed.dwg"), DwgVersion.Current);
                });
                using var events = new Events();
                DsdData data = Sheets(
                    SheetType.OriginalDevice,
                    folder,
                    Sheet(app.At("printed.dwg"), "One", "paper"),
                    Sheet(a, "Two", "file")
                );
                data.NoOfCopies = 2;
                Publish(app, data);

                Assert.Equal(2, Assert.Single(app.Printer.Jobs).Copies);
                Assert.Equal(new[] { "1191 842" }, Sheets(Path.Combine(folder, "file.pdf")));
                Assert.Contains("BeginPublishingSheet paper printed.dwg One", events.Log);
                Assert.Contains("BeginPublishingSheet file a.dwg Two", events.Log);
                Assert.Equal("EndPublish file.pdf False", events.Log[^1]);
            });

        [Fact]
        public void PublishDsd_PublishesTheFileItsPathsFromItsFolder() =>
            InApp(app =>
            {
                (string folder, _, _) = TwoDrawings(app);
                string list = Path.Combine(folder, "rel.dsd");
                Sheets(SheetType.MultiPdf, folder, Sheet("a.dwg", "Two", "x")).WriteDsd(list);
                int answer = 0;
                using var events = new Events();
                app.Tool(_ => answer = Application.Publisher.PublishDsd(list, new PlotProgressDialog(false, 1, true)));

                Assert.Equal(1, answer);
                Assert.Equal(new[] { "1191 842" }, Sheets(Path.Combine(folder, "all.pdf")));
                Assert.Contains("AboutToBeginPublishing MultiPdf 1", events.Log);

                app.Tool(_ =>
                    answer = Application.Publisher.PublishDsd(app.At("no.dsd"), new PlotProgressDialog(false, 1, true))
                );
                Assert.Equal(1, answer);
                Assert.Contains("Error reading list file.", Said(app));
            });

        [Fact]
        public void DwfAndNullsAndASecondPublish_AreRefused() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                DsdData data = Sheets(SheetType.MultiDwf, folder, Sheet(a, "One", "s"));

                app.Tool(_ =>
                {
                    PlotConfig config = PlotConfigManager.SetCurrentConfig("DWG To PDF.pc3");
                    var refused = Assert.Throws<OpenCAD2D.Runtime.Exception>(() =>
                        Application.Publisher.PublishExecute(data, config)
                    );
                    Assert.Equal(ErrorStatus.NotApplicable, refused.ErrorStatus);
                    Assert.Contains("DWF", refused.Message);
                    Assert.Throws<NullReferenceException>(() => Application.Publisher.PublishExecute(null, config));
                    Assert.Throws<NullReferenceException>(() => Application.Publisher.PublishExecute(data, null));
                    Assert.Throws<NullReferenceException>(() => Application.Publisher.PublishDsd("x.dsd", null));
                });

                data.SheetType = SheetType.SinglePdf;
                ErrorStatus inside = ErrorStatus.OK;
                EndSheetEventHandler again = (s, e) =>
                {
                    try
                    {
                        Application.Publisher.PublishExecute(data, PlotConfigManager.CurrentConfig);
                    }
                    catch (OpenCAD2D.Runtime.Exception x)
                    {
                        inside = x.ErrorStatus;
                    }

                    throw new InvalidOperationException("a handler of mine");
                };
                Application.Publisher.EndSheet += again;

                try
                {
                    Publish(app, data);
                }
                finally
                {
                    Application.Publisher.EndSheet -= again;
                }

                Assert.Equal(ErrorStatus.PlotAlreadyStarted, inside);
                // A handler that throws stops neither the publish nor the next one.
                Assert.True(File.Exists(Path.Combine(folder, "s.pdf")));
                Assert.Contains("error in event handler: a handler of mine", Said(app));
                Publish(app, data);
                Assert.DoesNotContain("The publish failed", Said(app));
            });

        [Fact]
        public void APublishThatWritesNothing_TellsItFailed() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                using var events = new Events();
                Publish(app, Sheets(SheetType.SinglePdf, folder, Sheet(a, "Nope", "s")));

                Assert.Equal(new[] { "AboutToBeginPublishing SinglePdf 1", "CancelledOrFailedPublishing" }, events.Log);
            });

        [Fact]
        public void TheAppsOwnPublish_TellsTheSameEvents() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                string list = Path.Combine(folder, "p.dsd");
                Sheets(SheetType.MultiPdf, folder, Sheet(a, "One", "s")).WriteDsd(list);
                using var events = new Events();
                app.Session.Feed("-PUBLISH");
                app.Session.Feed(list);

                Assert.Equal("AboutToBeginPublishing MultiPdf 1", events.Log[0]);
                Assert.Equal("BeginPublishingSheet s a.dwg One", events.Log[3]);
                Assert.Equal("EndPublish all.pdf True", events.Log[^1]);
            });

        [Fact]
        public void ACommandThatAskedSomething_PublishesAndItsHandlersReadTheDrawing() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                DsdData data = Sheets(SheetType.SinglePdf, folder, Sheet(a, "One", "s"));
                var read = new List<string>();
                Exception thrown = null;
                BeginSheetEventHandler handler = (s, e) =>
                {
                    try
                    {
                        Database db = Application.DocumentManager.MdiActiveDocument.Database;
                        using Transaction tr = db.TransactionManager.StartTransaction();
                        var table = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                        read.Add(table.Has(BlockTableRecord.ModelSpace).ToString());
                        tr.Commit();
                    }
                    catch (Exception x)
                    {
                        thrown = x;
                    }
                };
                app.Session.Registry.Add(new CadCommand("ASKTHENPUBLISH", c => CadCodeRun.Body(c, () => ToolRun.Run(
                                () =>
                                {
                                    var editor = Application.DocumentManager.MdiActiveDocument.Editor;
                                    editor.GetString("\nName: ");
                                    Application.Publisher.PublishExecute(
                                        data,
                                        PlotConfigManager.SetCurrentConfig("DWG To PDF.pc3")
                                    );
                                }
                            ))));
                Application.Publisher.BeginSheet += handler;

                try
                {
                    app.Session.Feed("ASKTHENPUBLISH");
                    app.Session.Feed("x");
                }
                finally
                {
                    Application.Publisher.BeginSheet -= handler;
                }

                Assert.False(app.Session.IsRunning, Said(app));
                Assert.True(thrown == null, thrown?.ToString());
                Assert.Equal(new[] { "True" }, read);
                Assert.True(File.Exists(Path.Combine(folder, "s.pdf")), Said(app));
            });

        [Fact]
        public void APublishChangesNothingOfTheDrawing() =>
            InApp(app =>
            {
                (string folder, _, _) = TwoDrawings(app);
                CadDocument document = app.Session.Document;
                (bool modified, long changes) = (document.IsModified, document.ChangeCount);
                Publish(app, Sheets(SheetType.SinglePdf, folder, Sheet(app.At("plan.dxf"), "Model", "m")));

                Assert.True(File.Exists(Path.Combine(folder, "m.pdf")), Said(app));
                Assert.Equal((modified, changes), (document.IsModified, document.ChangeCount));
            });

        [Fact]
        public void ASheetPublishedAgain_ShowsWhatTheToolChangedInTheSameCommand() =>
            InApp(app =>
            {
                string folder = app.At("set");
                Directory.CreateDirectory(folder);
                string plan = app.At("plan.dxf");
                string File_(string name) => Path.Combine(folder, name + ".pdf");

                app.Tool(db =>
                {
                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        var model = (Layout)tr.GetObject(LayoutId(db, "Model"), OpenMode.ForWrite);
                        Fit(PlotSettingsValidator.Current, model);
                        tr.Commit();
                    }

                    PlotConfig config = PlotConfigManager.SetCurrentConfig("DWG To PDF.pc3");
                    Application.Publisher.PublishExecute(
                        Sheets(SheetType.SinglePdf, folder, Sheet(plan, "Model", "before")),
                        config
                    );

                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                        var line = new Line(new Point3d(0, 50, 0), new Point3d(200, 50, 0));
                        space.AppendEntity(line);
                        tr.AddNewlyCreatedDBObject(line, true);
                        tr.Commit();
                    }

                    Application.Publisher.PublishExecute(
                        Sheets(SheetType.SinglePdf, folder, Sheet(plan, "Model", "after")),
                        config
                    );
                });

                Assert.NotEqual(Assert.Single(Pages(File_("before"))), Assert.Single(Pages(File_("after"))));
            });

        // A sheet set's publish to PDF runs on a thread of its own, where a tool's handler must not run.
        [Fact]
        public void APublishOnAThreadOfItsOwn_TellsOnTheWindowsThread() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                var list = new CadPublishList(app.Session.Document) { Session = app.Session };
                list.AddLayout(a, "One", "one");
                list.AddLayout(a, "Two", "two");
                list.SheetSetFile = app.At("set.dst");
                var sets = new List<string>();
                BeginSheetEventHandler set = (s, e) => sets.Add(Application.Publisher.CurrentPublishedSheetSetPath);
                Application.Publisher.BeginSheet += set;
                using var events = new Events();
                CadPublishResult result = SheetSetPublishProgressWindow.Run(null, list, null);
                Application.Publisher.BeginSheet -= set;
                Assert.Equal(new[] { app.At("set.dst"), app.At("set.dst") }, sets);
                Assert.Equal(string.Empty, Application.Publisher.CurrentPublishedSheetSetPath);

                Assert.Equal(2, result.Written);
                Assert.Contains("BeginPublishingSheet one a.dwg One", events.Log);
                Assert.Contains("BeginPage True", events.Log);
                Assert.Contains("EndPlot", events.Log);
                Assert.Equal(new[] { Environment.CurrentManagedThreadId }, events.Threads.Distinct());
            });
    }
}
