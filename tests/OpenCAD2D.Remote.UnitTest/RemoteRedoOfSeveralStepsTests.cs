using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>After <c>Undo(count)</c>, a redo puts back all of them, as REDO after U does in AutoCAD 2021.</summary>
    public sealed class RemoteRedoOfSeveralStepsTests
    {
        private static void AddLine(CadRemoteDocument remote, double y)
        {
            remote.Insert(new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(10, y, 0)));
            remote.CommitChanges();
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RedoAfterUndoOfThreeSteps_PutsAllThreeBack(bool typed)
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(CadDocument.From(new DxfDatabase("AC1027"), "A-101.dxf"));
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                int Lines() =>
                    host.OnAppThread(() => document.Database.ModelSpace.OfType<DxfLine>().Count(l => !l.IsErased));

                for (int i = 0; i < 4; i++)
                {
                    AddLine(remote, i);
                }

                Assert.True(remote.Undo(3).Done);
                Assert.Equal(1, Lines());

                if (typed)
                {
                    remote.SendCommand("REDO ");
                }
                else
                {
                    CadRemoteUndoResult again = remote.Redo();
                    Assert.True(again.Done);
                    Assert.Equal("REMOTE REMOTE REMOTE", again.Name);
                }

                Assert.Equal(4, Lines());
                Assert.False(remote.Redo().Done);
            }
        }
    }
}
