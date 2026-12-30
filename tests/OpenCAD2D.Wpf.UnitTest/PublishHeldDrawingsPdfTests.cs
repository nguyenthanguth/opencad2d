using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A publish of drawings the list lets go reads each as its page comes (C77): the PDF is byte for byte the one of the
    /// drawings all held, the progress and the messages are the same, and no more than one drawing is held at a time.
    /// </summary>
    public sealed class PublishHeldDrawingsPdfTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "PublishHeldPdf-" + Guid.NewGuid().ToString("N")
        );

        public PublishHeldDrawingsPdfTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file still held is left for the system to clear.
            }
        }

        private string Drawing(string name, double length)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(length, 500, 0)));
            string path = Path.Combine(_folder, name);
            CadDocument.From(database, path).SaveAs(path);
            return path;
        }

        private List<string> Published(long budget, bool multi, IReadOnlyList<string> drawings, out int most)
        {
            var list = new CadPublishList(null) { Budget = budget };

            foreach (string drawing in drawings)
            {
                list.AddDrawing(drawing, out _);
            }

            list.Options.MultiSheet = multi;
            list.Options.OutputFolder = Path.Combine(_folder, budget + "-" + multi);
            var said = new List<string>();
            int held = 0;
            CadPublishResult result = CadPublisher.Publish(
                list,
                null,
                new Told(p =>
                {
                    held = Math.Max(held, list.Sheets.Select(s => s.Held).Where(d => d != null).Distinct().Count());
                    said.Add(p.Sheet + "/" + p.Count + " " + p.Name);
                }),
                CancellationToken.None
            );
            most = held;
            said.AddRange(result.Messages.Select(m => m.Replace(list.Options.OutputFolder, "OUT")));

            foreach (string file in result.Files)
            {
                string text = string.Concat(File.ReadAllBytes(file).Select(b => (char)b));
                said.Add(Regex.Replace(text, @"D:\d{14}[^)]*", "D:0"));
            }

            return said;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void DrawingsReadInTurnMakeThePdfOfDrawingsAllHeld(bool multi)
        {
            string[] drawings = { Drawing("a.dwg", 1000), Drawing("b.dwg", 700), Drawing("c.dwg", 300) };

            List<string> held = Published(long.MaxValue, multi, drawings, out int all);
            List<string> inTurn = Published(1, multi, drawings, out int most);

            Assert.Equal(held, inTurn);
            Assert.Equal(3, all);
            Assert.True(most <= 1, "held " + most);
        }

        private sealed class Told : IProgress<CadPublishProgress>
        {
            private readonly Action<CadPublishProgress> _then;

            internal Told(Action<CadPublishProgress> then) => _then = then;

            public void Report(CadPublishProgress value) => _then(value);
        }
    }
}
