using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Application = OpenCAD2D.ApplicationServices.Core.Application;

namespace SampleTool
{
    /// <summary>Commands of the flags and the groups.</summary>
    public class Flags
    {
        private static OpenCAD2D.ApplicationServices.Document Document => Application.DocumentManager.MdiActiveDocument;

        private static void Say(string text) => Document.Editor.WriteMessage("\n" + text);

        private static void Lock(string name) =>
            Say(name + " " + Document.LockMode() + " " + Application.DocumentManager.IsApplicationContext);

        [CommandMethod("M19MODAL")]
        public void Modal() => Lock("modal");

        [CommandMethod("M19SESSION", CommandFlags.Session)]
        public void Session() => Lock("session");

        [CommandMethod("M19XLOCK", CommandFlags.DocExclusiveLock)]
        public void Exclusive() => Lock("exclusive");

        [CommandMethod("M19RLOCK", CommandFlags.DocReadLock)]
        public void Read() => Lock("read");

        [CommandMethod("M19TILE", CommandFlags.NoTileMode)]
        public void NoTile() => Say("tile ran");

        [CommandMethod("M19NOPAPER", CommandFlags.NoPaperSpace)]
        public void NoPaper() => Say("nopaper ran");

        [CommandMethod("M19ONCE", CommandFlags.NoMultiple)]
        public void Once() => Say("once ran " + Document.Editor.GetString("\nWord: ").StringResult);

        [CommandMethod("M19QUIET", CommandFlags.NoHistory)]
        public void Quiet() => Say("quiet ran");

        [CommandMethod("M19OFF", CommandFlags.Undefined)]
        public void Off() => Say("off ran");

        [CommandMethod("M19KEEP", CommandFlags.UsePickSet | CommandFlags.Redraw)]
        public void Keep() => Say("keep " + (Document.Editor.SelectImplied().Value?.Count ?? 0));

        [CommandMethod("M19SHOWN", CommandFlags.Redraw)]
        public void Shown() => Say("shown " + (Document.Editor.SelectImplied().Value?.Count ?? 0));

        [CommandMethod("M19NOMARK", CommandFlags.NoUndoMarker)]
        public void NoMarker()
        {
            Database database = Document.Database;
            using Transaction transaction = database.TransactionManager.StartTransaction();
            var space = (BlockTableRecord)transaction.GetObject(database.CurrentSpaceId, OpenMode.ForWrite);
            var line = new Line(Point3d.Origin, new Point3d(0, 7, 0));
            space.AppendEntity(line);
            transaction.AddNewlyCreatedDBObject(line, true);
            transaction.Commit();
        }

        [CommandMethod("M19GA", "M19SAME", CommandFlags.Modal)]
        public void First() => Say("first ran");

        [CommandMethod("M19GB", "M19SAME", CommandFlags.Modal)]
        public void Second() => Say("second ran");

        [CommandMethod("M19GRP", "ELLIPSE", CommandFlags.Modal)]
        public void Ellipse() => Say("the tool's ellipse");
    }
}
