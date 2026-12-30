using System;
using System.IO;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Plugins;
using Xunit;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A tool that hangs every overrule, a MultiModesGripPE and the cursor's events on is unloaded and let go.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class OverruleUnloadTests : IDisposable
    {
        private readonly BuiltTool _tools = new BuiltTool();

        public void Dispose() => _tools.Dispose();

        private const string Source =
            "using System; using OpenCAD2D.DatabaseServices; using OpenCAD2D.EditorInput; using OpenCAD2D.Geometry; "
            + "using OpenCAD2D.GraphicsInterface; using OpenCAD2D.Runtime; using Application = OpenCAD2D.ApplicationServices.Core.Application;\n"
            + "public class O : ObjectOverrule { } public class T : TransformOverrule { } public class G : GeometryOverrule { }\n"
            + "public class P : PropertiesOverrule { } public class S : OsnapOverrule { } public class H : HighlightOverrule { }\n"
            + "public class V : VisibilityOverrule { } public class Modes : MultiModesGripPE { }\n"
            + "public class Own : GripData { }\n"
            + "public class Grips : GripOverrule { public override void GetGripPoints(Entity e, GripDataCollection g, double u, int s, "
            + "Vector3d d, GetGripPointsFlags f) { g.Add(new Own { GripPoint = Point3d.Origin }); } }\n"
            + "public class Commands { [CommandMethod(\"M24H\")] public void Run() { var line = RXObject.GetClass(typeof(Line)); "
            + "foreach (var one in new Overrule[] { new O(), new T(), new G(), new P(), new S(), new H(), new V(), new Grips() }) "
            + "Overrule.AddOverrule(line, one, false); line.AddX(RXObject.GetClass(typeof(MultiModesGripPE)), new Modes()); "
            + "var ed = Application.DocumentManager.MdiActiveDocument.Editor; ed.PointMonitor += Seen; ed.PointFilter += Filtered; "
            + "ed.Rollover += Rolled; } "
            + "static void Seen(object s, PointMonitorEventArgs e) { e.AppendToolTipText(\"x\"); } "
            + "static void Filtered(object s, PointFilterEventArgs e) { } static void Rolled(object s, RolloverEventArgs e) { } }\n";

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference LoadUseUnload(CadPluginManager manager, CadCommandSession session, string dll)
        {
            var assembly = new WeakReference(manager.Load(dll).Plugin.Assemblies[0]);
            Tool.Type(session, "M24H", "LINE", "0,0", "10,0", "");
            CadDocument document = session.Document;
            DxfEntity line = null;

            foreach (DxfEntity entity in document.Database.ModelSpace)
            {
                line = entity;
            }

            Assert.Single(CadGrips.ShownAt(document, line, 0.1));
            session.WatchCursor(new CadPointAt { Raw = new GeoPoint2(1, 0), Computed = new GeoPoint2(1, 0) }, null);
            Assert.Equal("x", session.PointSeen.ToolTip);
            Assert.True(manager.Unload(Path.GetFileNameWithoutExtension(dll)).Succeeded);
            Assert.All(CadGrips.ShownAt(document, line, 0.1), g => Assert.Null(g.Tool));
            session.WatchCursor(new CadPointAt { Raw = new GeoPoint2(1, 0), Computed = new GeoPoint2(1, 0) }, null);
            Assert.Null(session.PointSeen);
            return assembly;
        }

        [Fact]
        public void TenTimesLoadedAndUnloaded_EachTimeItsMemoryIsGivenBack()
        {
            string dll = _tools.Dll("M24Weak", Source);
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);

            for (int time = 0; time < 10; time++)
            {
                WeakReference assembly = LoadUseUnload(manager, session, dll);

                for (int i = 0; assembly.IsAlive && i < 20; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }

                Assert.False(assembly.IsAlive, "still held after load " + time);
            }
        }
    }
}
