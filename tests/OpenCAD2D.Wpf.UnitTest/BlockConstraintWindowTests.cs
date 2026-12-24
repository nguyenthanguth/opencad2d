using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>Parameter Constraint of the Block Editor tab and the palettes, and New Parameter of BTABLE, with no window shown.</summary>
    public class BlockConstraintWindowTests
    {
        private static readonly string[] Kinds =
        {
            "Linear",
            "Horizontal",
            "Vertical",
            "Aligned",
            "Angular",
            "Radial",
            "Diameter",
            "Convert",
        };

        private static MainViewModel Edit()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord
            {
                Name = "PLATE",
                Origin = new GeoPoint3(0, 0, 0),
                Units = DxfUnits.Millimeters,
            };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(database, "plate.dxf"));
            model.Execute("-BEDIT");
            model.Execute("PLATE");
            return model;
        }

        private static BlockEditorRibbonViewModel Ribbon(MainViewModel model) =>
            (BlockEditorRibbonViewModel)model.BlockEditorTab.TabContent;

        private static void OnSta(Action act)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    act();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(60)));

            if (failure != null)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        [Fact]
        public void TheParameterConstraintMenu_HasTheSevenKindsAndConvert_AndAnItemStartsBcparameter()
        {
            MainViewModel model = Edit();

            var items = Ribbon(model).ConstraintItems;

            Assert.Equal(Kinds, items.Select(i => i.Header).ToArray());
            items.Single(i => i.Header == "Radial").Command.Execute(null);
            Assert.True(model.IsCommandRunning);
            Assert.StartsWith("Select arc or circle", model.Prompt);
        }

        [Fact]
        public void TheAuthoringPalettes_HaveATabOfConstraintParameters()
        {
            MainViewModel model = Edit();
            AuthoringPaletteViewModel palette = null;
            model.ShowAuthoringPalette = shown => palette = shown;
            Ribbon(model).AuthoringPalettesCommand.Execute(null);

            Assert.Equal(Kinds, palette.Constraints.Select(c => c.Name).ToArray());
            palette.Constraints.Single(c => c.Name == "Linear").Command.Execute(null);
            Assert.StartsWith("Specify first constraint point", model.Prompt);
        }

        [Fact]
        public void NewParameter_SaysARefusalInItsWindow_AndAddsTheColumn()
        {
            MainViewModel model = Edit();

            OnSta(() =>
            {
                Exception failure = new InvalidOperationException("The table was not shown.");
                model.ShowBlockTable = dialog =>
                {
                    failure = Record.Exception(() =>
                    {
                        var window = new NewParameterWindow(dialog);
                        window.Give("2nd", "1", "Distance", true);
                        Assert.False(window.Ok());
                        Assert.Equal(
                            "Only alphanumeric names, starting with alpha characters, are allowed.",
                            window.Refusal
                        );

                        window.Give("Size", "M12", "String", true);
                        Assert.True(window.Ok());
                        Assert.Equal("Size", Assert.Single(dialog.Columns).Name);
                        Assert.Equal(string.Empty, dialog.Status);

                        window.Give("Slope", "30", "Angle", false);
                        Assert.True(window.Ok());
                        Assert.Single(dialog.Columns);
                        Assert.Equal("Slope is made. A table takes no column of an angle yet.", dialog.Status);
                    });
                };
                model.Execute("BTABLE");
                model.Execute("0,-40");
                model.Execute(string.Empty);

                if (failure != null)
                {
                    ExceptionDispatchInfo.Capture(failure).Throw();
                }
            });
        }
    }
}
