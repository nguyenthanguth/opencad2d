using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The sheets of a printer are asked of its driver once while the program runs (PB-14): the driver is asked for the margins
    /// of each sheet one by one, 1.1 seconds for "Microsoft Print to PDF", and the Plot dialog, PUBLISH and -PLOT each asked
    /// again.
    /// </summary>
    public class PlotPaperCacheTests
    {
        private static CadPaper A4() => new CadPaper("ISO A4", 210.0, 297.0, 5.0, 5.0, 5.0, 5.0);

        private static CadPaper A3() => new CadPaper("ISO A3", 297.0, 420.0, 5.0, 5.0, 5.0, 5.0);

        /// <summary>A driver that counts how often it is asked and gives the sheets it was made with.</summary>
        private sealed class Driver
        {
            private readonly CadPaper[] _papers;

            public Driver(params CadPaper[] papers) => _papers = papers;

            public int Asked { get; private set; }

            public IReadOnlyList<CadPaper> Read()
            {
                Asked++;
                return _papers;
            }
        }

        [Fact]
        public void APrinter_IsAskedOnce_HoweverOftenItsSheetsAreWanted()
        {
            var cache = new PlotPaperCache();
            var driver = new Driver(A4(), A3());

            for (int i = 0; i < 5; i++)
            {
                Assert.Equal(
                    new[] { "ISO A4", "ISO A3" },
                    cache.Get("Office", "USB001", driver.Read).Select(p => p.Name)
                );
            }

            Assert.Equal(1, driver.Asked);
        }

        [Fact]
        public void EachPrinter_IsAskedOnceForItself_AndTheNameIsTakenInEitherCase()
        {
            var cache = new PlotPaperCache();
            var office = new Driver(A4());
            var plotter = new Driver(A3());

            Assert.Equal("ISO A4", cache.Get("Office", "USB001", office.Read).Single().Name);
            Assert.Equal("ISO A3", cache.Get(@"\\print\Plotter", @"\\print\Plotter", plotter.Read).Single().Name);
            Assert.Equal("ISO A4", cache.Get("OFFICE", "USB001", office.Read).Single().Name);
            Assert.Equal("ISO A3", cache.Get(@"\\PRINT\plotter", @"\\print\Plotter", plotter.Read).Single().Name);

            Assert.Equal(1, office.Asked);
            Assert.Equal(1, plotter.Asked);
        }

        [Fact]
        public void APrinterMovedToAnotherPort_IsAskedAgain()
        {
            var cache = new PlotPaperCache();
            var driver = new Driver(A4());

            cache.Get("Office", "USB001", driver.Read);
            cache.Get("Office", "USB002", driver.Read);
            cache.Get("Office", "USB002", driver.Read);

            Assert.Equal(2, driver.Asked);
        }

        [Fact]
        public void APrinterThatListsNoSheets_OrCannotSay_IsAskedAgainTheNextTime()
        {
            var cache = new PlotPaperCache();
            var none = new Driver();
            var unable = 0;

            Assert.Empty(cache.Get("Office", "USB001", none.Read));
            Assert.Empty(cache.Get("Office", "USB001", none.Read));
            Assert.Equal(2, none.Asked);

            Assert.Empty(cache.Get("Plotter", "LPT1", () =>
                {
                    unable++;
                    return null;
                }));
            Assert.Empty(cache.Get("Plotter", "LPT1", () => null));
            Assert.Equal(1, unable);

            // Later the driver answers, and the answer is kept.
            var answers = new Driver(A3());
            Assert.Single(cache.Get("Plotter", "LPT1", answers.Read));
            Assert.Single(cache.Get("Plotter", "LPT1", answers.Read));
            Assert.Equal(1, answers.Asked);
        }

        [Fact]
        public void APrinterTakenOutOfWindows_IsForgotten_AndTheOthersAreNot()
        {
            var cache = new PlotPaperCache();
            var office = new Driver(A4());
            var plotter = new Driver(A3());
            cache.Get("Office", "USB001", office.Read);
            cache.Get("Plotter", "LPT1", plotter.Read);

            cache.Keep(new[] { "office" });
            cache.Get("Office", "USB001", office.Read);
            cache.Get("Plotter", "LPT1", plotter.Read);

            Assert.Equal(1, office.Asked);
            Assert.Equal(2, plotter.Asked);
        }

        [Fact]
        public void Clear_MakesEveryPrinterBeAskedAgain()
        {
            var cache = new PlotPaperCache();
            var office = new Driver(A4());
            var plotter = new Driver(A3());
            cache.Get("Office", "USB001", office.Read);
            cache.Get("Plotter", "LPT1", plotter.Read);

            cache.Clear();
            cache.Get("Office", "USB001", office.Read);
            cache.Get("Plotter", "LPT1", plotter.Read);
            cache.Get("Plotter", "LPT1", plotter.Read);

            Assert.Equal(2, office.Asked);
            Assert.Equal(2, plotter.Asked);
        }

        [Fact]
        public void TheListKept_CannotBeChangedByWhoeverAskedForIt()
        {
            var cache = new PlotPaperCache();
            var driver = new Driver(A4(), A3());

            var list = (IList<CadPaper>)cache.Get("Office", "USB001", driver.Read);

            Assert.True(list.IsReadOnly);
            Assert.Throws<NotSupportedException>(() => list.Clear());
            Assert.Equal(2, cache.Get("Office", "USB001", driver.Read).Count);
        }
    }

    /// <summary>The real "Microsoft Print to PDF" queue of Windows is asked for its sheets, and asked once.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class WindowsPlotPrinterPapersSpeedTests
    {
        [Fact]
        [Trait("Category", "Timing")]
        public void TheSheetsOfMicrosoftPrintToPdf_AreAskedOfTheDriverOnce_AndTheSecondAskTakesNoTime()
        {
            IPlotPrinter printer = WindowsPlotPrinter
                .Installed()
                .FirstOrDefault(p => p.Name == "Microsoft Print to PDF");

            if (printer == null)
            {
                // A computer without the printer (a build server) has nothing to ask.
                return;
            }

            WindowsPlotPrinter.RefreshPapers();
            IReadOnlyList<CadPaper> first = printer.GetPapers();

            if (first.Count == 0)
            {
                return;
            }

            // The driver took a second for the first ask and takes as long again for each ask that is not kept, a quarter of a
            // second at the very least; kept, the second is a lookup. The limit is a quarter of a second.
            var watch = Stopwatch.StartNew();

            for (int i = 0; i < 5; i++)
            {
                Assert.Equal(first.Select(p => p.Name), printer.GetPapers().Select(p => p.Name));
            }

            watch.Stop();
            Assert.True(
                watch.Elapsed.TotalSeconds < 0.25,
                "Five more asks took " + watch.Elapsed.TotalSeconds.ToString("0.000") + " s."
            );
        }
    }
}
