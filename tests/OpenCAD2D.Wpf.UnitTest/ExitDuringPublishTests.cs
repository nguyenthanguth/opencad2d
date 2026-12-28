using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Closing the app (<see cref="MainViewModel.ConfirmExit"/>, <see cref="MainViewModel.AskSaveBeforeExit"/>) or a drawing
    /// (<see cref="MainViewModel.CloseDocument"/>, <see cref="MainViewModel.CloseAllDocuments"/>) while a sheet set publish is
    /// running asks what to do rather than closing in the middle of writing the PDF.
    /// </summary>
    public sealed class ExitDuringPublishTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Opened(out string drawingPath)
        {
            drawingPath = Path.Combine(_folder.FullPath, "a101.dwg");
            DxfDatabase database = CadTemplate.CreateMetric();
            database.Layouts.Single(l => l.LayoutName == "Layout1").LayoutName = "Sheet";
            CadDocument.From(database, drawingPath).SaveAs(drawingPath);

            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(drawingPath));
            return model;
        }

        private SheetSetManagerViewModel TowerPalette(MainViewModel model, string drawingPath)
        {
            string dst = Path.Combine(_folder.FullPath, "Tower.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dst, "Example Tower", null);
            file.Change(set =>
            {
                set.PublishOptions.PromptForName = false;
                CadSheetSetSheet sheet = set.NewSubset("Architectural", null, false)
                    .ImportLayouts(drawingPath, new[] { "Sheet" }, false)[0];
                sheet.Number = "A-101";
                sheet.Title = "Ground Floor Plan";
            });
            var palette = new SheetSetManagerViewModel(model);
            Assert.True(palette.OpenSet(dst));
            return palette;
        }

        [Fact]
        public void ConfirmExitAndAskSaveBeforeExit_WhilePublishingWithNoHandler_KeepTheWindowOpen()
        {
            MainViewModel model = Opened(out string drawingPath);
            SheetSetManagerViewModel palette = TowerPalette(model, drawingPath);
            bool exitAllowed = true;
            bool sessionAllowed = true;
            bool stillOpen = false;

            model.RunSheetSetPublish = (list, printers) =>
            {
                sessionAllowed = model.AskSaveBeforeExit();
                exitAllowed = model.ConfirmExit();
                stillOpen = model.HasDocument;
                return new CadPublishResult();
            };

            model.PublishSheetSet(palette.Current, null, CadPublishTo.Pdf, null);

            Assert.False(sessionAllowed);
            Assert.False(exitAllowed);
            Assert.True(stillOpen);
            Assert.True(model.HasDocument);
        }

        [Fact]
        public void CloseDocumentAndCloseAll_OfTheDrawingBeingPublishedWithNoHandler_KeepTheDrawingOpen()
        {
            MainViewModel model = Opened(out string drawingPath);
            SheetSetManagerViewModel palette = TowerPalette(model, drawingPath);
            bool closedOne = true;
            bool closedAll = true;
            bool stillOpen = false;

            model.RunSheetSetPublish = (list, printers) =>
            {
                closedOne = model.CloseDocument();
                closedAll = model.CloseAllDocuments();
                stillOpen = model.HasDocument;
                return new CadPublishResult();
            };

            model.PublishSheetSet(palette.Current, null, CadPublishTo.Pdf, null);

            Assert.False(closedOne);
            Assert.False(closedAll);
            Assert.True(stillOpen);
            Assert.True(model.HasDocument);
        }

        [Fact]
        public void ConfirmExit_WhilePublishing_KeepOpenKeepsTheWindowAndJobRunning()
        {
            MainViewModel model = Opened(out string drawingPath);
            SheetSetManagerViewModel palette = TowerPalette(model, drawingPath);
            CadPublishInProgress asked = null;
            bool canceled = false;
            bool waited = false;
            bool exitAllowed = true;

            model.AskPublishInProgress = info =>
            {
                asked = info;
                return CadPublishExitChoice.KeepOpen;
            };
            model.RunSheetSetPublish = (list, printers) =>
            {
                using (model.TrackPublishJob(() => canceled = true, () => waited = true))
                {
                    exitAllowed = model.ConfirmExit();
                }

                return new CadPublishResult();
            };

            model.PublishSheetSet(palette.Current, null, CadPublishTo.Pdf, null);

            Assert.NotNull(asked);
            Assert.True(asked.ClosingApp);
            Assert.Equal("Example Tower", asked.SetName);
            Assert.EndsWith("Example Tower.pdf", asked.Target, StringComparison.OrdinalIgnoreCase);
            Assert.False(exitAllowed);
            Assert.False(canceled);
            Assert.False(waited);
            Assert.True(model.HasDocument);
        }

        [Fact]
        public void ConfirmExit_WhilePublishing_WaitForPublishWaitsUntilPdfIsCompleteThenCloses()
        {
            MainViewModel model = Opened(out string drawingPath);
            SheetSetManagerViewModel palette = TowerPalette(model, drawingPath);
            string targetPdf = null;
            bool jobFinishedBeforeExitReturned = false;
            bool exitAllowed = false;

            model.AskPublishInProgress = info => CadPublishExitChoice.WaitForPublish;
            model.RunSheetSetPublish = (list, printers) =>
            {
                targetPdf = list.MultiSheetFile();
                var allowFinish = new ManualResetEventSlim(false);
                Task worker = OwnThread.Run(() =>
                {
                    if (!allowFinish.Wait(WpfTestSync.GenerousTimeout))
                    {
                        throw new TimeoutException("The test did not let the publish finish in time.");
                    }
                    File.WriteAllText(targetPdf, "%PDF-complete");
                });

                using (
                    model.TrackPublishJob(
                        () => { },
                        () =>
                        {
                            allowFinish.Set();
                            worker.GetAwaiter().GetResult();
                        },
                        () => worker.IsCompleted
                    )
                )
                {
                    exitAllowed = model.ConfirmExit();
                    jobFinishedBeforeExitReturned = worker.IsCompleted;
                }

                return new CadPublishResult();
            };

            model.PublishSheetSet(palette.Current, null, CadPublishTo.Pdf, null);

            Assert.True(exitAllowed);
            Assert.True(jobFinishedBeforeExitReturned);
            Assert.False(model.HasDocument);
            Assert.True(File.Exists(targetPdf));
            Assert.Equal("%PDF-complete", File.ReadAllText(targetPdf));
        }

        [Fact]
        public void ConfirmExit_WhilePublishing_CancelPublishCancelsBeforeWritingPdfAndReportsCanceled()
        {
            MainViewModel model = Opened(out string drawingPath);
            SheetSetManagerViewModel palette = TowerPalette(model, drawingPath);
            string targetPdf = null;
            bool exitAllowed = false;

            model.AskPublishInProgress = info => CadPublishExitChoice.CancelPublish;
            model.RunSheetSetPublish = (list, printers) =>
            {
                targetPdf = list.MultiSheetFile();
                var cts = new CancellationTokenSource();
                var cancelReady = new ManualResetEventSlim(false);
                Task<CadPublishResult> worker = OwnThread.Run(() =>
                {
                    // Wait until ConfirmExit asks and cancels the token, then run the real CadPublisher with the cancelled token.
                    if (!cancelReady.Wait(WpfTestSync.GenerousTimeout))
                    {
                        throw new TimeoutException("ConfirmExit did not cancel the publish in time.");
                    }
                    return CadPublisher.Publish(list, printers, null, cts.Token);
                });

                using (
                    model.TrackPublishJob(
                        () =>
                        {
                            cts.Cancel();
                            cancelReady.Set();
                        },
                        () => worker.GetAwaiter().GetResult(),
                        () => worker.IsCompleted
                    )
                )
                {
                    exitAllowed = model.ConfirmExit();
                }

                CadPublishResult result = worker.GetAwaiter().GetResult();
                cts.Dispose();
                cancelReady.Dispose();
                return result;
            };

            model.PublishSheetSet(palette.Current, null, CadPublishTo.Pdf, null);

            Assert.True(exitAllowed);
            Assert.False(model.HasDocument);
            Assert.False(File.Exists(targetPdf));
            Assert.Contains(model.History, line => line.Contains("The publishing operation was canceled."));
            Assert.DoesNotContain(model.History, line => line.StartsWith("Published ", StringComparison.Ordinal));
        }

        [Fact]
        public void ConfirmExit_WhilePublishing_CancelPublishKeepsFinishedPdfWhenWorkerAlreadyCompleted()
        {
            MainViewModel model = Opened(out string drawingPath);
            SheetSetManagerViewModel palette = TowerPalette(model, drawingPath);
            string targetPdf = null;
            bool exitAllowed = false;

            model.AskPublishInProgress = info => CadPublishExitChoice.CancelPublish;
            model.RunSheetSetPublish = (list, printers) =>
            {
                targetPdf = list.MultiSheetFile();
                var allowFinish = new ManualResetEventSlim(false);
                Task<CadPublishResult> worker = OwnThread.Run(() =>
                {
                    if (!allowFinish.Wait(WpfTestSync.GenerousTimeout))
                    {
                        throw new TimeoutException("The test did not let the publish finish in time.");
                    }
                    return CadPublisher.Publish(list, printers, null, CancellationToken.None);
                });

                using (
                    model.TrackPublishJob(
                        () => allowFinish.Set(),
                        () => worker.GetAwaiter().GetResult(),
                        () => worker.IsCompleted
                    )
                )
                {
                    exitAllowed = model.ConfirmExit();
                }

                CadPublishResult result = worker.GetAwaiter().GetResult();
                allowFinish.Dispose();
                return result;
            };

            model.PublishSheetSet(palette.Current, null, CadPublishTo.Pdf, null);

            Assert.True(exitAllowed);
            Assert.False(model.HasDocument);
            Assert.True(File.Exists(targetPdf));
            Assert.Contains(model.History, line => line.StartsWith("Published ", StringComparison.Ordinal));
        }

        [Fact]
        public void AskSaveBeforeExit_CloseDocument_AndCloseFiles_AskSaveBeforePublish_SoCancelDoesNotCancelPublish()
        {
            MainViewModel model = Opened(out string publishedPath);
            string otherPath = _folder.Write("other.dxf", TestFiles.Room(out _, out _));
            Assert.True(model.Open(otherPath));
            Assert.True(model.Open(publishedPath));
            // Make the published drawing modified so Save changes? is asked.
            Assert.True(
                model
                    .Document.ApplyEdit("LINE", null, scope =>
                        scope.Append(
                            model.Document.ModelSpace,
                            new DxfLine(
                                new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                                new GeometryHelper.Geometry.GeoPoint3(5, 5, 0)
                            )
                        )
                    )
                    .Succeeded
            );

            SheetSetManagerViewModel palette = TowerPalette(model, publishedPath);
            int publishAsked = 0;
            bool publishCanceled = false;
            var callOrder = new List<string>();
            bool exitCanceled = true;
            bool closeOneCanceled = true;
            bool closeAllCanceled = true;

            model.AskSaveAll = docs =>
            {
                callOrder.Add("save-all");
                return CadSaveChoice.Cancel;
            };
            model.AskSaveChanges = doc =>
            {
                callOrder.Add("save-one");
                return CadSaveChoice.Cancel;
            };
            model.AskPublishInProgress = info =>
            {
                publishAsked++;
                callOrder.Add("publish");
                return CadPublishExitChoice.CancelPublish;
            };

            model.RunSheetSetPublish = (list, printers) =>
            {
                using (model.TrackPublishJob(() => publishCanceled = true, () => { }))
                {
                    exitCanceled = model.AskSaveBeforeExit();
                    closeOneCanceled = model.CloseDocument();
                    closeAllCanceled = model.CloseAllDocuments();
                }

                return new CadPublishResult();
            };

            model.PublishSheetSet(palette.Current, null, CadPublishTo.Pdf, null);

            Assert.False(exitCanceled);
            Assert.False(closeOneCanceled);
            Assert.False(closeAllCanceled);
            Assert.Equal(0, publishAsked);
            Assert.False(publishCanceled);
            Assert.Equal(new[] { "save-all", "save-one", "save-one" }, callOrder);
            Assert.Equal(2, model.OpenDocuments.Count);
        }

        [Fact]
        public void AskSaveBeforeExit_WhilePublishing_AsksOnceAndSessionEndConfirmExitDoesNotAskAgain()
        {
            MainViewModel model = Opened(out string drawingPath);
            SheetSetManagerViewModel palette = TowerPalette(model, drawingPath);
            int askedCount = 0;
            bool sessionAllowed = false;
            bool exitAllowed = false;

            model.AskPublishInProgress = info =>
            {
                askedCount++;
                return CadPublishExitChoice.WaitForPublish;
            };
            model.RunSheetSetPublish = (list, printers) =>
            {
                bool finished = false;

                using (model.TrackPublishJob(() => { }, () => finished = true, () => finished))
                {
                    sessionAllowed = model.AskSaveBeforeExit();
                    model.SessionEndAnswered = sessionAllowed;
                    exitAllowed = model.ConfirmExit();
                }

                return new CadPublishResult();
            };

            model.PublishSheetSet(palette.Current, null, CadPublishTo.Pdf, null);

            Assert.Equal(1, askedCount);
            Assert.True(sessionAllowed);
            Assert.True(exitAllowed);
            Assert.False(model.HasDocument);
        }

        [Fact]
        public void CloseDocument_AsksForDrawingBeingPublished_AndClosesUnrelatedDrawingWithoutAsking()
        {
            MainViewModel model = Opened(out string publishedPath);
            string otherPath = _folder.Write("other.dxf", TestFiles.Room(out _, out _));
            Assert.True(model.Open(otherPath));
            CadDocument otherDoc = model.Document;

            // Make the published drawing current so CadSheetSetPublish uses it live.
            Assert.True(model.Open(publishedPath));
            CadDocument publishedDoc = model.Document;
            SheetSetManagerViewModel palette = TowerPalette(model, publishedPath);

            var questions = new List<CadPublishInProgress>();
            bool closedOther = false;
            bool keptPublished = true;
            bool closedPublishedAfterCancel = false;
            bool canceled = false;

            model.AskPublishInProgress = info =>
            {
                questions.Add(info);
                return questions.Count == 1 ? CadPublishExitChoice.KeepOpen : CadPublishExitChoice.CancelPublish;
            };
            model.RunSheetSetPublish = (list, printers) =>
            {
                using (model.TrackPublishJob(() => canceled = true, () => { }))
                {
                    // Closing an unrelated drawing does not touch the publish.
                    closedOther = model.CloseDocument(otherDoc);

                    // First attempt to close the published drawing chooses KeepOpen.
                    keptPublished = model.CloseDocument(publishedDoc);

                    // Second attempt chooses CancelPublish.
                    closedPublishedAfterCancel = model.CloseDocument(publishedDoc);
                }

                return new CadPublishResult();
            };

            model.PublishSheetSet(palette.Current, null, CadPublishTo.Pdf, null);

            Assert.True(closedOther);
            Assert.False(keptPublished);
            Assert.True(closedPublishedAfterCancel);
            Assert.True(canceled);
            Assert.Equal(2, questions.Count);
            Assert.All(questions, q => Assert.False(q.ClosingApp));
            Assert.All(questions, q => Assert.Equal("a101.dwg", q.DrawingTitle));
            Assert.False(model.HasDocument);
        }

        [Fact]
        public void CloseAllDocuments_WhilePublishing_AsksOnceAndClosesNoneOnKeepOpen()
        {
            MainViewModel model = Opened(out string publishedPath);
            string otherPath = _folder.Write("other.dxf", TestFiles.Room(out _, out _));
            Assert.True(model.Open(otherPath));
            Assert.True(model.Open(publishedPath));
            SheetSetManagerViewModel palette = TowerPalette(model, publishedPath);

            int asked = 0;
            bool closedAll = true;
            int openAfter = 0;

            model.AskPublishInProgress = info =>
            {
                asked++;
                return CadPublishExitChoice.KeepOpen;
            };
            model.RunSheetSetPublish = (list, printers) =>
            {
                closedAll = model.CloseAllDocuments();
                openAfter = model.OpenDocuments.Count;
                return new CadPublishResult();
            };

            model.PublishSheetSet(palette.Current, null, CadPublishTo.Pdf, null);

            Assert.Equal(1, asked);
            Assert.False(closedAll);
            Assert.Equal(2, openAfter);
        }

        [Fact]
        public void ConfirmExit_WithNoPublishRunning_DoesNotAskPublishQuestion()
        {
            MainViewModel model = Opened(out _);
            bool asked = false;
            model.AskPublishInProgress = info =>
            {
                asked = true;
                return CadPublishExitChoice.KeepOpen;
            };

            Assert.True(model.ConfirmExit());
            Assert.False(asked);
            Assert.False(model.HasDocument);
        }

        [Fact]
        public void ForPublishInProgress_BuildsThreeButtonDialogWithoutShowingIt()
        {
            string[] labels = null;
            bool waitIsDefault = false;
            bool keepOpenIsCancel = false;
            Exception failure = null;

            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    var info = new CadPublishInProgress("Example Tower", @"D:\Issued\Example Tower.pdf", true);
                    CadQuestionWindow dialog = CadQuestionWindow.ForPublishInProgress(info);

                    try
                    {
                        Button[] buttons = dialog.Buttons.Children.OfType<Button>().ToArray();
                        labels = buttons.Select(b => (string)b.Content).ToArray();
                        waitIsDefault = buttons[0].IsDefault;
                        keepOpenIsCancel = buttons[2].IsCancel;
                    }
                    finally
                    {
                        dialog.Close();
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            Assert.Null(failure);
            Assert.Equal(new[] { "Wait", "Cancel publish", "Keep open" }, labels);
            Assert.True(waitIsDefault);
            Assert.True(keepOpenIsCancel);
        }

        [Fact]
        public void TheQuestionAboutAPublishAtExit_CountsAsAModalDialogToTheRemoteChannel_WhoeverAsksIt()
        {
            MainViewModel model = Opened(out string drawingPath);
            SheetSetManagerViewModel palette = TowerPalette(model, drawingPath);
            var modalWhileAsked = new List<bool>();
            bool modalBefore = true;
            bool modalAfter = true;

            model.AskPublishInProgress = info =>
            {
                modalWhileAsked.Add(model.IsModalDialogUp);
                return CadPublishExitChoice.KeepOpen;
            };
            model.RunSheetSetPublish = (list, printers) =>
            {
                using (model.TrackPublishJob(() => { }, () => { }))
                {
                    modalBefore = model.IsModalDialogUp;
                    model.ConfirmExit();
                    model.AskSaveBeforeExit();
                    model.CanExitForUpdate();
                    modalAfter = model.IsModalDialogUp;
                }

                return new CadPublishResult();
            };

            model.PublishSheetSet(palette.Current, null, CadPublishTo.Pdf, null);

            Assert.False(modalBefore);
            Assert.NotEmpty(modalWhileAsked);
            Assert.All(modalWhileAsked, modal => Assert.True(modal));
            Assert.False(modalAfter);
        }
    }
}
