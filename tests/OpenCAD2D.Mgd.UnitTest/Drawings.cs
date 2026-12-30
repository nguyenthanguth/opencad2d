using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The tests that set the hooks of the active document, run one at a time, and while no other test runs: the tests of
    /// the choosing set the same hooks from a collection of their own.
    /// </summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class DrawingCollection : ICollectionFixture<DrawingCollection.Fonts>
    {
        public const string Name = "Mgd drawings";

        /// <summary>
        /// Before the first drawing: AutoCAD's fonts are hidden where the run asks for it, and no window shows on the screen.
        /// </summary>
        public sealed class Fonts
        {
            public Fonts()
            {
                OpenCAD2D.UnitTest.AutoCadFontsHidden.Register();
                NoWindowsGuard.Install();
            }
        }
    }

    /// <summary>A drawing of a document in memory, with its command line, as the active one.</summary>
    public abstract class Drawings : IDisposable
    {
        protected Drawings()
        {
            Document = CadDocument.From(new DxfDatabase("AC1032"));
            Session = new CadCommandSession(Document);
            Db = DatabaseServices.Database.Of(Document);
            HostApplicationServices.ActiveDocument = () => Document;
            HostApplicationServices.SessionOf = d => d == Document ? Session : null;
        }

        protected CadDocument Document { get; }

        protected CadCommandSession Session { get; }

        protected Database Db { get; }

        public virtual void Dispose()
        {
            HostApplicationServices.ActiveDocument = null;
            HostApplicationServices.SessionOf = null;
            HostApplicationServices.WorkingDatabase = null;
            GC.SuppressFinalize(this);
        }

        // The drawing as it is saved for undo, to compare to the byte.
        protected byte[] State()
        {
            var bytes = new MemoryStream();
            Document.Database.Save(bytes);
            return bytes.ToArray();
        }

        // The same without $HANDSEED: a handle given and taken back is not given again, as after U.
        protected string StateButTheSeed() => ButTheSeed(System.Text.Encoding.Latin1.GetString(State()));

        // What U would give back, without $HANDSEED: a save makes the content of a table and the cell style map of its style,
        // which the drawing does not hold, under new handles once some were given and taken back.
        protected string HeldButTheSeed() => ButTheSeed(CadDrawingFile.StateOf(Document.Database).ToText());

        private static string ButTheSeed(string state)
        {
            string[] lines = state.Split('\n');

            for (int i = 0; i + 2 < lines.Length; i++)
            {
                if (lines[i].Trim() == "$HANDSEED")
                {
                    lines[i + 2] = string.Empty;
                }
            }

            return string.Join("\n", lines);
        }

        protected static BlockTableRecord Space(Transaction tr, Database db, OpenMode mode)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            return (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], mode);
        }

        protected static ObjectId Append(Database db, Entity entity)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            Space(tr, db, OpenMode.ForWrite).AppendEntity(entity);
            tr.AddNewlyCreatedDBObject(entity, true);
            tr.Commit();
            return entity.ObjectId;
        }

        protected static Line NewLine(double y) => new Line(new Point3d(0, y, 0), new Point3d(10, y, 0));

        protected static T Read<T>(Database db, ObjectId id, Func<T, object> read)
            where T : DBObject
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            return (T)tr.GetObject(id, OpenMode.ForRead, true) is T found ? found : null;
        }

        protected static Line Line(Database db, ObjectId id)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            return (Line)tr.GetObject(id, OpenMode.ForRead, true);
        }

        protected static void Change(Database db, ObjectId id, Action<Line> change, bool commit = true)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            change((Line)tr.GetObject(id, OpenMode.ForWrite));

            if (commit)
            {
                tr.Commit();
            }
        }

        protected List<string> Entities() =>
            Document.Database.ModelSpace.Where(e => !e.IsErased).Select(e => e.DxfName).ToList();

        // Runs code as a command of the drawing does. The command keeps what is thrown to itself, so a failed assertion is
        // thrown again here; without this such a test cannot fail.
        protected void Command(Action code)
        {
            ExceptionDispatchInfo thrown = null;
            Session.Start(new CadCommand("TOOL", _ => Run(() =>
                    {
                        try
                        {
                            code();
                        }
                        catch (Exception e)
                        {
                            thrown = ExceptionDispatchInfo.Capture(e);
                            throw;
                        }
                    })));
            thrown?.Throw();
        }

        private static IEnumerable<CadPrompt> Run(Action code)
        {
            code();
            yield break;
        }
    }
}
