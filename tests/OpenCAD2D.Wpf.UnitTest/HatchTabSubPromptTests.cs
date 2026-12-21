using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The buttons of the Hatch Creation tab while HATCH is at one of its own prompts (Select objects, remove Boundaries): Pick
    /// Points, Remove and Close leave that prompt first, so that each acts at the point prompt as it does at the start and none
    /// is fed to a selection; and Match Properties is HATCH's own Inherit Properties, which keeps HATCH going, not MATCHPROP.
    /// </summary>
    public sealed class HatchTabSubPromptTests
    {
        private const string PointPrompt = "Pick internal point";

        private static MainViewModel Plates(double angle = 0.0, double originX = 0.0, double originY = 0.0)
        {
            var database = new DxfDatabase("AC1027");

            foreach (double x in new[] { 0.0, 200.0 })
            {
                GeoPoint3[] corners =
                {
                    new GeoPoint3(x, 0, 0),
                    new GeoPoint3(x + 100, 0, 0),
                    new GeoPoint3(x + 100, 60, 0),
                    new GeoPoint3(x, 60, 0),
                };

                for (int i = 0; i < 4; i++)
                {
                    database.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
                }
            }

            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(database, "plates.dxf"));
            model.Document.HatchSettings.Angle = angle;
            model.Document.HatchSettings.OriginX = originX;
            model.Document.HatchSettings.OriginY = originY;
            return model;
        }

        private static void AssertAtThePointPrompt(MainViewModel model) =>
            Assert.StartsWith(PointPrompt, model.Prompt, StringComparison.Ordinal);

        [Fact]
        public void PickPoints_AfterSelect_LeavesTheSelectionPrompt_ForThePointPrompt()
        {
            MainViewModel model = Plates();
            model.Execute("HATCH");
            HatchTabViewModel tab = model.HatchTab;

            tab.SelectCommand.Execute(null);
            Assert.Equal("Select objects:", model.Prompt);
            tab.PickPointsCommand.Execute(null);

            AssertAtThePointPrompt(model);
            Assert.True(model.Session.IsRunning);
            model.Execute("5,5");
            tab.CloseCommand.Execute(null);
            Assert.Single(model.Document.ModelSpace.Block.OfType<DxfHatch>());
        }

        [Fact]
        public void Remove_AfterSelect_AsksHatchsRemoveBoundariesPrompt_AndFeedsNoBToTheSelection()
        {
            MainViewModel model = Plates();
            model.Execute("HATCH");
            HatchTabViewModel tab = model.HatchTab;
            model.Execute("5,5");
            model.Execute("205,5");

            tab.SelectCommand.Execute(null);
            Assert.Equal("Select objects:", model.Prompt);
            tab.RemoveCommand.Execute(null);

            Assert.Equal("Select objects or [Add boundaries]:", model.Prompt);
            Assert.DoesNotContain(model.History, l => l.Contains("Invalid"));
        }

        [Fact]
        public void Close_AfterSelect_MakesTheHatchOfTheAreasPicked_AndEndsHatch()
        {
            MainViewModel model = Plates();
            model.Execute("HATCH");
            HatchTabViewModel tab = model.HatchTab;
            model.Execute("5,5");

            tab.SelectCommand.Execute(null);
            Assert.Equal("Select objects:", model.Prompt);
            tab.CloseCommand.Execute(null);

            Assert.False(model.Session.IsRunning);
            Assert.Single(model.Document.ModelSpace.Block.OfType<DxfHatch>());
            Assert.False(model.HatchCreationTab.IsTabVisible);
        }

        [Fact]
        public void MatchProperties_OfTheCreationTab_IsHatchsInheritStep_AndKeepsHatchRunning()
        {
            MainViewModel model = Plates(angle: 45.0);
            model.Execute("HATCH");
            model.Execute("5,5");
            model.Execute(string.Empty);
            DxfHatch source = model.Document.ModelSpace.Block.OfType<DxfHatch>().Single();
            model.Document.HatchSettings.Angle = 0.0;

            model.Execute("HATCH");
            HatchTabViewModel tab = model.HatchTab;
            tab.SelectCommand.Execute(null);
            tab.MatchPropertiesCommand.Execute("Current");

            Assert.Equal("Select hatch object:", model.Prompt);
            Assert.True(model.Session.FeedSelection(new[] { source.Handle }));
            AssertAtThePointPrompt(model);
            Assert.True(model.Session.IsRunning);
            Assert.DoesNotContain(model.History, l => l.Contains("MATCHPROP"));
            model.Execute("205,5");
            tab.CloseCommand.Execute(null);

            DxfHatch made = model.Document.ModelSpace.Block.OfType<DxfHatch>().Single(h => h != source);
            Assert.Equal(45.0, made.PatternAngle * 180.0 / Math.PI, 9);
        }

        [Fact]
        public void TheTwoMatchPropertiesItems_UseTheCurrentOrigin_OrTheOriginOfTheSourceHatch()
        {
            foreach (string how in new[] { "Current", "Source" })
            {
                MainViewModel model = Plates(originX: 10.0, originY: 5.0);
                model.Execute("HATCH");
                model.Execute("5,5");
                model.Execute(string.Empty);
                DxfHatch source = model.Document.ModelSpace.Block.OfType<DxfHatch>().Single();
                model.Document.HatchSettings.OriginX = 0.0;
                model.Document.HatchSettings.OriginY = 0.0;

                model.Execute("HATCH");
                HatchTabViewModel tab = model.HatchTab;
                tab.MatchPropertiesCommand.Execute(how);
                Assert.True(model.Session.FeedSelection(new[] { source.Handle }));
                model.Execute("205,5");
                tab.CloseCommand.Execute(null);

                DxfHatch made = model.Document.ModelSpace.Block.OfType<DxfHatch>().Single(h => h != source);
                Assert.Equal(how == "Source" ? 10.0 : 0.0, made.GetPatternDefinitionAt(0).BaseX, 9);
            }
        }

        [Fact]
        public void WhileTheSecondCornerOfAWindowIsAsked_NoButtonActs_AndHatchIsLeftAskingWithItsAreas()
        {
            MainViewModel model = Plates();
            model.Execute("HATCH");
            HatchTabViewModel tab = model.HatchTab;
            model.Execute("5,5");

            tab.SelectCommand.Execute(null);
            model.Execute("500,500");
            string asked = model.Prompt;
            Assert.StartsWith("Specify opposite corner", asked, StringComparison.Ordinal);

            // None of them feeds its answer ("S", "B", Enter) to the corner, nor ends HATCH.
            tab.PickPointsCommand.Execute(null);
            tab.SelectCommand.Execute(null);
            tab.RemoveCommand.Execute(null);
            tab.CloseCommand.Execute(null);

            Assert.True(model.Session.IsRunning);
            Assert.Equal(asked, model.Prompt);
            Assert.Empty(model.Document.ModelSpace.Block.OfType<DxfHatch>());
            Assert.DoesNotContain(model.History, l => l.Contains("Invalid"));
        }

        [Fact]
        public void Close_WhileThePointOfTheOriginIsAsked_LeavesTheOrigin_AndMakesTheHatchOfTheAreasPicked()
        {
            MainViewModel model = Plates();
            model.Execute("HATCH");
            HatchTabViewModel tab = model.HatchTab;
            model.Execute("5,5");
            tab.SetOriginCommand.Execute(null);
            Assert.Equal("Select point:", model.Prompt);

            tab.CloseCommand.Execute(null);

            Assert.False(model.Session.IsRunning);
            Assert.Single(model.Document.ModelSpace.Block.OfType<DxfHatch>());
        }
    }
}
