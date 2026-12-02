using System;
using System.Collections.Generic;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// The abilities an app announces in its hello: a new app lists its words, an app of an older version lists none, and the
    /// client reads both, the protocol staying at version 1.
    /// </summary>
    public class RemoteFeaturesTests
    {
        /// <summary>
        /// An app that answers the hello and the list of drawings and nothing else, with the <c>features</c> of the hello a test
        /// gives it: null leaves the member out, as an app of an older version does.
        /// </summary>
        private sealed class FakeApp : IDisposable
        {
            private readonly NamedPipeServerStream _pipe;
            private readonly Thread _serve;

            public FakeApp(object features)
            {
                Name = "OpenCAD2D.4242.fake" + Guid.NewGuid().ToString("N").Substring(0, 8);
                _pipe = new NamedPipeServerStream(Name, PipeDirection.InOut, 1);
                _serve = new Thread(() => Serve(features)) { IsBackground = true };
                _serve.Start();
            }

            public string Name { get; }

            private void Serve(object features)
            {
                try
                {
                    _pipe.WaitForConnection();
                    JsonObject request;

                    while ((request = RemoteFrames.Read(_pipe)) != null)
                    {
                        var answer = new JsonObject().Set("id", request.GetLong("id")).Set("ok", true);

                        if (request.GetString("op") == RemoteOps.Hello)
                        {
                            answer
                                .Set("protocol", (long)RemoteOps.Version)
                                .Set("processId", 4242L)
                                .Set("title", "Fake");

                            if (features != null)
                            {
                                answer.Set("features", features);
                            }
                        }

                        RemoteFrames.Write(_pipe, answer);
                    }
                }
                catch (Exception ex) when (ex is System.IO.IOException || ex is ObjectDisposedException) { }
            }

            public void Dispose()
            {
                _pipe.Dispose();
                _serve.Join(2000);
            }
        }

        [Fact]
        public void AnAppThatAnnouncesNoFeatures_GivesAnEmptyList()
        {
            using (var fake = new FakeApp(null))
            using (var app = new CadApplication(fake.Name, "token"))
            {
                Assert.Empty(app.Features);
            }
        }

        [Fact]
        public void AnAppThatAnnouncesWords_GivesThemInItsOrder_WithoutTheOnesThatAreNoWords()
        {
            var sent = new JsonArray(new object[] { "find", "objectsShallow", "find", 7L, string.Empty, "undo" });

            using (var fake = new FakeApp(sent))
            using (var app = new CadApplication(fake.Name, "token"))
            {
                Assert.Equal(new[] { "find", "objectsShallow", "undo" }, app.Features.ToArray());
            }
        }

        [Fact]
        public void AFeaturesMemberThatIsNotAnArray_GivesAnEmptyList()
        {
            using (var fake = new FakeApp("find"))
            using (var app = new CadApplication(fake.Name, "token"))
            {
                Assert.Empty(app.Features);
            }
        }

        [Fact]
        public void TheHelloOfAnApp_HasTheFeaturesMember_AndTheClientReadsTheSameWords()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                harness.Serve(host);
                CadApplication app = harness.Connect();

                JsonObject hello = app.Connection.Request(new JsonObject().Set("op", RemoteOps.Hello));

                Assert.IsType<JsonArray>(hello.Get("features"));
                Assert.Equal(1L, hello.GetLong("protocol"));
                Assert.Equal(RemoteFeatures.All, app.Features.ToArray());
                Assert.Equal(RemoteFeatures.All, hello.GetArray("features").Cast<string>().ToArray());
            }
        }

        [Fact]
        public void TheChannelOfTheTools_AnnouncesTheSameFeaturesAsTheAppsOwnPipe()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadRemoteServer tools = harness.ServeTools(host);
                CadApplication app = harness.ConnectTool(tools, tools.IssueToken());

                Assert.Equal(RemoteFeatures.All, app.Features.ToArray());
            }
        }

        [Fact]
        public void TheFeatureWordsAreOneWordEachAndNeverRepeated()
        {
            Assert.Equal(RemoteFeatures.All.Length, RemoteFeatures.All.Distinct(StringComparer.Ordinal).Count());
            Assert.All(RemoteFeatures.All, word => Assert.Matches("^[a-z][A-Za-z0-9]*$", word));
        }
    }
}
