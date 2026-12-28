using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Random runs of transactions (nested, committed, aborted, left open), commands, AutoLISP, edits of Core, U and REDO,
    /// against a model that keeps a whole copy of the drawing for each undo step: the drawing to the byte after each, the
    /// selection, the display and what the listeners heard. M02_SEQUENCES says how many runs, M02_SEED the first.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class RandomUndoTests
    {
        [Fact]
        public void RandomRuns_GiveTheDrawingOfTheModel()
        {
            int runs = int.Parse(
                Environment.GetEnvironmentVariable("M02_SEQUENCES") ?? "60",
                CultureInfo.InvariantCulture
            );
            int first = int.Parse(Environment.GetEnvironmentVariable("M02_SEED") ?? "1", CultureInfo.InvariantCulture);
            var failed = new List<string>();

            for (int seed = first; seed < first + runs && failed.Count < 8; seed++)
            {
                using var run = new Run(seed);

                try
                {
                    run.Go();
                }
                catch (System.Exception e)
                {
                    failed.Add(
                        "seed "
                            + seed
                            + ": "
                            + e.GetType().Name
                            + ": "
                            + e.Message.Split('\n')[0]
                            + "\n   "
                            + string.Join(" ", run.Log.TakeLast(80))
                    );
                }
            }

            Assert.True(failed.Count == 0, string.Join("\n", failed));
        }

        private sealed class Level
        {
            public Transaction Transaction;
            public string Snapshot;
            public bool OpenClose;
        }

        private sealed class Run : Drawings
        {
            private readonly Random _random;
            private readonly List<Level> _levels = new List<Level>();
            private readonly List<string> _states = new List<string>();
            private readonly SortedSet<string> _heard = new SortedSet<string>(StringComparer.Ordinal);
            private int _at;
            private CadUndoStep _last;
            private bool _inCommand;
            private int _names;

            public Run(int seed) => _random = new Random(seed);

            public List<string> Log { get; } = new List<string>();

            private DxfDatabase Dxf => Document.Database;

            private List<DxfEntity> Live() => Dxf.ModelSpace.Where(e => !e.IsErased).ToList();

            private T Any<T>(IReadOnlyList<T> of) => of[_random.Next(of.Count)];

            public void Go()
            {
                Command(() =>
                {
                    Append(Db, NewLine(0));
                    Append(Db, NewLine(10));
                    Append(Db, NewLine(20));
                });
                // Before the step of the setting up there is nothing to compare to.
                _states.Add(null);
                _states.Add(StateButTheSeed());
                _last = Document.LastStep;
                _steps.Add(_last);
                _at = 1;
                Resync();
                Document.Changed += (_, e) =>
                {
                    // A nested abort leaves the edit around it open, whose entities are told at its commit.
                    if (e.Kind != CadChangeKind.Edit && !(e.Kind == CadChangeKind.Rollback && Document.IsInGroup))
                    {
                        Resync();
                    }
                };
                Document.ObjectAppended += (_, e) =>
                {
                    Heard(e.Handle);
                    Log.Add("+" + e.Handle);
                };
                Document.ObjectErased += (_, e) =>
                {
                    if (e.Erased)
                    {
                        _heard.Remove(e.Handle);
                    }
                    else
                    {
                        Heard(e.Handle);
                    }
                    Log.Add((e.Erased ? "-" : "~") + e.Handle);
                };

                for (int i = 0; i < 30; i++)
                {
                    if (_levels.Count == 0 && _random.Next(8) == 0)
                    {
                        InCommand();
                    }
                    else
                    {
                        Step();
                    }

                    Check();
                }

                while (_levels.Count > 0)
                {
                    End(_random.Next(2) == 0);
                    Check();
                }

                // Back to the start and forward again.
                while (Document.CanUndo && _at > 1)
                {
                    Undo();
                    Check();
                }

                while (Document.CanRedo)
                {
                    Redo();
                    Check();
                }

                CheckDisplay();
            }

            private void InCommand()
            {
                Log.Add("command{");
                Command(() =>
                {
                    _inCommand = true;
                    int steps = 3 + _random.Next(8);

                    for (int i = 0; i < steps; i++)
                    {
                        Step();
                    }

                    bool leave = _random.Next(6) == 0;

                    while (_levels.Count > 0 && !leave)
                    {
                        End(_random.Next(3) > 0);
                    }
                });
                _inCommand = false;
                Log.Add("}");

                // What is left open is flushed into the command's step: an abort takes back only what comes after.
                Flushed();
            }

            private void Flushed()
            {
                string now = StateButTheSeed();

                foreach (Level level in _levels)
                {
                    level.Snapshot = now;
                }
            }

            private void Step()
            {
                switch (_random.Next(16))
                {
                    case 0:
                    case 1:
                        if (_levels.Count < 3)
                        {
                            Open();
                        }

                        break;
                    case 2:
                        if (_levels.Count > 0)
                        {
                            End(true);
                        }

                        break;
                    case 3:
                        if (_levels.Count > 0)
                        {
                            End(false);
                        }

                        break;
                    case 4:
                    case 5:
                    case 6:
                    case 7:
                    case 8:
                        if (_levels.Count == 0)
                        {
                            Open();
                        }

                        Write();
                        break;
                    case 9:
                        CoreEdit();
                        break;
                    case 10:
                        if (!_inCommand)
                        {
                            Undo();
                        }

                        break;
                    case 11:
                        if (!_inCommand)
                        {
                            Redo();
                        }

                        break;
                    case 12:
                        if (!_inCommand && _levels.Count == 0)
                        {
                            Lisp();
                        }

                        break;
                    case 13:
                        Select();
                        break;
                    case 14:
                        if (_levels.Count == 0)
                        {
                            ByItself();
                        }

                        break;
                    default:
                        Write();
                        break;
                }
            }

            private void Open()
            {
                bool openClose = _random.Next(5) == 0;
                Log.Add(openClose ? "openclose" : "start");
                string now = StateButTheSeed();
                Transaction made = openClose
                    ? Db.TransactionManager.StartOpenCloseTransaction()
                    : Db.TransactionManager.StartTransaction();
                _levels.Add(
                    new Level
                    {
                        Transaction = made,
                        Snapshot = now,
                        OpenClose = openClose,
                    }
                );
            }

            private void End(bool commit)
            {
                Level level = _levels[_levels.Count - 1];
                _levels.RemoveAt(_levels.Count - 1);
                Log.Add(commit ? "commit" : "abort");

                if (commit)
                {
                    level.Transaction.Commit();
                    level.Transaction.Dispose();
                }
                else
                {
                    if (_random.Next(2) == 0)
                    {
                        level.Transaction.Abort();
                    }

                    level.Transaction.Dispose();
                    Assert.True(level.Snapshot == StateButTheSeed(), "abort did not give the drawing back");
                }
            }

            // An edit that is not in the reach of the open levels moves what their aborts give back.
            private void Outside(Action edit)
            {
                bool apart = !Document.IsInGroup;
                edit();

                if (apart)
                {
                    Flushed();
                }
            }

            private void CoreEdit()
            {
                Outside(() =>
                {
                    List<DxfEntity> live = Live();
                    int what = _random.Next(3);
                    Log.Add("apply" + what);

                    if (what == 0 || live.Count == 0)
                    {
                        Document.ApplyEdit("LINE", null, s =>
                            s.Append(
                                Document.ModelSpace,
                                new DxfLine(new GeoPoint3(0, -++_names, 0), new GeoPoint3(5, -_names, 0))
                            )
                        );
                    }
                    else
                    {
                        DxfEntity picked = Any(live);
                        var kind = what == 1 ? CadEditRecordKind.Erased : CadEditRecordKind.PropertyChanged;
                        Document.ApplyEdit("E", new[] { new CadEditRecord(kind, picked.Handle) }, _ =>
                        {
                            if (what == 1)
                            {
                                // As a command does with what it erases.
                                Document.Selection.Remove(new[] { picked.Handle });
                                picked.Erase();
                            }
                            else
                            {
                                picked.ColorIndex = 1 + _random.Next(6);
                            }
                        });
                    }
                });
            }

            private void Lisp()
            {
                Log.Add("lisp");
                Session.Feed("(entmake '((0 . \"LINE\") (10 1.0 " + ++_names + ".0 0.0) (11 2.0 2.0 0.0)))");
            }

            private void Undo()
            {
                bool could = Document.Undo();
                Log.Add(could ? "U" : "(u)");

                if (!could)
                {
                    return;
                }

                // One U takes a step and those joined to it.
                _at = Math.Max(0, StepsBefore());
                _last = Document.LastStep;
                Assert.True(_states[_at] == null || _states[_at] == StateButTheSeed(), "U");
                Flushed();
            }

            private void Redo()
            {
                bool could = Document.Redo();
                Log.Add(could ? "REDO" : "(redo)");

                if (!could)
                {
                    return;
                }

                _at = StepsBefore();
                _last = Document.LastStep;
                Assert.True(_states[_at] == null || _states[_at] == StateButTheSeed(), "REDO");
                Flushed();
            }

            // The place of the model that the step now last stands at.
            private readonly List<CadUndoStep> _steps = new List<CadUndoStep>();

            private int StepsBefore() => Document.LastStep == null ? 0 : _steps.IndexOf(Document.LastStep) + 1;

            private void Note()
            {
                if (_levels.Count > 0 && Document.IsInGroup)
                {
                    return;
                }

                if (_inCommand || Document.IsInGroup)
                {
                    return;
                }

                CadUndoStep last = Document.LastStep;

                if (ReferenceEquals(last, _last))
                {
                    Assert.True(
                        _states[_at] == null || _states[_at] == StateButTheSeed(),
                        "the drawing changed with no step made"
                    );
                    return;
                }

                _states.RemoveRange(_at + 1, _states.Count - _at - 1);
                _steps.RemoveRange(_at, _steps.Count - _at);
                _states.Add(StateButTheSeed());
                _steps.Add(last);
                _at++;
                _last = last;
            }

            private void Check()
            {
                Note();

                if (_levels.Count > 0 || Document.IsInGroup)
                {
                    return;
                }

                var live = new SortedSet<string>(Live().Select(e => e.Handle), StringComparer.Ordinal);
                Assert.True(
                    live.SetEquals(_heard),
                    "listeners: drawing " + string.Join(",", live) + " heard " + string.Join(",", _heard)
                );

                foreach (string handle in Document.Selection.Handles)
                {
                    Assert.True(live.Contains(handle), "selected " + handle + " is not there");
                }

                if (_random.Next(6) == 0)
                {
                    CheckDisplay();
                }
            }

            private void CheckDisplay()
            {
                var bytes = new MemoryStream(State());
                CadDocument fresh = CadDocument.From(DxfDatabase.Open(bytes));
                Assert.Equal(Drawn(fresh), Drawn(Document));
            }

            private static string Drawn(CadDocument document)
            {
                PickIndex index = document.GetPickIndex(document.ModelSpace);
                var said = new List<string>(
                    document
                        .GetDisplay(document.ModelSpace)
                        .Items.Select(i => i.Handle + "/" + i.Layer + "/" + i.Style.GetHashCode())
                );

                foreach (DxfLine line in document.Database.ModelSpace.OfType<DxfLine>().Where(l => !l.IsErased))
                {
                    GeoPoint3 a = line.StartPoint;
                    GeoPoint3 b = line.EndPoint;
                    bool picked = index.Pick((a.X + b.X) / 2, (a.Y + b.Y) / 2, 0.001).Contains(line.Handle);
                    said.Add(line.Handle + (picked ? "+" : "-"));
                }

                said.Sort(StringComparer.Ordinal);
                return string.Join(" ", said.Select(s => s.Contains('/') ? s.Substring(0, s.LastIndexOf('/')) : s));
            }

            // Entities of block definitions are told too; the model keeps model space alone.
            private void Heard(string handle)
            {
                if (!Dxf.TryGetObject(handle, out DxfDBObject found) || found.OwnerHandle == Dxf.ModelSpace.Handle)
                {
                    _heard.Add(handle);
                }
            }

            private void Resync()
            {
                _heard.Clear();
                _heard.UnionWith(Live().Select(e => e.Handle));
            }

            private void Select()
            {
                List<DxfEntity> live = Live();

                if (live.Count > 0)
                {
                    Log.Add("select");
                    Document.Selection.Set(new[] { Any(live).Handle, Any(live).Handle });
                }
            }

            private void ByItself()
            {
                List<DxfEntity> lines = Live().Where(e => e is DxfLine).ToList();

                if (lines.Count == 0)
                {
                    return;
                }

                ulong handle = ulong.Parse(Any(lines).Handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                var found = Db.GetObjectId(false, new DatabaseServices.Handle((long)handle), 0);
                string before = StateButTheSeed();
                var line = (Line)found.Open(OpenMode.ForWrite, false, true);
                line.EndPoint = new Point3d(_random.Next(100), _random.Next(100), 0);

                if (_random.Next(2) == 0)
                {
                    Log.Add("open-close");
                    line.Close();
                }
                else
                {
                    Log.Add("open-cancel");
                    line.Cancel();
                    Assert.True(before == StateButTheSeed(), "cancel");
                }
            }

            private void Write()
            {
                if (_levels.Count == 0)
                {
                    return;
                }

                Transaction tr = _levels[_levels.Count - 1].Transaction;
                List<DxfEntity> live = Live();
                int what = _random.Next(12);
                Log.Add("w" + what);

                try
                {
                    switch (what)
                    {
                        case 0:
                        {
                            var made = new Line(new Point3d(0, -++_names, 0), new Point3d(7, -_names, 0));
                            Space(tr, Db, OpenMode.ForWrite).AppendEntity(made);
                            tr.AddNewlyCreatedDBObject(made, true);
                            break;
                        }

                        case 1:
                        {
                            var made = new DBText
                            {
                                TextString = "t" + ++_names,
                                Position = new Point3d(0, -_names, 0),
                                Height = 2,
                            };
                            Space(tr, Db, OpenMode.ForWrite).AppendEntity(made);
                            tr.AddNewlyCreatedDBObject(made, true);
                            break;
                        }

                        case 2:
                        case 3:
                        case 4:
                            if (live.Count > 0)
                            {
                                var entity = (Entity)tr.GetObject(Id(Any(live).Handle), OpenMode.ForWrite, false, true);

                                if (what == 2)
                                {
                                    entity.Erase();
                                }
                                else if (what == 3)
                                {
                                    entity.ColorIndex = 1 + _random.Next(6);
                                }
                                else if (entity is Line line)
                                {
                                    line.StartPoint = new Point3d(_random.Next(100), _random.Next(100), 0);
                                }
                            }

                            break;
                        case 5:
                        {
                            List<DxfEntity> erased = Dxf.ModelSpace.Where(e => e.IsErased).ToList();

                            if (erased.Count > 0)
                            {
                                try
                                {
                                    tr.GetObject(Id(Any(erased).Handle), OpenMode.ForWrite, true, true).Erase(false);
                                }
                                catch (Exception e)
                                    when (e.ErrorStatus == OpenCAD2D.Runtime.ErrorStatus.NotImplementedYet) { }
                            }

                            break;
                        }

                        case 6:
                        {
                            var table = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForWrite);
                            var layer = new LayerTableRecord { Name = "L" + ++_names };
                            table.Add(layer);
                            tr.AddNewlyCreatedDBObject(layer, true);

                            if (_random.Next(2) == 0 && live.Count > 0)
                            {
                                ((Entity)tr.GetObject(Id(Any(live).Handle), OpenMode.ForWrite, false, true)).Layer =
                                    layer.Name;
                            }

                            if (_random.Next(3) == 0)
                            {
                                Db.Clayer = layer.ObjectId;
                            }

                            break;
                        }

                        case 7:
                        {
                            var table = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForRead);
                            List<ObjectId> layers = table.Cast<ObjectId>().ToList();
                            var layer = (LayerTableRecord)tr.GetObject(Any(layers), OpenMode.ForWrite);

                            if (_random.Next(2) == 0)
                            {
                                layer.IsOff = !layer.IsOff;
                            }
                            else if (layer.Name != "0")
                            {
                                layer.Name = "R" + ++_names;
                            }

                            break;
                        }

                        case 8:
                        {
                            var table = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
                            var block = new BlockTableRecord { Name = "B" + ++_names };
                            table.Add(block);
                            tr.AddNewlyCreatedDBObject(block, true);
                            var inside = NewLine(1);
                            block.AppendEntity(inside);
                            tr.AddNewlyCreatedDBObject(inside, true);
                            block.Origin = new Point3d(1, 1, 0);
                            break;
                        }

                        case 9:
                        {
                            var table = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForRead);
                            List<BlockTableRecord> blocks = table
                                .Cast<ObjectId>()
                                .Select(i => (BlockTableRecord)tr.GetObject(i, OpenMode.ForRead))
                                .Where(b => !b.Name.StartsWith('*'))
                                .ToList();

                            if (blocks.Count > 0)
                            {
                                BlockTableRecord block = Any(blocks);
                                block.UpgradeOpen();
                                var inside = NewLine(2);
                                block.AppendEntity(inside);
                                tr.AddNewlyCreatedDBObject(inside, true);
                            }

                            break;
                        }

                        case 10:
                            if (live.Count > 0)
                            {
                                var entity = (Entity)tr.GetObject(Id(Any(live).Handle), OpenMode.ForWrite, false, true);
                                entity.Visible = !entity.Visible;
                            }

                            break;
                        default:
                            if (live.Count > 0)
                            {
                                tr.GetObject(Id(Any(live).Handle), OpenMode.ForRead);
                            }

                            break;
                    }
                }
                catch (InvalidOperationException e) when (e.Message.Contains("taken back")) { }
            }

            private ObjectId Id(string handle) =>
                Db.GetObjectId(
                    false,
                    new DatabaseServices.Handle(
                        long.Parse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                    ),
                    0
                );
        }
    }
}
