using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// WPF parity tests for audit47 object snap fixes (rows 4, 17, 21).
    /// </summary>
    public sealed class Audit47ObjectSnapWpfTests
    {
        private static MainViewModel Open()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(db, "snap47.dxf"));
            model.Toggles.Single(t => t.Name == "SNAP").IsOn = false;
            return model;
        }

        [Fact]
        public void Row04_MinusOsnap_OffAndEmptyEnter_SetOsmodeZero()
        {
            MainViewModel model = Open();
            model.SnapModes = CadSnapModes.Endpoint | CadSnapModes.Midpoint | CadSnapModes.Intersection;

            model.Execute("-OSNAP");
            model.Execute("OFF");
            Assert.False(model.IsCommandRunning);
            Assert.Equal(CadSnapModes.None, model.SnapModes);

            model.SnapModes = CadSnapModes.Endpoint | CadSnapModes.Midpoint;
            model.Execute("-OSNAP");
            model.Execute(string.Empty);
            Assert.False(model.IsCommandRunning);
            Assert.Equal(CadSnapModes.None, model.SnapModes);
        }

        [Fact]
        public void Row17_Autosnap_AcceptsShortRangeAndPreservesUpperBits()
        {
            MainViewModel model = Open();

            foreach (int value in new[] { -32768, -1, 0, 63, 64, 127, 32767 })
            {
                model.Execute("(setvar \"AUTOSNAP\" " + value + ")");
                Assert.Equal(value.ToString(), model.Session.Registry.FindVariable("AUTOSNAP").GetValue(model.Session));
            }

            model.Execute("AUTOSNAP");
            model.Execute("-32769");
            Assert.Equal("Requires an integer between -32768 and 32767.", model.History.Last());
            model.Execute("32768");
            Assert.Equal("Requires an integer between -32768 and 32767.", model.History.Last());
            model.Escape();
        }

        [Fact]
        public void Row21_NonOverride_PrintsNoOfSuffix()
        {
            MainViewModel model = Open();
            model.StartCommand("ID");

            model.Execute("_NON");

            Assert.Equal("Specify point: _non", model.History.Last());
        }
    }
}
