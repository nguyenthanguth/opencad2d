using System;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Runtime;
using Application = OpenCAD2D.ApplicationServices.Core.Application;

namespace SampleTool
{
    /// <summary>A tool that sets the working database, as AutoCAD tools that read side drawings do, and says which it finds.</summary>
    public class Working
    {
        private static Database _side;

        private static Database Side => _side ??= new Database(true, true);

        private static Editor Ed => Application.DocumentManager.MdiActiveDocument.Editor;

        private static string Which()
        {
            Database working = HostApplicationServices.WorkingDatabase;
            Database own = Application.DocumentManager.MdiActiveDocument.Database;
            return working == null ? "null"
                : working == own ? "document"
                : working == _side ? "side"
                : "other";
        }

        private static void Say(string where) => Ed.WriteMessage("\n" + where + "=" + Which() + ".");

        [CommandMethod("WDLEAVE")]
        public static void Leave()
        {
            Say("begins");
            HostApplicationServices.WorkingDatabase = Side;
            Say("leaves");
        }

        [CommandMethod("WDREAD")]
        public static void Read() => Say("reads");

        // Sets the drawing back, as most tools do.
        [CommandMethod("WDRESTORE")]
        public static void Restore()
        {
            Database was = HostApplicationServices.WorkingDatabase;
            HostApplicationServices.WorkingDatabase = Side;
            HostApplicationServices.WorkingDatabase = was;
        }

        [CommandMethod("WDNEST")]
        public static void Nest()
        {
            HostApplicationServices.WorkingDatabase = Side;
            Ed.Command("_.WDREAD");
            Say("outer");
            Ed.Command("_.WDLEAVE");
            Say("after");
        }

        [CommandMethod("WDWAIT")]
        public static void Wait()
        {
            HostApplicationServices.WorkingDatabase = Side;
            Ed.GetString("\nWait: ");
            Say("waited");
        }

        [CommandMethod("WDTHREAD")]
        public static void Thread()
        {
            HostApplicationServices.WorkingDatabase = Side;
            string found = null;
            var thread = new System.Threading.Thread(() => found = Which());
            thread.Start();
            thread.Join();
            Ed.WriteMessage("\nthread=" + found + ".");
        }

        [CommandMethod("WDHOOK")]
        public static void Hook() =>
            Application.DocumentManager.MdiActiveDocument.Database.ObjectAppended += (s, e) =>
                Ed.WriteMessage("\nappended.");

        [LispFunction("wdleave")]
        public static void LeaveLisp(ResultBuffer args) => HostApplicationServices.WorkingDatabase = Side;

        [LispFunction("wdread")]
        public static void ReadLisp(ResultBuffer args) => Say("lisp");
    }
}
