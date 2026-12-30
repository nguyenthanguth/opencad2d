using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;
using Xunit;
using Entity = OpenCAD2D.DatabaseServices.Entity;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// An erased entity can be written since the library of G57 (M34): whatever holds one across ERASE and U, a write either
    /// is refused or is a step U takes back, so that U never brings an entity back changed.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ErasedWriteTests : Drawings
    {
        private ObjectId Erased(out string handle)
        {
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0));
            Document.Database.ModelSpace.AppendEntity(line);
            handle = line.Handle;
            ObjectId id = Db.GetObjectId(false, new Handle(Convert.ToInt64(handle, 16)), 0);
            Session.Feed("REGEN");

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(id, OpenMode.ForWrite).Erase();
                tr.Commit();
            }

            return id;
        }

        private void Colour(ObjectId id, short colour)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            ((Entity)tr.GetObject(id, OpenMode.ForWrite, true)).ColorIndex = colour;
            tr.Commit();
        }

        [Fact]
        public void AnErasedEntity_IsWrittenThroughOpenErasedAlone_AsAutoCad()
        {
            ObjectId id = Erased(out _);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Assert.Equal(
                    ErrorStatus.WasErased,
                    Assert.Throws<Exception>(() => tr.GetObject(id, OpenMode.ForWrite)).ErrorStatus
                );
            }

            Colour(id, 3);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                tr.GetObject(id, OpenMode.ForWrite, true).Erase(false);
                tr.Commit();
            }

            Assert.Equal("+3", Seen(Db, id));
        }

        // AutoCAD 2021 gives the colour before for the write taken back. What a drawing saved for U holds has no erased
        // object, so ours is not brought back with the write: it is as it was, or not brought back at all.
        [Fact]
        public void AWriteToAnErasedEntity_IsNotBroughtBackByU()
        {
            ObjectId id = Erased(out _);
            Colour(id, 3);
            Session.Feed("U");

            try
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                tr.GetObject(id, OpenMode.ForWrite, true).Erase(false);
                tr.Commit();
            }
            catch (Exception) { }

            Assert.NotEqual("+3", Seen(Db, id));
            Session.Feed("U");
            Session.Feed("U");
            Assert.Equal("+256", Seen(Db, id));
        }

        // Erased, or the colour, as a tool reads them: what an erased object holds is seen once it is brought back.
        private static string Seen(DatabaseServices.Database db, ObjectId id)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var entity = (Entity)tr.GetObject(id, OpenMode.ForRead, true);
            return entity.IsErased ? "-" : "+" + entity.ColorIndex;
        }

        // 300 random lives: ERASE, U, REDO and writes through everything that may hold an entity since before its erasure.
        [Fact]
        public void NoWriteOfAHeldEntity_IsBroughtBackByU()
        {
            var faults = new List<string>();
            var tried = new SortedDictionary<string, int>(StringComparer.Ordinal);

            for (int life = 0; life < 300 && faults.Count < 8; life++)
            {
                Live(life, faults, tried);
            }

            Assert.True(faults.Count == 0, string.Join("\n", faults));
            // Each way wrote something, but a wrapper of a transaction that ended, which is never open.
            Assert.Equal(0, tried["wrapper"]);
            Assert.All(tried.Keys.Where(k => k != "wrapper"), k => Assert.True(tried[k] > 0, k));
        }

        private void Live(int life, List<string> faults, SortedDictionary<string, int> tried)
        {
            var random = new Random(life);
            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"));
            var session = new CadCommandSession(document);
            DatabaseServices.Database db = DatabaseServices.Database.Of(document);
            HostApplicationServices.ActiveDocument = () => document;
            HostApplicationServices.SessionOf = d => d == document ? session : null;
            var handles = new string[3];
            var ids = new ObjectId[3];
            var held = new DxfEntity[3];
            var wrappers = new Entity[3];

            for (int i = 0; i < 3; i++)
            {
                var line = new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(1, i, 0));
                document.Database.ModelSpace.AppendEntity(line);
                handles[i] = line.Handle;
                ids[i] = db.GetObjectId(false, new Handle(Convert.ToInt64(line.Handle, 16)), 0);
            }

            session.Feed("REGEN");
            session.Feed("(vl-load-com)");

            for (int i = 0; i < 3; i++)
            {
                held[i] = document.FindEntity(handles[i]);
                session.Feed("(setq l" + i + " (entget (handent \"" + handles[i] + "\")))");
                session.Feed("(setq o" + i + " (vlax-ename->vla-object (handent \"" + handles[i] + "\")))");

                using Transaction tr = db.TransactionManager.StartTransaction();
                wrappers[i] = (Entity)tr.GetObject(ids[i], OpenMode.ForRead);
                tr.Commit();
            }

            string State() => string.Join(" ", ids.Select(id => Seen(db, id)));

            var states = new List<string> { State() };
            int at = 0;
            var log = new List<string>();

            for (int step = 0; step < 14; step++)
            {
                int i = random.Next(3);
                short colour = (short)(1 + step);
                string before = State();
                string action = random.Next(14) switch
                {
                    0 or 1 => "erase",
                    2 => "u",
                    3 => "redo",
                    4 => "openErased",
                    5 => "plain",
                    6 => "entmod",
                    7 => "vla",
                    8 => "properties",
                    9 => "applyEdit",
                    10 => "unerase",
                    11 => "oops",
                    12 => "eraseByTool",
                    _ => "wrapper",
                };

                try
                {
                    switch (action)
                    {
                        case "erase":
                            session.Feed("(command \"_.ERASE\" (handent \"" + handles[i] + "\") \"\")");
                            break;
                        case "u":
                            session.Feed("U");
                            break;
                        case "redo":
                            session.Feed("REDO");
                            break;
                        case "openErased":
                        case "plain":
                            using (Transaction tr = db.TransactionManager.StartTransaction())
                            {
                                var entity = (Entity)tr.GetObject(ids[i], OpenMode.ForWrite, action == "openErased");
                                entity.ColorIndex = colour;
                                tr.Commit();
                            }

                            break;
                        case "eraseByTool":
                            using (Transaction tr = db.TransactionManager.StartTransaction())
                            {
                                tr.GetObject(ids[i], OpenMode.ForWrite).Erase();
                                tr.Commit();
                            }

                            break;
                        case "unerase":
                            using (Transaction tr = db.TransactionManager.StartTransaction())
                            {
                                tr.GetObject(ids[i], OpenMode.ForWrite, true).Erase(false);
                                tr.Commit();
                            }

                            break;
                        case "oops":
                            session.Feed("OOPS");
                            break;
                        case "wrapper":
                            wrappers[i].ColorIndex = colour;
                            break;
                        case "entmod":
                            session.Feed("(entmod (append l" + i + " (list (cons 62 " + colour + "))))");
                            break;
                        case "vla":
                            session.Feed("(vla-put-color o" + i + " " + colour + ")");
                            break;
                        case "properties":
                            CadPropertyEditor.Set(document, new[] { handles[i] }, "Color", colour.ToString());
                            break;
                        case "applyEdit":
                            // A plugin that plans the handle it held and writes the object it held.
                            DxfEntity mine = held[i];
                            document.ApplyEdit(
                                "PLUGIN",
                                new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handles[i]) },
                                _ => mine.ColorIndex = colour
                            );
                            break;
                    }
                }
                catch (Exception)
                {
                    // Refused in AutoCAD's words.
                }
                catch (InvalidOperationException) { }

                string after = State();
                log.Add(action + " " + i + " => " + after);
                tried[action] = tried.GetValueOrDefault(action) + (before == after ? 0 : 1);

                // Forms of AutoLISP typed one after the other are one U: a U goes back to some state before, a REDO
                // forward to some state after. A write that is no step of its own leaves a state that never was.
                if (action == "u")
                {
                    if (after != before && (at = states.LastIndexOf(after, at)) < 0)
                    {
                        faults.Add("life " + life + " U: " + string.Join("; ", log));
                        return;
                    }
                }
                else if (action == "redo")
                {
                    if (after != before && (at = states.IndexOf(after, at)) < 0)
                    {
                        faults.Add("life " + life + " REDO: " + string.Join("; ", log));
                        return;
                    }
                }
                else if (after != before)
                {
                    states.RemoveRange(at + 1, states.Count - at - 1);
                    states.Add(after);
                    at++;
                }
            }

            // Everything taken back comes to the drawing as it was: a write that is no step of its own would be left over.
            for (int k = 0; k < 20; k++)
            {
                session.Feed("U");
            }

            if (State() != states[0])
            {
                faults.Add(
                    "life " + life + " undone: " + State() + " for " + states[0] + "; " + string.Join("; ", log)
                );
            }
        }
    }
}
