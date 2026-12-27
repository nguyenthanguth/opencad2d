using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// CAD standards in the window: STANDARDS' and CHECKSTANDARDS' dialogs and their settings through their view models, the
    /// status bar icon, the balloon and the alert of a violation; no window is shown.
    /// </summary>
    public sealed class CadStandardsViewModelTests
    {
        private static string Standards(TestFolder folder)
        {
            var database = new DxfDatabase("AC1027");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL", ColorIndex = 7 });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "DOOR", ColorIndex = 3 });
            string dxf = folder.Write("office.dxf", database);
            string dws = Path.Combine(folder.FullPath, "office.dws");
            CadDrawingFile.Save(CadDrawingFile.Open(dxf), dws);
            return dws;
        }

        private static MainViewModel Plan(TestFolder folder, out CadDocument document, bool associated = true)
        {
            string standard = Standards(folder);
            var database = new DxfDatabase("AC1027");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL", ColorIndex = 30 });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Walls", ColorIndex = 30 });
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "Walls" }
            );
            string path = folder.Write("plan.dxf", database);

            if (associated)
            {
                CadDocument made = CadDocument.From(CadDrawingFile.Open(path), path);
                Assert.True(CadDwsCheck.SetFiles(made, new[] { standard }).Succeeded);
                CadDrawingFile.Save(made.Database, path);
            }

            var model = new MainViewModel();
            Assert.True(model.Open(path));
            document = model.Document;
            return model;
        }

        [Fact]
        public void Standards_ShowsTheFiles_AddsMovesAndRemovesThem_AndOkGivesThemToTheDrawing()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Plan(folder, out CadDocument document, associated: false);
                string office = Path.Combine(folder.FullPath, "office.dws");
                string other = Path.Combine(folder.FullPath, "other.dws");
                File.Copy(office, other);
                ConfigureStandardsViewModel dialog = null;
                model.ShowConfigureStandards = shown =>
                {
                    dialog = shown;
                    Assert.Empty(shown.Files);
                    Assert.False(shown.CanCheck);
                    Assert.False(shown.RemoveCommand.CanExecute(null));
                    shown.PickFiles = () => new[] { office, other };
                    shown.AddCommand.Execute(null);
                    Assert.Equal(new[] { "office", "other" }, shown.Files.Select(f => f.Title));
                    Assert.Equal(0, shown.Selected);
                    Assert.Equal("office.dws", shown.FileTitle);
                    Assert.Contains(shown.FileFacts, f => f.Label == "Holds" && f.Value.StartsWith("3 layers"));
                    Assert.False(shown.UpCommand.CanExecute(null));
                    shown.DownCommand.Execute(null);
                    Assert.Equal(new[] { "other", "office" }, shown.Files.Select(f => f.Title));
                    Assert.Equal(1, shown.Selected);
                    shown.Selected = 0;
                    shown.RemoveCommand.Execute(null);
                    Assert.Equal(new[] { "office" }, shown.Files.Select(f => f.Title));
                    shown.Plugins[0].IsOn = false;
                    shown.OkCommand.Execute(null);
                    return true;
                };

                model.Execute("STANDARDS");

                Assert.NotNull(dialog);
                Assert.Equal(new[] { office }, CadDwsCheck.Files(document).Select(f => f.Path));
                Assert.True(model.HasStandardsIcon);
                Assert.True(document.Undo());
                Assert.Empty(CadDwsCheck.Files(document));
                Assert.False(model.HasStandardsIcon);
            }
        }

        [Fact]
        public void CheckStandards_ShowsAProblemAtATime_TicksTheRecommendedFix_AndCountsAtTheEnd()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Plan(folder, out CadDocument document);
                model.ShowCheckStandards = shown =>
                {
                    Assert.Equal("Layer 'WALL'", shown.ProblemTitle);
                    Assert.Equal("Properties are non-standard. Problem 1 of 2.", shown.ProblemText);
                    Assert.Equal("Layer", shown.KindHeading);
                    Assert.Equal(new[] { "0", "WALL", "DOOR" }, shown.Replacements.Select(r => r.Name));
                    Assert.Equal("WALL", shown.Chosen.Name);
                    Assert.True(shown.Chosen.IsRecommended);
                    Assert.Contains(shown.Preview, d =>
                        d.Property == "Color" && d.Current == "30" && d.Standard == "white"
                    );
                    Assert.True(shown.FixCommand.CanExecute(null));
                    shown.FixCommand.Execute(null);

                    // Walls is in no file: nothing is chosen, and Fix is off until something is.
                    Assert.Equal("Layer 'Walls'", shown.ProblemTitle);
                    Assert.Null(shown.Chosen);
                    Assert.Empty(shown.Preview);
                    Assert.False(shown.FixCommand.CanExecute(null));
                    shown.Chosen = shown.Replacements[2];
                    Assert.Contains(shown.Preview, d => d.Property == "Name" && d.Standard == "DOOR");
                    shown.Ignore = true;
                    shown.NextCommand.Execute(null);
                    Assert.True(shown.IsComplete);
                    Assert.Equal("The check of plan.dxf is complete.", shown.CompleteTitle);
                    Assert.Equal(
                        "1 standards file, 5 plug-ins. The changes are one step of Undo.",
                        shown.CompleteDetail
                    );
                    Assert.Equal(
                        new[]
                        {
                            "Problems found 2 ",
                            "Fixed automatically 0 ",
                            "Fixed by hand 1 WALL",
                            "Ignored in this check 1 Walls",
                            "Left as they are 0 ",
                        },
                        shown.Totals.Select(t => t.Label + " " + t.Count + " " + t.Names)
                    );
                    return true;
                };

                model.Execute("CHECKSTANDARDS");

                Assert.Equal(7, document.Database.LayerTable["WALL"].ColorIndex);
                Assert.True(document.Undo());
                Assert.Equal(30, document.Database.LayerTable["WALL"].ColorIndex);
            }
        }

        [Fact]
        public void TheSettings_AreTakenByTheCheck_AutomaticFixAndShowIgnored()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Plan(folder, out CadDocument document);
                var settings = new GlobalSettings { StandardsAutoFix = true };
                var request = new CadCheckStandardsRequest(document);
                var dialog = new CheckStandardsViewModel(request, settings);

                Assert.Equal("Layer 'Walls'", dialog.ProblemTitle);
                Assert.Equal(7, document.Database.LayerTable["WALL"].ColorIndex);

                var chosen = new StandardsSettingsViewModel(settings, new[] { @"D:\s\office.dws" });
                Assert.True(chosen.IsIcon);
                Assert.Equal(new[] { "None", "office.dws" }, chosen.Files);
                Assert.Equal("None", chosen.Preferred);
                chosen.IsAlert = true;
                chosen.ShowIgnored = true;
                chosen.Preferred = "office.dws";
                chosen.Save(settings);
                Assert.Equal(1, settings.StandardsNotification);
                Assert.True(settings.StandardsShowIgnored);
                Assert.Equal("office.dws", settings.StandardsPreferredFile);
                Assert.NotNull(model);
            }
        }

        [Fact]
        public void ALayerMadeAgainstTheStandard_BringsTheBalloon_AndTheIconsMark()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Plan(folder, out CadDocument document);
                Assert.True(model.HasStandardsIcon);
                Assert.False(model.IsStandardsViolated);
                Assert.False(model.HasStandardsNotice);

                model.Execute("-LAYER");
                model.Execute("New");
                model.Execute("Roof");
                model.Execute("");

                Assert.True(model.IsStandardsViolated);
                Assert.Equal("Standards Violation", model.StandardsNotice.Title);
                Assert.Equal("Layer Roof is not in the standards files of this drawing.", model.StandardsNotice.Detail);
                model.StandardsNotice.CloseCommand.Execute(null);
                Assert.False(model.HasStandardsNotice);

                model.ShowCheckStandards = shown => true;
                model.StandardsIconCommand.Execute(null);
                Assert.False(model.IsStandardsViolated);

                model.StandardsNotificationsEnabled = false;
                Assert.False(model.HasStandardsIcon);
                Assert.True(document.Database.LayerTable.Has("Roof"));
            }
        }

        [Fact]
        public void WithTheAlert_TheViolationIsAskedOnceTheCommandHasEnded_AndFixOpensAtIt()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Plan(folder, out CadDocument document);
                var alerts = new List<string>();
                string at = null;
                var due = new Queue<Action>();
                model.StandardsPost = due.Enqueue;
                model.ShowStandardsAlert = alert =>
                {
                    Assert.False(model.Session.IsRunning);
                    alerts.Add(alert.Headline);
                    return true;
                };
                model.ShowCheckStandards = shown =>
                {
                    at = shown.ProblemTitle;
                    return true;
                };
                model.Execute("STANDARDSVIOLATION");
                model.Execute("1");
                Assert.False(model.HasStandardsIcon);

                model.Execute("-LAYER");
                model.Execute("New");
                model.Execute("Roof");
                Assert.Empty(alerts);
                model.Execute("");
                // The window shows it once the command line has taken the Enter that ended the command.
                due.Dequeue()();

                Assert.Equal(new[] { "Layer Roof is not in the standards files of this drawing." }, alerts);
                Assert.Equal("Layer 'Roof'", at);
            }
        }

        [Fact]
        public void TheAlertsDoNotShowAgain_TurnsTheNotificationOff()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Plan(folder, out CadDocument document);
                model.StandardsPost = action => action();
                int asked = 0;
                model.ShowStandardsAlert = alert =>
                {
                    asked++;
                    alert.DontShowAgain = true;
                    return false;
                };
                model.Execute("STANDARDSVIOLATION");
                model.Execute("1");

                foreach (string name in new[] { "Roof", "Floor" })
                {
                    model.Execute("-LAYER");
                    model.Execute("New");
                    model.Execute(name);
                    model.Execute("");
                }

                Assert.Equal(1, asked);
                Assert.False(model.StandardsNotificationsEnabled);
                Assert.True(document.Database.LayerTable.Has("Floor"));
            }
        }

        [Fact]
        public void TheAlert_IsNotShownForWhatARoutineOrAProgramDoes()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Plan(folder, out CadDocument document);
                var due = new Queue<Action>();
                model.StandardsPost = due.Enqueue;
                model.ShowStandardsAlert = alert => throw new InvalidOperationException("An alert stops a program.");
                model.ConfirmAssociateStandards = () =>
                    throw new InvalidOperationException("An alert stops a program.");
                model.Execute("STANDARDSVIOLATION");
                model.Execute("1");

                model.Execute("(command \"_.-LAYER\" \"_New\" \"Roof\" \"\")");
                model.Session.FeedForProgram(() =>
                {
                    model.Execute("-LAYER");
                    model.Execute("New");
                    model.Execute("Floor");
                    model.Execute("");
                    return true;
                });

                Assert.True(document.Database.LayerTable.Has("Roof"));
                Assert.True(document.Database.LayerTable.Has("Floor"));
                Assert.Empty(due);
                Assert.True(model.IsStandardsViolated);
            }
        }

        [Fact]
        public void StandardsAndCheckStandards_Cancelled_LeaveTheDrawingAsItWas()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Plan(folder, out CadDocument document);
                model.ShowConfigureStandards = shown =>
                {
                    shown.UpCommand.Execute(null);
                    shown.RemoveCommand.Execute(null);
                    shown.CancelCommand.Execute(null);
                    return true;
                };
                model.ShowCheckStandards = shown => true;
                bool modified = document.IsModified;

                model.Execute("STANDARDS");
                model.Execute("CHECKSTANDARDS");

                // Each command is a step of Undo of no edits, as AutoCAD 2021 has it, and none leaves the drawing changed.
                Assert.Equal(modified, document.IsModified);
                Assert.Single(CadDwsCheck.Files(document));
                Assert.Equal(30, document.Database.LayerTable["WALL"].ColorIndex);
            }
        }

        [Fact]
        public void AStandardsFile_OpensAsADrawing()
        {
            using (var folder = new TestFolder())
            {
                string office = Standards(folder);
                var model = new MainViewModel();

                Assert.True(model.Open(office));
                Assert.True(model.Document.Database.LayerTable.Has("WALL"));
                Assert.Equal(office, model.Document.FileName);
            }
        }

        [Fact]
        public void CheckStandards_WithNoFile_OffersToAssociateOne()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Plan(folder, out CadDocument document, associated: false);
                string office = Path.Combine(folder.FullPath, "office.dws");
                string at = null;
                model.ConfirmAssociateStandards = () => true;
                model.ShowConfigureStandards = shown =>
                {
                    shown.PickFiles = () => new[] { office };
                    shown.AddCommand.Execute(null);
                    shown.OkCommand.Execute(null);
                    return true;
                };
                model.ShowCheckStandards = shown =>
                {
                    at = shown.ProblemTitle;
                    return true;
                };

                model.Execute("CHECKSTANDARDS");

                Assert.Equal("Layer 'WALL'", at);
                Assert.Single(CadDwsCheck.Files(document));
                Assert.False(model.Session.IsRunning);
            }
        }
    }
}
