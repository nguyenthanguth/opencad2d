using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>What a program is told of a drawing the app did not read whole.</summary>
    public class RemoteReadLossTests
    {
        private static CadDocument Blank(string name) => CadDocument.From(new DxfDatabase("AC1027"), name);

        [Fact]
        public void ReadLosses_AreWhatTheAppCouldNotReadOfTheFile_AndNoneForOneReadWhole()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument lossy = host.Add(Blank("A-101.dxf"));
                host.Add(Blank("B-202.dxf"));
                lossy.ReadLosses = new[] { "2 objects of this drawing could not be read (PROXY 2)." };
                harness.Serve(host);
                CadApplication app = harness.Connect();

                Assert.Equal(lossy.ReadLosses, app.Documents.Get("A-101.dxf").ReadLosses);
                Assert.Empty(app.Documents.Get("B-202.dxf").ReadLosses);
            }
        }
    }
}
