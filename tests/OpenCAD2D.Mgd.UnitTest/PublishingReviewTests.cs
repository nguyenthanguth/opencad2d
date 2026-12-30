using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using OpenCAD2D.ApplicationServices;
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

namespace OpenCAD2D.Mgd.UnitTest
{
    public sealed partial class PlottingWindowTests
    {
        private static void AppendLine(Transaction tr, Database db, double y)
        {
            var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            var line = new Line(new Point3d(0, y, 0), new Point3d(200, y, 0));
            space.AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
        }

        [Fact]
        public void ATransactionStillOpen_IsOnThePublishedPage() =>
            InApp(app =>
            {
                string folder = app.At("set");
                Directory.CreateDirectory(folder);
                string plan = app.At("plan.dxf");
                string Page_(string name) => Assert.Single(Pages(Path.Combine(folder, name + ".pdf")));

                app.Tool(db =>
                {
                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        var model = (Layout)tr.GetObject(LayoutId(db, "Model"), OpenMode.ForWrite);
                        Fit(PlotSettingsValidator.Current, model);
                        tr.Commit();
                    }

                    PlotConfig config = PlotConfigManager.SetCurrentConfig("DWG To PDF.pc3");
                    void Out(string name) =>
                        Application.Publisher.PublishExecute(
                            Sheets(SheetType.SinglePdf, folder, Sheet(plan, "Model", name)),
                            config
                        );

                    Out("before");

                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        AppendLine(tr, db, 50);
                        Out("open");
                    }

                    Out("aborted");

                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        AppendLine(tr, db, 50);
                        tr.Commit();
                    }

                    Out("committed");
                });

