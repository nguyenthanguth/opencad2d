using System;
using System.Collections.Generic;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using OpenCAD2D.Runtime;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Core.Application;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A tool whose start throws.</summary>
    public sealed class ThrowingStartTool : IExtensionApplication
    {
        /// <summary>Throws, as a tool that cannot start.</summary>
        public void Initialize() => throw new InvalidOperationException("boom");

        /// <summary>Nothing to end.</summary>
        public void Terminate() { }
    }

    /// <summary>What a converted tool does at its start says where it failed.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class StartupFaultTests : Drawings
    {
        [Fact]
        public void AStartThatThrows_NamesTheClassAndTheLine()
        {
            var problems = new List<string>();
            ICadPluginApplication application = new MgdCommandReader().Read(
                typeof(ThrowingStartTool),
                new List<CadReadCommand>(),
                problems
            );

            var thrown = Assert.Throws<InvalidOperationException>(() => application.Initialize(null));

            Assert.Matches(
                @"^OpenCAD2D\.Mgd\.UnitTest\.ThrowingStartTool\.Initialize, StartupFaultTests\.cs line \d+: boom$",
                thrown.Message
            );
            Assert.Empty(problems);
        }

        [Fact]
        public void AHandlerThatThrows_NamesTheMethodAndTheLine()
        {
            MgdHost.Register();
            CadCodeHost.ActiveSession = () => Session;
            void Throws(object sender, EventArgs e) => throw new InvalidOperationException("boom");
            Application.SystemVariableChanged += Throws;
            try
            {
                Session.Feed("USERI1");
                Session.Feed("7");

                Assert.Contains(Session.History, line =>
                    line.Contains("error in event handler: boom (")
                    && line.Contains("StartupFaultTests")
                    && line.Contains("StartupFaultTests.cs line ")
                );
            }
            finally
            {
                Application.SystemVariableChanged -= Throws;
                CadCodeHost.ActiveSession = null;
            }
        }
    }
}
