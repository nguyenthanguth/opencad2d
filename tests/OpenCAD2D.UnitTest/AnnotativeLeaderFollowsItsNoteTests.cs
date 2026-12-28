using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An annotative leader follows its annotative note at every scale it has, as AutoCAD 2021's does (its console, c41): the
    /// note moved by (700, 300) takes the end of the leader by as much at 1:1 and at 1:50.
    /// </summary>
    public sealed class AnnotativeLeaderFollowsItsNoteTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        // The top right corner of what is drawn of the leader at a scale: the end of its line.
        private static (double X, double Y) End(CadDocument document, string handle, string scale)
        {
            document.Database.Cannoscale = scale;
            var items = new DisplayBuilder(document.Database, document)
                .Build(document.Database.ModelSpace, true)
                .Items.Where(i => i.Handle == handle)
                .ToList();
            document.Database.Cannoscale = "1:1";
            return (items.Max(i => i.Bounds.MaxX), items.Max(i => i.Bounds.MaxY));
        }

        [Theory]
        [InlineData("1:1")]
        [InlineData("1:50")]
        public void TheNoteMovedTakesTheEndAtEveryScale(string shown)
        {
            CadDocument document = AnnotativeDimensionTests.Scaled(true);
            CadCommandSession session = Session(document);
            Run(session, "LEADER", P(0, 0), P(800, 800), Enter, "ABC", Enter);
            DxfLeader leader = All<DxfLeader>(document.ModelSpace).Single();
            var words = (DxfMText)leader.Annotation;
            Assert.Equal(DxfAnnotativeStates.True, leader.Annotative);
            Run(session, "-OBJECTSCALE", new[] { leader.Handle, words.Handle }, Enter, "Add", "1:50", Enter);
            (double X, double Y) small = End(document, leader.Handle, "1:1");
            (double X, double Y) large = End(document, leader.Handle, "1:50");

            document.Database.Cannoscale = shown;
            Run(session, "MOVE", new[] { words.Handle }, Enter, "0,0", "700,300");
            document.Database.Cannoscale = "1:1";

            (double X, double Y) smallNow = End(document, leader.Handle, "1:1");
            (double X, double Y) largeNow = End(document, leader.Handle, "1:50");
            Assert.Equal(small.X + 700, smallNow.X, 3);
            Assert.Equal(small.Y + 300, smallNow.Y, 3);
            Assert.Equal(large.X + 700, largeNow.X, 3);
            Assert.Equal(large.Y + 300, largeNow.Y, 3);

            Run(session, "U");
            Assert.Equal(small.X, End(document, leader.Handle, "1:1").X, 3);
            Assert.Equal(large.X, End(document, leader.Handle, "1:50").X, 3);
        }
    }
}
