using System;
using OpenCAD2D.ApplicationServices;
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
        [CommandMethod("DEAF")]
        public static void Deaf()
        {
            while (true)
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
    }
}
