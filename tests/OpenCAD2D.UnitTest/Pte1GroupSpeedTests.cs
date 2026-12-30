using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The frame drawn after GROUP, UNGROUP or a data link made, on a plan of 300 000 lines: a group or a data link draws
    /// nothing again, so the frame (the display list and the pick index of model space, as the canvas asks them) is the ones
    /// kept, 0 ms, where it drew the 300 000 lines again, 0.2 s here and 4.1 to 4.9 s on a plan of 309 134 objects (990 091
    /// display items); AutoCAD's -GROUP of 10 000 objects takes 31 ms. The command itself is made before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Pte1GroupSpeedTests : IDisposable
    {
        private const int Lines = 300000;
        private const int Members = 10000;

        public void Dispose() => WaitingRoutines.EndAll();

        private static DxfDatabase Plan300k()
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < Lines; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(
                        new GeoPoint3((i % 500) * 10.0, (i / 500) * 10.0, 0),
                        new GeoPoint3((i % 500) * 10.0 + 8.0, (i / 500) * 10.0 + 3.0, 0)
                    )
                );
            }

            return db;
        }

        private static (CadCommandSession Session, string[] Handles) Drawn()
        {
            CadDocument document = CadDocument.From(Plan300k(), "pte1-group.dxf");
            string[] handles = document
                .ModelSpace.Block.OfType<DxfLine>()
                .Take(Members)
                .Select(l => l.Handle)
                .OrderBy(h => h, StringComparer.Ordinal)
                .ToArray();
            document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);
            document.EnsureNamedObjectsDictionary();
            return (Session(document), handles);
        }

        // A quarter of what drawing the 300 000 lines takes in this run, 0.05 s at least (the draw takes 0.2 s on a quiet
        // machine here, a list kept 0 ms): a busy machine slows both, where a limit of the clock alone failed it.
        private static double Limit()
        {
            CadDocument document = CadDocument.From(Plan300k(), "pte1-limit.dxf");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            document.GetDisplay(document.ModelSpace);
            return Math.Max(0.05, watch.Elapsed.TotalSeconds / 4.0);
        }

        private static void Frame(CadDocument document)
        {
            document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);
        }

        [Fact]
        public void TheFrameAfterGroup_OfTenThousandLines_TakesTheListKeptAndDoesNotDrawThe300000Again()
        {
            SpeedGuard.AssertWithin(
                Limit(),
                () =>
                {
                    (CadCommandSession Session, string[] Handles) state = Drawn();
                    Run(state.Session, "-GROUP", "Create", "BIG", "Ten thousand", state.Handles, Enter);
                    return state.Session.Document;
                },
                Frame
            );
        }

        [Fact]
        public void TheFrameAfterUngroup_OfAGroupOfTenThousandLines_TakesTheListKeptAndDoesNotDrawThe300000Again()
        {
            SpeedGuard.AssertWithin(
                Limit(),
                () =>
                {
                    (CadCommandSession Session, string[] Handles) state = Drawn();
                    Run(state.Session, "-GROUP", "Create", "BIG", "Ten thousand", state.Handles, Enter);
                    Frame(state.Session.Document);
                    Run(state.Session, "UNGROUP", "_N", "BIG");
                    return state.Session.Document;
                },
                Frame
            );
        }

        [Fact]
        public void TheFrameAfterADataLinkIsMade_DoesNotDrawThe300000Again()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-pte1-speed-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string csv = Path.Combine(folder, "parts.csv");
                File.WriteAllText(csv, "Mark,Qty\r\nB-12,2\r\nB-13,3\r\n");

                SpeedGuard.AssertWithin(
                    Limit(),
                    () =>
                    {
                        (CadCommandSession Session, string[] Handles) state = Drawn();
                        CadEditResult made = CadDataLinks.Create(
                            state.Session.Document,
                            new CadDataLinkSettings { Name = "Parts", File = csv }
                        );
                        Assert.True(made.Succeeded, made.Message);
                        return state.Session.Document;
                    },
                    Frame
                );
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
