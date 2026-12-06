using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// Baseline and post-fix timing probe for audit33 finding #48 in Core/Remote SaveCopy.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Audit33RemoteSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public Audit33RemoteSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row48_SaveCopyDxfInGroup_AvoidsReparse()
        {
            double Measure(int n)
            {
                using (var harness = new Harness())
                {
                    var db = new DxfDatabase("AC1027");

                    for (int i = 0; i < n; i++)
                    {
                        db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i + 1, 10, 0)));
                    }

                    CadDocument doc = CadDocument.From(db, "copy-probe.dxf");
                    var host = new TestHost();
                    host.Add(doc);
                    harness.Serve(host);
                    CadRemoteDocument remote = harness.Connect().Documents.Single();

                    string outsidePath = Path.Combine(harness.Folder, $"out-outside-{n}.dxf");
                    remote.SaveCopy(outsidePath, "dxf", null, true);

                    doc.BeginGroup("PROBE");
                    try
                    {
                        double[] times = new double[3];

                        for (int r = 0; r < 3; r++)
                        {
                            string target = Path.Combine(harness.Folder, $"out-{n}-{r}.dxf");
                            GC.Collect();
                            GC.WaitForPendingFinalizers();
                            GC.Collect();
                            var sw = Stopwatch.StartNew();
                            remote.SaveCopy(target, "dxf", null, true);
                            sw.Stop();
                            Assert.True(File.Exists(target));
                            if (r == 0)
                            {
                                Assert.Equal(File.ReadAllBytes(outsidePath), File.ReadAllBytes(target));
                            }

                            times[r] = sw.Elapsed.TotalMilliseconds;
                        }

                        Array.Sort(times);
                        return times[1];
                    }
                    finally
                    {
                        doc.EndGroup();
                    }
                }
            }

            double t1 = Measure(5000);
            double t2 = Measure(20000);
            _output.WriteLine($"Row #48 SaveCopy DXF in group: N=5000 -> {t1:0.00} ms, N=20000 -> {t2:0.00} ms");
        }
    }
}
