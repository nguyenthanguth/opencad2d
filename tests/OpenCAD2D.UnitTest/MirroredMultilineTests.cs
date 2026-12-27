using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Mirrored multilines as AutoCAD 2021 leaves them (measured with accoreconsole): the scale goes negative and the normal
    /// stays up, Properties shows the scale with its sign, and MLEDIT closed cross cuts the first one picked where the second
    /// crosses it. Every number is in millimetres.
    /// </summary>
    public sealed class MirroredMultilineTests
    {
        [Fact]
        public void MirroredMultilines_ShowANegativeScale_AndMleditCutsThemAsAutoCad()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var settings = new DxfMlineStyleSettings();
            document.Database.AddMlineStyle("TWO", settings);
            Run(session, "CMLSTYLE", "TWO");
            Run(session, "MLINE", "Scale", "20", P(0, 0), P(200, 0), Enter);
            Run(session, "MLINE", P(100, -100), P(100, 100), Enter);
            string[] handles = All<DxfEntity>(document.ModelSpace).Select(e => e.Handle).ToArray();
            Run(session, "MIRROR", handles, Enter, P(300, 0), P(300, 10), "Yes");

            DxfUnknownEntity[] mirrored = All<DxfUnknownEntity>(document.ModelSpace).ToArray();
            Assert.Equal(2, mirrored.Length);
            Assert.All(mirrored, m => Assert.Equal("-20.0000", ScaleRow(document, m)));

            string across = mirrored[0].Handle;
            Run(session, "-MLEDIT", "CC", P(580, 0), P(500, 80), Enter);

            // AutoCAD 2021: the first segment of the one picked first is cut from 100 to 120 along it, in both its lines.
            var cut = (DxfUnknownEntity)document.FindEntity(across);
            Assert.Equal("0,100,120|0,100,120", Cuts(cut));
        }

        private static string ScaleRow(CadDocument document, DxfEntity mline) =>
            CadProperties
                .Describe(document, null, new[] { mline.Handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == "Mline scale")
                .Value;

        // What each element holds after its offset (41) at the first vertex.
        private static string Cuts(DxfUnknownEntity mline)
        {
            var elements = new System.Collections.Generic.List<System.Collections.Generic.List<string>>();
            int vertex = 0;

            foreach (DxfTypedValue group in mline.Groups)
            {
                if (group.TypeCode == 11)
                {
                    vertex++;
                }
                else if (vertex == 1 && group.TypeCode == 74)
                {
                    elements.Add(new System.Collections.Generic.List<string>());
                }
                else if (vertex == 1 && group.TypeCode == 41)
                {
                    double value = double.Parse(group.Value.Trim(), System.Globalization.CultureInfo.InvariantCulture);
                    elements[elements.Count - 1]
                        .Add(value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                }
            }

            return string.Join("|", elements.Select(e => string.Join(",", e.Skip(1))));
        }
    }
}
