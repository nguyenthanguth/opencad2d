using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A server stopped and started again under one name, as turning "Allow other programs to connect" off and on does in the app:
    /// the pipe of the first is gone when its <c>Stop</c> returns, so the second can make the first instance of that name.
    /// </summary>
    public class RemoteServerRestartTests
    {
        [Fact]
        public void AServerStoppedWithAClientOnItAndStartedAgainUnderOneName_AHundredTimes_NeverFindsItsPipeStillThere()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();

                for (int i = 0; i < 100; i++)
                {
                    var server = new CadRemoteServer(host, new InlineDispatcher(host.Gate), harness.Folder, "again");
                    server.Start();

                    // The client is still connected when the server stops, as the app's tools and programs are when it is turned off.
                    using (var app = new CadApplication(harness.Folder))
                    {
                        Assert.NotNull(app.Documents);
                        server.Stop();
                    }
                }
            }
        }
    }
}
