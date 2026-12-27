using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// LAYUNISO puts every layer back as it was on, frozen and locked before the last LAYISO, as AutoCAD 2021 does
    /// (accoreconsole, 2026-12-27), whatever was done to them since.
    /// </summary>
    public class LayerUnisolateTests
    {
        private static (CadCommandSession, string, string) Drawing()
        {
            CadCommandSession s = Session(Blank());
            Run(s, "-LAYER", "M", "A", "M", "B", "M", "C", "M", "D", "S", "0", Enter);
            Run(s, "CLAYER", "A");
            Run(s, "LINE", P(0, 0), P(10, 0), Enter);
            Run(s, "CLAYER", "B");
            Run(s, "LINE", P(0, 5), P(10, 5), Enter);
            Run(s, "CLAYER", "0");
            Run(s, "-LAYER", "OFf", "D", Enter);
            Run(s, "-LAYER", "LOck", "C", Enter);
            string a = All<DxfLine>(s.Document.ModelSpace).First(l => l.Layer == "A").Handle;
            string b = All<DxfLine>(s.Document.ModelSpace).First(l => l.Layer == "B").Handle;
            return (s, a, b);
        }

        private static string Layers(CadCommandSession s) =>
            s.Document.Database.Clayer
            + " "
            + string.Join(
                " ",
                s.Document.Database.LayerTable.Where(l => l.Name != "0" && l.Name != "Defpoints")
                    .OrderBy(l => l.Name, System.StringComparer.Ordinal)
                    .Select(l =>
                        l.Name + (l.IsFrozen ? " frozen" : "") + (l.IsLocked ? " locked" : "") + (l.IsOff ? " off" : "")
                    )
            );

        [Fact]
        public void What_was_done_to_the_layers_after_LAYISO_is_undone_by_LAYUNISO()
        {
            var (s, a, _) = Drawing();
            Run(s, "LAYISO", "S", "O", "O", new[] { a }, Enter);
            Run(s, "-LAYER", "F", "B", "ON", "C", "U", "C", "LO", "D", Enter);
            Run(s, "-LAYER", "LO", "A", Enter);

            Run(s, "LAYUNISO");

            Assert.Equal("0 A B C locked D off", Layers(s));
            Run(s, "U");
            Assert.Equal("A A locked B frozen off C D locked off", Layers(s));
        }

        [Fact]
        public void A_second_LAYISO_is_the_one_LAYUNISO_undoes()
        {
            var (s, a, b) = Drawing();
            Run(s, "LAYISO", "S", "O", "O", new[] { a }, Enter);
            Run(s, "LAYISO", new[] { b }, Enter);

            Run(s, "LAYUNISO");

            Assert.Equal("A A B off C locked off D off", Layers(s));
        }

        // AutoCAD 2021 keeps a layer's state with the layer, not with its name: one renamed since LAYISO gets its state back.
        [Fact]
        public void A_layer_renamed_after_LAYISO_is_restored_under_its_new_name()
        {
            var (s, a, _) = Drawing();
            Run(s, "LAYISO", "S", "O", "O", new[] { a }, Enter);
            Run(s, "-RENAME", "LA", "B", "BB");

            Run(s, "LAYUNISO");

            Assert.Equal("0 A BB C locked D off", Layers(s));
        }

        // The last LAYISO is the one undone though it changed no layer: what it left is what LAYUNISO leaves.
        [Fact]
        public void A_second_LAYISO_that_changes_nothing_is_the_one_LAYUNISO_undoes()
        {
            var (s, a, _) = Drawing();
            Run(s, "LAYISO", "S", "O", "O", new[] { a }, Enter);
            Run(s, "LAYISO", new[] { a }, Enter);
            string isolated = Layers(s);

            Run(s, "LAYUNISO");

            Assert.Equal(isolated, Layers(s));
        }
    }
}
