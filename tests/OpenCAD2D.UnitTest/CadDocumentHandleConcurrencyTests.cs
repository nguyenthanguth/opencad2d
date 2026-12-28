using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Concurrency checks for <see cref="CadDocument"/> handle lookups (<see cref="CadDocument.FindEntity"/>,
    /// <see cref="CadDocument.FindSpace"/>, <see cref="CadDocument.FindKept"/> and <see cref="CadDocument.TryPeekKept"/>)
    /// while edits, handle invalidation, REGEN and undo/redo run on another thread.
    /// </summary>
    public sealed class CadDocumentHandleConcurrencyTests
    {
        private static CadDocument MakeDocument(int initialLines, out List<string> handles)
        {
            var db = new DxfDatabase("AC1027");
            handles = new List<string>(initialLines);

            for (int i = 0; i < initialLines; i++)
            {
                var line = new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0));
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            return CadDocument.From(db, "concurrent-handles.dxf");
        }

        // A deadlock fails the test after a minute instead of hanging the run.
        private static async Task WithinAMinute(Task all)
        {
            Assert.Same(all, await Task.WhenAny(all, Task.Delay(TimeSpan.FromMinutes(1))));
            await all;
        }

        [Fact]
        public async Task ConcurrentFindEntityAndFindSpaceWhileUiEditsAndInvalidates_NeverThrowsOrLosesBaseHandles()
        {
            CadDocument document = MakeDocument(200, out List<string> baseHandles);
            var errors = new ConcurrentQueue<Exception>();
            var start = new ManualResetEventSlim(false);
            int editing = 1;

            Task writer = OwnThread.Run(() =>
            {
                start.Wait();

                try
                {
                    for (int step = 0; step < 80; step++)
                    {
                        double y = 1000 + step;
                        CadEditResult added = document.ApplyEdit("ADD", null, s =>
                            s.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(10, y, 0)))
                        );
                        Assert.True(added.Succeeded, added.Message);

                        if ((step & 3) == 0)
                        {
                            document.InvalidateHandles();
                        }
                        else if ((step & 7) == 2)
                        {
                            // A non-layer-look table edit drops the handle index inside KeepHandlesLocked and runs AddNewSpaces.
                            CadEditResult tableEdit = document.ApplyEdit(
                                "TABLE",
                                new[]
                                {
                                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Style", null, "S" + step),
                                },
                                _ => { }
                            );
                            Assert.True(tableEdit.Succeeded, tableEdit.Message);
                        }
                        else if ((step & 7) == 5)
                        {
                            document.Regen();
                        }
                        else if ((step & 15) == 11)
                        {
                            Assert.True(document.Undo());
                            Assert.True(document.Redo());
                        }
                    }
                }
                catch (Exception ex)
                {
                    errors.Enqueue(ex);
                }
                finally
                {
                    Volatile.Write(ref editing, 0);
                }
            });

            var readers = new Task[4];

            for (int r = 0; r < readers.Length; r++)
            {
                int seed = r;
                readers[r] = OwnThread.Run(() =>
                {
                    start.Wait();

                    try
                    {
                        int i = seed;

                        while (Volatile.Read(ref editing) != 0)
                        {
                            string handle = baseHandles[i % baseHandles.Count];
                            DxfEntity entity = document.FindEntity(handle);

                            if (entity == null)
                            {
                                throw new InvalidOperationException(
                                    "Base handle " + handle + " disappeared during edit."
                                );
                            }

                            CadSpace space = document.FindSpace(handle);

                            if (!ReferenceEquals(space, document.ModelSpace))
                            {
                                throw new InvalidOperationException("Base handle " + handle + " lost its ModelSpace.");
                            }

                            DxfEntity kept = document.FindKept(handle);

                            if (kept == null)
                            {
                                throw new InvalidOperationException("FindKept lost base handle " + handle + ".");
                            }

                            document.TryPeekKept(handle, out _);
                            i++;
                        }
                    }
                    catch (Exception ex)
                    {
                        errors.Enqueue(ex);
                    }
                });
            }

            start.Set();
            await WithinAMinute(Task.WhenAll(writer, readers[0], readers[1], readers[2], readers[3]));

            Assert.Empty(errors);
        }

        [Fact]
        public async Task ConcurrentFirstIndexHandlesAcrossThreads_NeverThrowsOrMissesEntities()
        {
            for (int round = 0; round < 30; round++)
            {
                CadDocument document = MakeDocument(300, out List<string> handles);
                var errors = new ConcurrentQueue<Exception>();
                var start = new ManualResetEventSlim(false);
                var tasks = new Task[6];

                for (int t = 0; t < tasks.Length; t++)
                {
                    int index = t;
                    tasks[t] = OwnThread.Run(() =>
                    {
                        start.Wait();

                        try
                        {
                            for (int k = index; k < handles.Count; k += tasks.Length)
                            {
                                string handle = handles[k];

                                if (document.FindEntity(handle) == null)
                                {
                                    throw new InvalidOperationException(
                                        "Missing handle " + handle + " on round " + round
                                    );
                                }

                                if (!ReferenceEquals(document.FindSpace(handle), document.ModelSpace))
                                {
                                    throw new InvalidOperationException(
                                        "Missing space for " + handle + " on round " + round
                                    );
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            errors.Enqueue(ex);
                        }
                    });
                }

                start.Set();
                await WithinAMinute(Task.WhenAll(tasks));
                Assert.Empty(errors);
            }
        }
    }
}
