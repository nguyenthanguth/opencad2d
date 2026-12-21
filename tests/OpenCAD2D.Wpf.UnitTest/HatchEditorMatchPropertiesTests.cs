using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Match Properties of the Hatch Editor tab: the hatch picked is the source, and its pattern or gradient (its origin too for
    /// Use Source Hatch Origin) goes onto the hatches being edited, as the Inherit Properties of AutoCAD 2021's Hatch Editor does;
    /// it is -HATCHEDIT's own step, not MATCHPROP, which would make the edited hatch the source.
    /// </summary>
    public sealed class HatchEditorMatchPropertiesTests
    {
        /// <summary>Three plates 100 by 60 200 apart, the third bare: the first hatched ANSI31 laid from 3,4, the second ANSI37 at scale 2 and 45 degrees laid from 10,5.</summary>
        private static MainViewModel Plates(out DxfHatch first, out DxfHatch second)
        {
            var database = new DxfDatabase("AC1027");

            foreach (double x in new[] { 0.0, 200.0, 400.0 })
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
            model.OpenDocument(CadDocument.From(database, "match.dxf"));
            CadHatchSettings[] made =
            {
                new CadHatchSettings
                {
                    PatternName = "ANSI31",
                    OriginX = 3.0,
                    OriginY = 4.0,
                },
                new CadHatchSettings
                {
                    PatternName = "ANSI37",
                    Scale = 2.0,
                    Angle = 45.0,
                    OriginX = 10.0,
                    OriginY = 5.0,
                },
            };

            for (int n = 0; n < made.Length; n++)
            {
                model.Document.HatchSettings = made[n];
                model.Execute("HATCH");
                model.Execute((200 * n + 5).ToString(System.Globalization.CultureInfo.InvariantCulture) + ",5");
                model.Execute(string.Empty);
            }

            List<DxfHatch> hatches = model.Document.ModelSpace.Block.OfType<DxfHatch>().ToList();
            first = hatches.Single(h => h.PatternName == "ANSI31");
            second = hatches.Single(h => h.PatternName == "ANSI37");
            return model;
        }

        private static HatchTabViewModel Select(MainViewModel model, params DxfHatch[] hatches)
        {
            model.Document.Selection.Set(hatches.Select(h => h.Handle).ToList());
            HatchTabViewModel tab = model.HatchTab;
            Assert.NotNull(tab);
            Assert.True(tab.IsEditor);
            return tab;
        }

        [Theory]
        [InlineData("Current", 3.0, 4.0)]
        [InlineData("Source", 10.0, 5.0)]
        public void MatchProperties_PicksASourceHatch_AndLaysItsPatternOnTheHatchEdited(
            string how,
            double originX,
            double originY
        )
        {
            MainViewModel model = Plates(out DxfHatch edited, out DxfHatch source);
            HatchTabViewModel tab = Select(model, edited);

            tab.MatchPropertiesCommand.Execute(how);

            Assert.True(model.Session.IsRunning);
            Assert.Equal("Select hatch object:", model.Prompt);
            Assert.DoesNotContain(model.History, l => l.Contains("MATCHPROP"));
            Assert.True(model.Session.FeedSelection(new[] { source.Handle }));

            Assert.False(model.Session.IsRunning);
            var after = (DxfHatch)model.Document.FindEntity(edited.Handle);
            Assert.Equal("ANSI37", after.PatternName);
            Assert.Equal(2.0, after.PatternScale, 9);
            Assert.Equal(45.0, after.PatternAngle * 180.0 / Math.PI, 9);
            Assert.Equal(originX, after.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(originY, after.GetPatternDefinitionAt(0).BaseY, 9);

            // The source is untouched, and the tab stays on the hatch edited.
            var kept = (DxfHatch)model.Document.FindEntity(source.Handle);
            Assert.Equal("ANSI37", kept.PatternName);
            Assert.True(model.HatchEditorTab.IsTabVisible);
            Assert.Equal(new[] { edited.Handle }, model.HatchTab.Handles.ToArray());
        }

        [Fact]
        public void MatchProperties_WithTwoHatchesEdited_LaysTheSourceOnBoth_InOneUndoStep()
        {
            MainViewModel model = Plates(out DxfHatch first, out DxfHatch second);
            model.Document.HatchSettings = new CadHatchSettings
            {
                Type = CadHatchType.Gradient,
                GradientName = "GR_CYLIN",
                GradientAngle = 30.0,
            };
            model.Execute("HATCH");
            model.Execute("405,5");
            model.Execute(string.Empty);
            DxfHatch gradient = model.Document.ModelSpace.Block.OfType<DxfHatch>().Single(h => h.IsGradient);
            HatchTabViewModel tab = Select(model, first, second);
            string before = model.Document.NextUndo.Name;

            tab.MatchPropertiesCommand.Execute("Current");
            Assert.Equal("Select hatch object:", model.Prompt);
            Assert.True(model.Session.FeedSelection(new[] { gradient.Handle }));

            Assert.True(model.Document.FindEntity(first.Handle) is DxfHatch { IsGradient: true });
            Assert.True(model.Document.FindEntity(second.Handle) is DxfHatch { IsGradient: true });
            Assert.NotEqual(before, model.Document.NextUndo.Name);

            model.Document.Undo();

            Assert.Equal(before, model.Document.NextUndo.Name);
            Assert.True(model.Document.FindEntity(first.Handle) is DxfHatch { IsGradient: false });
            Assert.True(model.Document.FindEntity(second.Handle) is DxfHatch { IsGradient: false });
        }

        [Fact]
        public void Escape_AtTheSourcePrompt_LeavesTheHatchEditedAsItWas_AndTheTabStays()
        {
            MainViewModel model = Plates(out DxfHatch edited, out _);
            HatchTabViewModel tab = Select(model, edited);

            tab.MatchPropertiesCommand.Execute("Source");
            Assert.Equal("Select hatch object:", model.Prompt);
            model.Session.Escape();

            Assert.False(model.Session.IsRunning);
            var after = (DxfHatch)model.Document.FindEntity(edited.Handle);
            Assert.Equal("ANSI31", after.PatternName);
            Assert.Equal(3.0, after.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.True(model.HatchEditorTab.IsTabVisible);
        }
    }
}
