using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The layouts the display keeps for its MTEXTs (<see cref="CadDocument.KeptLayoutCount"/>) are keyed by the MTEXT object,
    /// so a drawing an undo or a redo replaced must not stay alive for them: on a drawing of 309,000 entities each (move, undo)
    /// cycle left 657 MB behind until two REGENs.
    /// </summary>
    public class KeptLayoutsAfterUndoTests
    {
        private static CadDocument WithMText(int count, out string[] handles)
        {
            var db = new DxfDatabase("AC1027");
            var made = new List<string>();

            for (int i = 0; i < count; i++)
            {
                var text = new DxfMText
                {
                    Location = new GeoPoint3(i * 50.0, 0, 0),
                    TextHeight = 2.5,
                    Width = 40.0,
                    Contents = "Note line one\\Pline two #" + i,
                };
                db.ModelSpace.AppendEntity(text);
                made.Add(text.Handle);
            }

            handles = made.ToArray();

            return CadDocument.From(db, "kept.dxf");
        }

        private static void Move(CadDocument document, string[] handles)
        {
            Assert.True(
                document
                    .ApplyEdit(
                        "MOVE",
                        handles.Select(h => new CadEditRecord(CadEditRecordKind.Transformed, h)).ToArray(),
                        s =>
                        {
                            foreach (string handle in handles)
                            {
                                s.Document.FindEntity(handle)
                                    .TransformBy(GeoTransform3.Translation(new GeoVector3(1, 0, 0)));
                            }
                        }
                    )
                    .Succeeded
            );
        }

        /// <summary>Moves the MTEXTs, draws and undoes <paramref name="cycles"/> times; returns the drawings each undo replaced.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static List<WeakReference> Cycle(CadDocument document, string[] handles, int cycles)
        {
            var replaced = new List<WeakReference>();

            for (int i = 0; i < cycles; i++)
            {
                Move(document, handles);
                Assert.True(document.GetDisplay(document.ModelSpace).Count > 0);
                replaced.Add(new WeakReference(document.Database));
                Assert.True(document.Undo());
                Assert.True(document.GetDisplay(document.ModelSpace).Count > 0);
            }

            return replaced;
        }

        [Fact]
        public void TheDrawingsAnUndoReplaced_AreCollectable_NotHeldByTheLayoutsKeptForTheirMTexts()
        {
            CadDocument document = WithMText(20, out string[] handles);
            List<WeakReference> replaced = Cycle(document, handles, 6);

            for (int i = 0; i < 4; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            int alive = replaced.Count(r => r.IsAlive);
            GC.KeepAlive(document);

            // The drawings read ahead for the next undo and redo may still be held: two at most.
            Assert.True(alive <= 2, alive + " of " + replaced.Count + " drawings an undo replaced are still alive");
        }

        [Fact]
        public void AnMTextDrawnAgainInTheSameDrawing_KeepsItsLayout()
        {
            CadDocument document = WithMText(20, out string[] handles);
            Assert.True(document.GetDisplay(document.ModelSpace).Count > 0);
            Assert.Equal(20, document.KeptLayoutCount);

            Move(document, handles);
            Assert.True(document.GetDisplay(document.ModelSpace).Count > 0);
            Assert.Equal(20, document.KeptLayoutCount);
        }
    }
}