                Assert.NotEqual(Page_("before"), Page_("committed"));
                Assert.Equal(Page_("committed"), Page_("open"));
                Assert.Equal(Page_("before"), Page_("aborted"));
            });

        // A drawing of the list open in the window and not current: published as last saved, and said so.
        [Fact]
        public void ADrawingOpenAndChanged_IsPublishedAsSavedAndTold() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                Publish(app, Sheets(SheetType.SinglePdf, folder, Sheet(a, "One", "saved")));
                Assert.True(app.Model.Open(a));
                app.Tool(db =>
                {
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    new LayoutManager(db).CurrentLayout = "One";
                    AppendLine(tr, db, 50);
                    tr.Commit();
                });
                Assert.True(app.Model.Document.IsModified);
                Assert.True(app.Model.Open(app.At("plan.dxf")));
                Publish(app, Sheets(SheetType.SinglePdf, folder, Sheet(a, "One", "other")));

                Assert.Contains("a.dwg has changes that are not saved", Said(app));
                Assert.Equal(Pages(Path.Combine(folder, "saved.pdf")), Pages(Path.Combine(folder, "other.pdf")));
            });

        [Fact]
        public void ADrawingTheToolHoldsInTheBackground_IsPublishedOrTold() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                app.Tool(db =>
                {
                    using var side = new Database(false, true);
                    side.ReadDwgFile(a, FileOpenMode.OpenForReadAndWriteNoShare, true, null);
                    Application.Publisher.PublishExecute(
                        Sheets(SheetType.SinglePdf, folder, Sheet(a, "One", "held")),
                        PlotConfigManager.SetCurrentConfig("DWG To PDF.pc3")
                    );
                });

                Assert.True(File.Exists(Path.Combine(folder, "held.pdf")), Said(app));
            });

        // The progress window of a sheet set's publish, shown over a window off the screen: a test shows none on it.
        private static CadPublishResult RunSheetSet(CadPublishList list, MainViewModel host = null)
        {
            var owner = new System.Windows.Window
            {
                Left = NoWindowsGuard.OffScreen,
                Top = NoWindowsGuard.OffScreen,
                Width = 10,
                Height = 10,
                ShowInTaskbar = false,
                ShowActivated = false,
            };
            owner.Show();

            try
            {
                return SheetSetPublishProgressWindow.Run(owner, list, null, host);
            }
            finally
            {
                owner.Close();
            }
        }

        private enum Route
        {
            Tool,
            Command,
            SheetSet,
        }

        // Publishes One and Two of a drawing into one PDF by one of the three ways there are.
        private static void PublishBy(App app, Route route, string folder, string a)
        {
            string all = Path.Combine(folder, "all.pdf");
            DsdData data = Sheets(SheetType.MultiPdf, folder, Sheet(a, "One", "one"), Sheet(a, "Two", "two"));

            if (route == Route.Tool)
            {
                Publish(app, data);
            }
            else if (route == Route.Command)
            {
                string list = Path.Combine(folder, "p.dsd");
                data.WriteDsd(list);
                app.Session.Feed("-PUBLISH");
                app.Session.Feed(list);
            }
            else
            {
                var list = new CadPublishList(app.Session.Document) { Session = app.Session };
                list.AddLayout(a, "One", "one");
                list.AddLayout(a, "Two", "two");
                list.Options.MultiSheet = true;
                list.Options.FileName = all;
                RunSheetSet(list);
            }
        }

        private static string Unbalanced(IReadOnlyList<string> log)
        {
            int Of(string start) => log.Count(l => l.StartsWith(start, StringComparison.Ordinal));
            var pairs = new[]
            {
                ("Publishing", Of("AboutToBeginPublishing"), Of("EndPublish ") + Of("CancelledOrFailedPublishing")),
                ("Plot", Of("BeginPlot"), Of("EndPlot")),
                ("Document", Of("BeginDocument"), Of("EndDocument")),
                ("Page", Of("BeginPage "), Of("EndPage")),
                ("Sheet", Of("BeginSheet "), Of("EndSheet")),
            };
            return string.Join(
                ", ",
                pairs.Where(p => p.Item2 != p.Item3).Select(p => $"{p.Item1} {p.Item2}/{p.Item3}")
            );
        }

        // Runs `act` once at the first BeginSheet, then at the first EndSheet, and so on for each event, by each way of
        // publishing; what goes wrong is gathered and shown together.
        private static void Attack(Action<App, Route, string> act, params Route[] routes) =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                var wrong = new List<string>();
                string all = Path.Combine(folder, "all.pdf");

                foreach (Route route in routes)
                {
                    foreach (string at in new[] { "about", "sheet", "drawn", "done", "ending", "plotted", "end" })
                    {
                        File.Delete(all);
                        app.Model.Open(app.At("plan.dxf"));
                        string label = route + " " + at;
                        bool acted = false;
                        void Act(string here)
                        {
                            if (here == at && !acted)
                            {
                                acted = true;

                                try
                                {
                                    act(app, route, folder);
                                }
                                catch (Exception e)
                                {
                                    wrong.Add(label + " handler: " + e.GetType().Name + " " + e.Message);
                                }
                            }
                        }

                        Publisher publisher = Application.Publisher;
                        var plots = new PlotReactorManager();
                        AboutToBeginPublishingEventHandler about = (s, e) => Act("about");
                        BeginPublishingSheetEventHandler sheet = (s, e) => Act("sheet");
                        BeginSheetEventHandler drawn = (s, e) => Act("drawn");
                        EndSheetEventHandler done = (s, e) => Act("done");
                        AboutToEndPublishingEventHandler ending = (s, e) => Act("ending");
                        EndPlotEventHandler plotted = (s, e) => Act("plotted");
                        EndPublishEventHandler end = (s, e) => Act("end");
                        using var events = new Events();
                        publisher.AboutToBeginPublishing += about;
                        publisher.BeginPublishingSheet += sheet;
                        publisher.BeginSheet += drawn;
                        publisher.EndSheet += done;
                        publisher.AboutToEndPublishing += ending;
                        plots.EndPlot += plotted;
                        publisher.EndPublish += end;

                        try
                        {
                            PublishBy(app, route, folder, a);
                        }
                        catch (Exception e)
                        {
                            wrong.Add(label + ": " + e.GetType().Name + " " + e.Message);
                        }
                        finally
                        {
                            publisher.AboutToBeginPublishing -= about;
                            publisher.BeginPublishingSheet -= sheet;
                            publisher.BeginSheet -= drawn;
                            publisher.EndSheet -= done;
                            publisher.AboutToEndPublishing -= ending;
                            plots.EndPlot -= plotted;
                            publisher.EndPublish -= end;
                        }

                        if (Unbalanced(events.Log) is { Length: > 0 } odd)
                        {
                            wrong.Add(label + " unbalanced: " + odd + " | " + string.Join("; ", events.Log));
                        }

                        if (!acted)
                        {
                            wrong.Add(label + " not raised");
                        }

                        if (!File.Exists(all) || Sheets(all).Length != 2)
                        {
                            wrong.Add(label + ": no file of two pages. " + app.Session?.History.LastOrDefault());
                        }

                        if (app.Session?.IsRunning == true)
                        {
                            wrong.Add(label + ": a command is left running");
                            app.Session.Escape();
                        }
                    }
                }

                Assert.True(wrong.Count == 0, string.Join("\n", wrong));
            });

        [Fact]
        public void HandlersThatWriteTheDrawing_LeaveThePublishWhole() =>
            Attack(
                (app, route, folder) =>
                {
                    var doc = Application.DocumentManager.MdiActiveDocument;
                    using (doc.LockDocument())
                    using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        AppendLine(tr, doc.Database, 30);
                        tr.Commit();
                    }
                },
                Route.Tool,
                Route.Command,
                Route.SheetSet
            );

        [Fact]
        public void HandlersThatPlotWithAnEngine_LeaveThePublishWhole() =>
            Attack(
                (app, route, folder) =>
                {
                    var doc = Application.DocumentManager.MdiActiveDocument;
                    string file = Path.Combine(folder, "engine.pdf");
                    File.Delete(file);
                    using (doc.LockDocument())
                    using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        PlotSettings setup = Setup(doc.Database, tr, "Model", Fit);
                        Plot(Info(doc.Database, "Model", setup), file);
                        tr.Commit();
                    }

                    Assert.True(File.Exists(file));
                },
                Route.Tool,
                Route.Command,
                Route.SheetSet
            );

        [Fact]
        public void HandlersThatPublishAgain_AreRefusedAndLeaveThePublishWhole() =>
            Attack(
                (app, route, folder) =>
                {
                    var data = Sheets(SheetType.SinglePdf, folder, Sheet(app.At("plan.dxf"), "Model", "again"));

                    try
                    {
                        Application.Publisher.PublishExecute(
                            data,
                            PlotConfigManager.SetCurrentConfig("DWG To PDF.pc3")
                        );
                    }
                    catch (OpenCAD2D.Runtime.Exception x) when (x.ErrorStatus == ErrorStatus.PlotAlreadyStarted) { }
                },
                Route.Tool,
                Route.Command,
                Route.SheetSet
            );

        [Fact]
        public void HandlersThatThrow_LeaveThePublishWhole() =>
            Attack(
                (app, route, folder) => ApplicationServices.EventList.Report(new InvalidOperationException("mine")),
                Route.Tool
            );

        // The app's own PUBLISH run while a sheet set publishes, by a handler that feeds the command line.
        [Fact]
        public void APublishStartedWhileASheetSetPublishes_LeavesBothTheirEvents() =>
            Attack(
                (app, route, folder) =>
                {
                    string list = Path.Combine(folder, "inner.dsd");
                    Sheets(SheetType.SinglePdf, folder, Sheet(app.At("plan.dxf"), "Model", "inner")).WriteDsd(list);
                    app.Session.Feed("-PUBLISH");
                    app.Session.Feed(list);
                    Assert.True(File.Exists(Path.Combine(folder, "inner.pdf")), Said(app));
                    File.Delete(Path.Combine(folder, "inner.pdf"));
                },
                Route.SheetSet
            );

        private static void CancelPublish()
        {
            if (CadProgressMeter.Current is { } meter)
            {
                meter.Cancel();
                return;
            }

            foreach (PresentationSource source in PresentationSource.CurrentSources)
            {
                if (source.RootVisual is SheetSetPublishProgressWindow window)
                {
                    window.Model.Cancel();
                }
            }
        }

        [Fact]
        public void ACancelInTheMiddle_EndsWhatBegan() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                var wrong = new List<string>();
                string all = Path.Combine(folder, "all.pdf");

                foreach (Route route in new[] { Route.Tool, Route.Command, Route.SheetSet })
                {
                    foreach (string at in new[] { "about", "sheet", "drawn", "done" })
                    {
                        File.WriteAllText(all, "what stood there");
                        void Act(string here)
                        {
                            if (here == at)
                            {
                                CancelPublish();
                            }
                        }

                        Publisher publisher = Application.Publisher;
                        AboutToBeginPublishingEventHandler about = (s, e) => Act("about");
                        BeginPublishingSheetEventHandler sheet = (s, e) => Act("sheet");
                        BeginSheetEventHandler drawn = (s, e) => Act("drawn");
                        EndSheetEventHandler done = (s, e) => Act("done");
                        using var events = new Events();
                        publisher.AboutToBeginPublishing += about;
                        publisher.BeginPublishingSheet += sheet;
                        publisher.BeginSheet += drawn;
                        publisher.EndSheet += done;

                        try
                        {
                            PublishBy(app, route, folder, a);
                        }
                        catch (Exception e)
                        {
                            wrong.Add(route + " " + at + ": " + e.GetType().Name + " " + e.Message);
                        }
                        finally
                        {
                            publisher.AboutToBeginPublishing -= about;
                            publisher.BeginPublishingSheet -= sheet;
                            publisher.BeginSheet -= drawn;
                            publisher.EndSheet -= done;
                        }

                        if (Unbalanced(events.Log) is { Length: > 0 } odd)
                        {
                            wrong.Add(route + " " + at + " unbalanced: " + odd);
                        }

                        if (
                            events.Log.LastOrDefault() != "CancelledOrFailedPublishing"
                            || File.ReadAllText(all) != "what stood there"
                        )
                        {
                            wrong.Add(route + " " + at + ": " + string.Join("; ", events.Log));
                        }
                    }
                }

                Assert.True(wrong.Count == 0, string.Join("\n", wrong));
            });

        [Fact]
        public void AHandlerThatAsksOrClosesTheDrawing_LeavesThePublishWhole() =>
            Attack(
                (app, route, folder) =>
                {
                    try
                    {
                        Application.DocumentManager.MdiActiveDocument.Editor.GetString("\nAsk: ");
                    }
                    catch (InvalidOperationException) { }
                    catch (OpenCAD2D.Runtime.Exception) { }

                    try
                    {
                        Application.DocumentManager.MdiActiveDocument.CloseAndDiscard();
                    }
                    catch (InvalidOperationException) { }
                    catch (OpenCAD2D.Runtime.Exception) { }
                },
                Route.SheetSet
            );

        [Fact]
        public void FilesThatCannotBeWritten_AreToldAndWhatStoodThereStays() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                string all = Path.Combine(folder, "all.pdf");
                File.WriteAllText(all, "what stood there");
                Publish(app, Sheets(SheetType.MultiPdf, folder, Sheet(a, "Nope", "x")));
                Assert.Equal("what stood there", File.ReadAllText(all));

                using var events = new Events();

                using (new FileStream(all, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    Publish(app, Sheets(SheetType.MultiPdf, folder, Sheet(a, "One", "x")));
                }

                Assert.Equal("what stood there", File.ReadAllText(all));
                Assert.Contains("all.pdf was not written", Said(app));
                Assert.Equal("CancelledOrFailedPublishing", events.Log[^1]);
                Assert.Equal(string.Empty, Unbalanced(events.Log));

                using (new FileStream(all, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    Publish(app, Sheets(SheetType.SinglePdf, folder, Sheet(a, "One", "all"), Sheet(a, "Two", "other")));
                }

                Assert.True(File.Exists(Path.Combine(folder, "other.pdf")), Said(app));

                // A folder that is not there is made, as PUBLISH makes it.
                DsdData deep = Sheets(SheetType.MultiPdf, folder, Sheet(a, "One", "x"));
                deep.DestinationName = Path.Combine(folder, "new", "er", "all.pdf");
                Publish(app, deep);
                Assert.True(File.Exists(deep.DestinationName), Said(app));
            });

        // Names that make one file name are still a file each, none holding two sheets.
        [Fact]
        public void SheetsWhoseNamesMakeOneFileName_AreAFileEach() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                Publish(
                    app,
                    Sheets(
                        SheetType.SinglePdf,
                        folder,
                        Sheet(a, "One", "a:b"),
                        Sheet(a, "Two", "a_b"),
                        Sheet(a, "One", "A_B"),
                        Sheet(a, "Two", string.Empty)
                    )
                );

                string[] files = Directory.GetFiles(folder, "*.pdf").Select(Path.GetFileName).ToArray();
                Assert.True(files.Length == 4, string.Join(", ", files) + "\n" + Said(app));
                Assert.All(files, f => Assert.Single(Sheets(Path.Combine(folder, f))));
            });

        [Fact]
        public void APrinterThatFails_IsToldAndTheOthersArePublished() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                app.Tool(_ =>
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
                app.Model.WindowsPrinters = () => new IPlotPrinter[] { new JammedPrinter() };
                using var events = new Events();
                Publish(
                    app,
                    Sheets(
                        SheetType.OriginalDevice,
                        folder,
                        Sheet(app.At("printed.dwg"), "One", "paper"),
                        Sheet(a, "Two", "file")
                    )
                );

                Assert.Contains("paper was not printed: jammed", Said(app));
                Assert.True(File.Exists(Path.Combine(folder, "file.pdf")), Said(app));
                Assert.Equal(string.Empty, Unbalanced(events.Log));
            });

        private sealed class JammedPrinter : IPlotPrinter
        {
            public string Name => "Office printer";

            public bool IsNetwork => false;

            public IReadOnlyList<CadPaper> GetPapers() => CadPaper.Standard.Where(p => p.Name == "ISO A4").ToList();

            public void Print(PlotPrintJob job) => throw new InvalidOperationException("jammed");
        }

        // A handler of a sheet set's publish runs while the worker waits for it: a close asked there must not wait for the
        // worker in turn, so the app and the drawing stay open.
        [Fact]
        public void AHandlerThatClosesTheAppWhileASheetSetPublishes_DoesNotHang() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                string dst = app.At("set.dst");
                SheetSets.CadSheetSetFile file = SheetSets.CadSheetSetFile.Create(dst, "Set", null);
                file.Change(set =>
                {
                    set.PublishOptions.PromptForName = false;
                    set.ImportLayouts(a, new[] { "One", "Two" }, false);
                });
                app.Model.RunSheetSetPublish = (list, printers) => RunSheetSet(list, app.Model);
                // Where the publish is asked about, the user cancels it; the drawing open is closed unsaved.
                app.Model.AskSaveAll = documents => CadSaveChoice.DontSave;
                app.Model.AskPublishInProgress = info => CadPublishExitChoice.CancelPublish;
                var closed = new List<bool>();
                BeginSheetEventHandler handler = (s, e) => closed.Add(app.Model.ConfirmExit());
                Application.Publisher.BeginSheet += handler;
                using var events = new Events();

                try
                {
                    app.Model.PublishSheetSet(file, null, CadPublishTo.Pdf, null);
                }
                finally
                {
                    Application.Publisher.BeginSheet -= handler;
                }

                Assert.NotEmpty(closed);
                Assert.DoesNotContain(true, closed);
                Assert.True(app.Model.HasDocument);
                Assert.Equal(string.Empty, Unbalanced(events.Log));
            });

        // Cancel pressed as the last sheet ends: the file is written, and the publish is told as it was.
        [Fact]
        public void ACancelWithTheLastSheetOfASheetSet_TellsWhatWasWritten() =>
            InApp(app =>
            {
                (string folder, string a, _) = TwoDrawings(app);
                int done = 0;
                EndSheetEventHandler handler = (s, e) =>
                {
                    if (++done == 2)
                    {
                        CancelPublish();
                    }
                };
                Application.Publisher.EndSheet += handler;
                using var events = new Events();

                try
                {
                    PublishBy(app, Route.SheetSet, folder, a);
                }
                finally
                {
                    Application.Publisher.EndSheet -= handler;
                }

                Assert.Equal(2, done);
                Assert.Equal(2, Sheets(Path.Combine(folder, "all.pdf")).Length);
                Assert.Equal("EndPublish all.pdf True", events.Log[^1]);
            });
    }
}
