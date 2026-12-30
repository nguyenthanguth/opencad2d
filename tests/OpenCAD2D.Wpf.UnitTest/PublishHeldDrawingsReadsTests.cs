using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// How often a publish reads the drawings of a list that has not room for them all (C77, reviewed): a list in its order
    /// reads again no more than it had to let go, and two drawings whose sheets take turns are not read for every page.
    /// </summary>
    public sealed class PublishHeldDrawingsReadsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "PublishHeldReads-" + Guid.NewGuid().ToString("N")
        );

        public PublishHeldDrawingsReadsTests()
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

        private string Drawing(string name)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 500, 0)));
            string path = Path.Combine(_folder, name);
            CadDocument.From(database, path).SaveAs(path);
            return path;
        }

        private CadPublishResult Publish(CadPublishList list, bool multi, Action<int> page = null)
        {
            list.Options.MultiSheet = multi;
            list.Options.OutputFolder = Path.Combine(_folder, "out");
            return CadPublisher.Publish(list, null, new Told(p => page?.Invoke(p.Sheet)), CancellationToken.None);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AListInItsOrderReadsAgainOnlyWhatItHadNoRoomFor(bool multi)
        {
            string[] files = Enumerable.Range(0, 6).Select(i => Drawing("d" + i + ".dwg")).ToArray();
            var list = new CadPublishList(null) { Budget = CadPublishDrawing.WeightOf(files[0]) * 7 / 2 };
            list.Options.IncludeLayouts = false;

            foreach (string file in files)
            {
                list.AddDrawing(file, out _);
            }

            CadPublishResult result = Publish(list, multi);

            Assert.Equal(6, result.Written);
            // Three of six have room: the first two and the last read stay, and three are read twice.
            Assert.Equal(9, list.Reads);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TwoDrawingsWhoseSheetsTakeTurnsAreNotReadForEveryPage(bool multi)
        {
            string a = Drawing("a.dwg");
            string b = Drawing("b.dwg");
            var list = new CadPublishList(null) { Budget = 1 };

            for (int i = 0; i < 10; i++)
            {
                list.AddLayout(a, "Model", "a" + i);
                list.AddLayout(b, "Model", "b" + i);
            }

            int before = list.Reads;
            CadPublishResult result = Publish(list, multi);

            Assert.Equal(20, result.Written);
            Assert.True(list.Reads - before <= 1, "read " + (list.Reads - before) + " times");
        }

        private sealed class Told : IProgress<CadPublishProgress>
        {
            private readonly Action<CadPublishProgress> _then;

            internal Told(Action<CadPublishProgress> then) => _then = then;

            public void Report(CadPublishProgress value) => _then(value);
        }
    }
}
