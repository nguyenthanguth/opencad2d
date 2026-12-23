using System.IO;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>A program hears that a drawing of the app is open read-only, and why.</summary>
    public class RemoteReadOnlyTests
    {
        [Fact]
        public void ADrawingOpenedReadOnly_IsSaidSoToAProgram()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument writable = CadDocument.From(new DxfDatabase("AC1027"), "a.dxf");
                CadDocument held = CadDocument.From(new DxfDatabase("AC1027"), "b.dxf");
                held.OpenedReadOnly("D:\\b.dxf is currently in use or is read-only.");
                host.Add(writable);
                host.Add(held);
                harness.Serve(host);

                using CadApplication app = harness.Connect();

                CadRemoteDocument[] documents = System.Linq.Enumerable.ToArray(app.Documents);
                Assert.False(documents[0].IsReadOnly);
                Assert.Equal(string.Empty, documents[0].ReadOnlyReason);
                Assert.True(documents[1].IsReadOnly);
                Assert.Equal("D:\\b.dxf is currently in use or is read-only.", documents[1].ReadOnlyReason);
            }
        }
    }
}
