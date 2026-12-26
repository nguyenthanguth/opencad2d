using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>Whose command waits in a drawing that is not shown: the program's own or the user's.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class RemoteLeftWaitingTests
    {
        private static CadDocument Blank(string name) => CadDocument.From(new DxfDatabase("AC1027"), name);

        private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(100);

        [Fact]
        public void APointPickedByTheUser_MakesTheCommandTheUsers()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument first = host.Add(Blank("A-101.dxf"));
                CadDocument second = host.Add(Blank("B-202.dxf"));
                host.Activate(first);
                harness.Serve(host);
                CadRemoteDocument other = harness.Connect().Documents.Get("A-101.dxf");
                other.SendCommand("LINE 0,0", Short);

                Assert.True(host.SessionOf(first).Feed(new GeoPoint2(50, 50)));
                host.Activate(second);

                Assert.Throws<CadRemoteException>(() => other.SendCommand("0,50\n"));
                Assert.Same(second, host.ActiveDocument);
            }
        }

        [Fact]
        public void ACommandLeftWaitingInTheDrawingAScriptOpened_IsAnsweredByTheProgramThere()
        {
            string script = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".scr");
            System.IO.File.WriteAllText(script, "LINE 0,0 1,0 \nLINE 0,1 1,1\n");

            try
            {
                using (var harness = new Harness())
                {
                    var host = new TestHost();
                    CadDocument first = host.Add(Blank("A-101.dxf"));
                    CadDocument second = host.Add(Blank("B-202.dxf"));
                    host.Activate(first);
                    host.SessionOf(first).ScriptStepped = () =>
                    {
                        host.Activate(second);
                        return host.SessionOf(second);
                    };
                    harness.Serve(host);
                    CadApplication client = harness.Connect();
                    CadRemoteDocument drawing = client.Documents.Get("A-101.dxf");
                    CadRemoteDocument opened = client.Documents.Get("B-202.dxf");

                    CadRemoteCommandResult result = drawing.SendCommand("SCRIPT\n" + script + "\n", Short);
                    Assert.False(result.Completed);
                    Assert.True(host.SessionOf(second).IsRunning);
                    host.Activate(first);

                    opened.SendCommand("2,2\n\n", Short);

                    Assert.Same(second, host.ActiveDocument);
                    Assert.False(host.SessionOf(second).IsRunning);
                }
            }
            finally
            {
                System.IO.File.Delete(script);
            }
        }
    }
}
