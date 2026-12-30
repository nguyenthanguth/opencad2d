using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>M29's review: a plugin that ends is let go with every event of M29 hung on.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class UnloadReviewTests : Drawings
    {
        private sealed class Tool_
        {
            public void Handle(object sender, EventArgs e) { }
        }

        private static int HangAll(object source, Type type, Tool_ tool)
        {
            MethodInfo handle = typeof(Tool_).GetMethod(nameof(Tool_.Handle));
            int hung = 0;
            BindingFlags flags =
                BindingFlags.Public
                | BindingFlags.DeclaredOnly
                | (source == null ? BindingFlags.Static : BindingFlags.Instance);

            for (Type t = type; t != null && t != typeof(object); t = t.BaseType)
            {
                foreach (EventInfo one in t.GetEvents(flags))
                {
                    one.AddEventHandler(source, Delegate.CreateDelegate(one.EventHandlerType, tool, handle));
                    hung++;
                }
            }

            return hung;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private WeakReference Load(ObjectId id, out int hung)
        {
            var tool = new Tool_();
            hung = HangAll(Db, typeof(Database), tool);
            hung += HangAll(null, typeof(Database), tool);
            var layouts = LayoutManager.Current;
            hung += HangAll(layouts, typeof(LayoutManager), tool);
            hung += HangAll(new LayerStateManager(Db), typeof(LayerStateManager), tool);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                DBObject line = tr.GetObject(id, OpenMode.ForRead);
                hung += HangAll(line, line.GetType(), tool);
                tr.Commit();
            }

            return new WeakReference(tool);
        }

        [Fact]
        public void Ten_reloads_with_every_event_hung_on_leave_nothing_behind()
        {
            HostApplicationServices.WorkingDatabase = Db;
            ObjectId id = Append(Db, NewLine(0));
            var gone = new List<WeakReference>();
            int hung = 0;

            for (int round = 0; round < 10; round++)
            {
                gone.Add(Load(id, out hung));
                Change(Db, id, line => line.ColorIndex = 1 + round % 6);
                ApplicationServices.EventList.Forget(new[] { typeof(UnloadReviewTests).Assembly });
            }

            for (int i = 0; i < 5; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            Assert.True(hung > 60, "events hung: " + hung);
            Assert.Equal(0, gone.Count(w => w.IsAlive));
        }
    }
}
