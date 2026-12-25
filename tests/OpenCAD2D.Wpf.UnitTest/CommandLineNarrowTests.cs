using System;
using System.Windows;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The floating command line where the drawing area is narrower than its least width.</summary>
    public class CommandLineNarrowTests
    {
        [Fact]
        public void TheBar_TakesTheWidthOfADrawingAreaNarrowerThan260_AndKeepsItsPlace() =>
            CommandLineHost.With(
                host =>
                {
                    host.Height = 500;

                    // The narrowest window whose drawing area is 150 wide or more, the palettes beside it taking the rest.
                    for (host.Width = 200; host.Width < 1400; host.Width += 10)
                    {
                        host.Lay();

                        if (host.Area.ActualWidth >= 150.0)
                        {
                            break;
                        }
                    }

                    Assert.True(host.Area.ActualWidth < 260.0, "area " + host.Area.ActualWidth);

                    Rect bar = host.In(host.Bar);
                    Assert.True(
                        bar.Left >= -0.01 && bar.Right <= host.Area.ActualWidth + 0.01,
                        bar + " in " + host.Area.ActualWidth
                    );

                    // The right edge dragged there goes no further either, and the width kept is still 260 at least.
                    host.Workspace.BeginCommandBarEdge(100);
                    host.Workspace.DragCommandBarEdge(400);
                    host.Lay();
                    host.Workspace.EndCommandBarEdge(cancelled: false);
                    host.Lay();
                    Assert.True(host.In(host.Bar).Right <= host.Area.ActualWidth + 0.01);
                    Assert.Equal(900.0, host.Model.Settings.CommandLinePlace.Width);

                    host.Width = 1400;
                    host.Lay();
                    Assert.Equal(Math.Min(900.0, host.Area.ActualWidth), host.In(host.Bar).Width);
                },
                s => s.CommandLinePlace = new CadCommandLinePlace(CadCommandLinePlace.Float, 0, 100, 900)
            );
    }
}
