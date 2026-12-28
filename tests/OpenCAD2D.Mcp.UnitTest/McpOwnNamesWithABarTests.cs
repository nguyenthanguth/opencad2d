using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// A linetype and a text style of the drawing's own with a | in their names (x|zl, x|zs), which AutoCAD 2021's entmod
    /// gives any object, are given by the tools too.
    /// </summary>
    public sealed class McpOwnNamesWithABarTests
    {
        private static string Own()
        {
            var db = new DxfDatabase("AC1027");
            var linetype = new DxfLinetypeTableRecord { Name = "x_zl" };
            db.LinetypeTable.Add(linetype);
            linetype.Name = "x|zl";
            var style = new DxfTextStyleTableRecord { Name = "x_zs", FileName = "arial.ttf" };
            db.TextStyleTable.Add(style);
            style.Name = "x|zs";
            string path = Path.Combine(TestFolder.Make("bar"), "own.dwg");
            CadDocument.From(db, "own.dwg").SaveAs(path);
            return path;
        }

        [Theory]
        [InlineData("file")]
        [InlineData("app")]
        public async Task The_tools_give_an_object_a_linetype_and_a_text_style_of_the_drawings_own(string mode)
        {
            string path = Own();
            await using Bench bench = await Bench.Start(mode);
            await bench.Call("open_drawing", ("path", path), ("discard", true));

            string line = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 }));
            await bench.Call("set_properties", ("handles", new[] { line }), ("linetype", "x|zl"));
            string text = await bench.Add("add_text", ("at", new[] { 0.0, 20.0 }), ("text", "A"), ("height", 5.0));
            await bench.Call("edit_text", ("handle", text), ("style", "x|zs"));
            await bench.Call("set_properties", ("handles", new[] { text }), ("color", 1));
            await bench.Call("edit_text", ("handle", text), ("contents", "B"));

            var told = new System.Text.StringBuilder();

            foreach (string handle in new[] { line, text })
            {
                JsonNode one = await bench.Call("get_entity", ("handle", handle));
                told.Append(
                    one.ToJsonString(
                        new System.Text.Json.JsonSerializerOptions
                        {
                            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                        }
                    )
                );
            }

            Assert.Contains("x|zl", told.ToString());
            Assert.Contains("x|zs", told.ToString());
        }
    }
}
