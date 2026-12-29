using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A session of a new drawing with the commands of the sample tool, as NETLOAD gives them.</summary>
    internal static class Tool
    {
        public static CadCommandSession Session(params Type[] tools)
        {
            MgdHost.Register();
            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"), "tool.dxf");
            CadCommandRegistry registry = CadCommandRegistry.CreateDefault();
            var session = new CadCommandSession(document, registry);
            CadPlugin plugin = CadPlugin.FromAssemblies("Sample", new[] { typeof(SampleTool.Commands).Assembly });
            plugin.AddTo(registry);
            return session;
        }

        /// <summary>Types each line and returns the history written from the first.</summary>
        public static string Type(CadCommandSession session, params string[] lines)
        {
            int from = session.History.Count;

            foreach (string line in lines)
            {
                if (line == Esc)
                {
                    session.Escape();
                }
                else if (line.Length == 0)
                {
                    session.Enter();
                }
                else
                {
                    session.Feed(line);
                }
            }

            return string.Join("\n", session.History.Skip(from));
        }

        public const string Esc = "\u001b";

        /// <summary>Every command has ended and left no thread.</summary>
        public static void AssertEnded(CadCommandSession session)
        {
            Assert.False(session.IsRunning, "a command still runs: " + string.Join(" | ", session.History));
            Assert.Equal(0, CadCodeRun.Threads);
        }
    }
}
