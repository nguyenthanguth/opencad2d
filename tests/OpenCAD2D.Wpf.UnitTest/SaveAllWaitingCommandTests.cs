using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>SAVEALL leaves the command waiting in another drawing waiting, and saves what it has drawn.</summary>
    public sealed class SaveAllWaitingCommandTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void SaveAllLeavesTheCommandWaitingInAnotherDrawing_AndSavesWhatItDrew()
        {
            var model = new MainViewModel();
            string first = _folder.Write("first.dxf", TestFiles.Room(out _, out _));
            string second = _folder.Write("second.dxf", TestFiles.Room(out _, out _));
            Assert.True(model.Open(first));
            CadDocument drawn = model.Document;
            int before = drawn.EntityCount;
            CadCommandSession session = model.Session;
            model.Execute("LINE");
            session.Feed(new GeoPoint2(0, 0));
            session.Feed(new GeoPoint2(10, 0));
            Assert.True(session.IsRunning);
            Assert.True(model.Open(second));

            model.Execute("SAVEALL");

            Assert.True(session.IsRunning);
            Assert.False(drawn.IsModified);
            Assert.Equal(before + 1, CadDocument.Open(first).EntityCount);

            // The command goes on; the line drawn before the save and the one after are two undo steps.
            session.Feed(new GeoPoint2(10, 10));
            session.Feed(string.Empty);
            Assert.False(session.IsRunning);
            Assert.Equal(before + 2, drawn.EntityCount);
            Assert.True(drawn.Undo());
            Assert.Equal(before + 1, drawn.EntityCount);
            Assert.True(drawn.Undo());
            Assert.Equal(before, drawn.EntityCount);
        }
    }
}
