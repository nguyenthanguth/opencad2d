using System;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Application = OpenCAD2D.ApplicationServices.Core.Application;

namespace SampleTool
{
    public class App : IExtensionApplication
    {
        public void Initialize() =>
            Application.DocumentManager.MdiActiveDocument?.Editor.WriteMessage("\nSample tool loaded.");

        public void Terminate() => Commands.Terminated++;
    }

    public class Commands
    {
        public static int Terminated;

        /// <summary>The thread the last question returned on, and how often this object ran.</summary>
        public static int LastThread;

        private int _runs;

        private static Editor Ed => Application.DocumentManager.MdiActiveDocument.Editor;

        private static void Say(PromptResult r, object value) =>
            Ed.WriteMessage("\n>>> status=" + r.Status + " string=[" + r.StringResult + "] value=" + value);

        // The source of the aim, namespaces changed.
        [CommandMethod("TT")]
        public void Tt()
        {
            var ed = Application.DocumentManager.MdiActiveDocument.Editor;
            var r = ed.GetPoint("\nFirst point: ");
            LastThread = Environment.CurrentManagedThreadId;

            if (r.Status != PromptStatus.OK)
            {
                Say(r, r.Value);
                return;
            }

            ed.WriteMessage("\nGot {0}", r.Value);
        }

        [CommandMethod("TWO")]
        public void Two()
        {
            var a = Ed.GetPoint("\nA: ");
            Say(a, a.Value);
            var b = Ed.GetPoint("\nB: ");
            Say(b, b.Value);
        }

        [CommandMethod("COUNT")]
        public void Count() => Ed.WriteMessage("\nruns=" + ++_runs);

        [CommandMethod("INNER", CommandFlags.Transparent)]
        public static void Inner()
        {
            var r = Ed.GetString("\nInner: ");
            Say(r, r.StringResult);
        }

        [CommandMethod("BOOM")]
        public static void Boom()
        {
            Ed.GetString("\nThen throw: ");
            throw new InvalidOperationException("boom");
        }

        // Asks again whatever it is told, as a careless tool does.
        [CommandMethod("STUBBORN")]
        public static void Stubborn()
        {
            while (Ed.GetPoint("\nStubborn: ").Status != PromptStatus.OK)
            {
                Ed.WriteMessage("\nAgain.");
            }
        }

        // And one that will not even be stopped by the exception.
        public static volatile bool StopDeaf;

        [CommandMethod("DEAF")]
        public static void Deaf()
        {
            while (!StopDeaf)
            {
                try
                {
                    Ed.GetPoint("\nDeaf: ");
                }
                catch (OperationCanceledException) { }
            }
        }

        [CommandMethod("ALERT1")]
        public static void Alert() => Application.ShowAlertDialog("Careful\nTwo lines");

        // Writes after an await, as a tool that reads a file or a service does.
        [CommandMethod("LATER")]
        public static async void Later()
        {
            Editor ed = Ed;
            await System.Threading.Tasks.Task.Delay(20);
            ed.WriteMessage("\nlater on thread " + (Environment.CurrentManagedThreadId == LastThread));
        }

        // Asks after an await.
        [CommandMethod("LATERASK")]
        public static async void LaterAsk()
        {
            await System.Threading.Tasks.Task.Delay(20);
            var r = Ed.GetPoint("\nLate point: ");
            Say(r, r.Value);
        }

        [CommandMethod("LATERBOOM")]
        public static async void LaterBoom()
        {
            await System.Threading.Tasks.Task.Delay(20);
            throw new InvalidOperationException("late boom");
        }

        public static string Elsewhere;

        // Calls the editor from a thread of its own, and reaches for the drawing there.
        [CommandMethod("ELSEWHERE")]
        public static void FromElsewhere()
        {
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    Ed.WriteMessage("\nfrom elsewhere");
                    Elsewhere = "written";
                }
                catch (System.Exception exception)
                {
                    Elsewhere = exception.GetType().Name + ": " + exception.Message;
                }
            });
            thread.Start();
            thread.Join();
        }

        /// <summary>Shows the tool's modal window: a test gives what its thread does while it is up.</summary>
        public static Action ShowDialog;

        [CommandMethod("DIALOG")]
        public static void Dialog()
        {
            ShowDialog();
            Ed.WriteMessage("\nDialog closed.");
        }

        /// <summary>The button of the tool's window: asks for a point.</summary>
        public static void AskByButton()
        {
            var r = Ed.GetPoint("\nButton point: ");
            Say(r, r.Value);
        }

        [CommandMethod("PICK")]
        public static void Pick()
        {
            var r = Ed.GetKeywords("\nPick", "Alpha", "BEta");
            Say(r, r.StringResult);
        }

        /// <summary>A point, a corner and a jig, each from (0, 0): what dynamic input shows at them is tested.</summary>
        [CommandMethod("BASED")]
        public static void Based()
        {
            var origin = new Point3d(0, 0, 0);
            var next = new PromptPointOptions("\nNext: ") { UseBasePoint = true, BasePoint = origin };
            Say(Ed.GetPoint(next), null);
            Say(Ed.GetCorner("\nOther: ", origin), null);
            Ed.Drag(new Band(new Line(origin, new Point3d(1, 1, 0))));
        }

        /// <summary>Points, corners and a distance from (0, 0), then commands run with PAUSE: what dynamic input shows.</summary>
        [CommandMethod("BASEDMORE")]
        public static void BasedMore()
        {
            var origin = new Point3d(0, 0, 0);
            var wall = new PromptPointOptions("\nCorner of the wall: ") { UseBasePoint = true, BasePoint = origin };
            Say(Ed.GetPoint(wall), null);
            Say(Ed.GetCorner("\nOther: ", origin), null);
            Say(
                Ed.GetDistance(new PromptDistanceOptions("\nHow far: ") { UseBasePoint = true, BasePoint = origin }),
                null
            );
            Ed.Command("_.RECTANG", "1000,1000", Editor.PauseToken);
            Ed.Command("_.LINE", "0,0", Editor.PauseToken, "");
            Ed.Command("_.DIMLINEAR", "0,0", "100,0", Editor.PauseToken);
            Ed.Command("_.CIRCLE", "0,0", Editor.PauseToken);
        }

        // A line from (0, 0) to the cursor.
        private sealed class Band : EntityJig
        {
            private Point3d _end = new Point3d(1, 1, 0);

            public Band(Line line)
                : base(line) { }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                PromptPointResult r = prompts.AcquirePoint(
                    new JigPromptPointOptions("\nEnd: ") { UseBasePoint = true, BasePoint = new Point3d(0, 0, 0) }
                );
                _end = r.Value;
                return r.Status == PromptStatus.OK ? SamplerStatus.OK : SamplerStatus.Cancel;
            }

            protected override bool Update()
            {
                ((Line)Entity).EndPoint = _end;
                return true;
            }
        }

        // A tool whose class cannot be made.
        public class Broken
        {
            public Broken() => throw new InvalidOperationException("no settings file");

            [CommandMethod("BROKEN")]
            public void Run() { }
        }
    }
}
