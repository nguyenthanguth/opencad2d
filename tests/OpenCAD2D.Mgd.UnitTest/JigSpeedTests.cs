using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using Xunit;
using Line = OpenCAD2D.DatabaseServices.Line;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// A block reference of 5,000 objects dragged by a jig: each move of the cursor is a frame, and nothing of the drag is
    /// kept once it is answered.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class JigSpeedTests
    {
        private sealed class Slide : EntityJig
        {
            private Point3d _at;

            public Slide(BlockReference block)
                : base(block) { }

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                _at = prompts.AcquirePoint("\nInsertion point: ").Value;
                return SamplerStatus.OK;
            }

            protected override bool Update()
            {
                ((BlockReference)Entity).Position = _at;
                return true;
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ABlockOfFiveThousandObjects_FollowsTheCursorWithin30MillisecondsAFrame()
        {
            CadCommandSession session = Tool.Session();
            var document = new ApplicationServices.Document(session);
            Database db = DatabaseServices.Database.Of(session.Document);
            HostApplicationServices.WorkingDatabase = db;
            ObjectId definition;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var table = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForWrite);
                var block = new BlockTableRecord { Name = "Many" };
                definition = table.Add(block);
                tr.AddNewlyCreatedDBObject(block, true);

                for (int i = 0; i < 5000; i++)
                {
                    var line = new Line(
                        new Point3d(i % 100, i / 100, 0),
                        new Point3d((i % 100) + 0.8, (i / 100) + 0.6, 0)
                    );
                    block.AppendEntity(line);
                    tr.AddNewlyCreatedDBObject(line, true);
                }

                tr.Commit();
            }

            var frames = new List<double>();
            var held = Run(session, document, definition, frames);
            Tool.Type(session, "5,5");
            Tool.AssertEnded(session);

            for (int i = 0; i < 5; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            string words = "frames " + SpeedGuard.Describe(frames) + ", worst " + frames.Max().ToString("0.0") + " ms";
            Assert.False(held.TryGetTarget(out _), "the jig's entity is kept after the drag; " + words);
            Assert.True(frames.OrderBy(f => f).ElementAt(frames.Count * 9 / 10) < 30.0, words);
            Console.WriteLine(words);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference<BlockReference> Run(
            CadCommandSession session,
            ApplicationServices.Document document,
            ObjectId definition,
            List<double> frames
        )
        {
            WeakReference<BlockReference> held = null;
            session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () =>
                    {
                        var block = new BlockReference(default, definition);
                        held = new WeakReference<BlockReference>(block);
                        document.Editor.Drag(new Slide(block));
                    })));
            session.Feed("Q");

            for (int i = 0; i < 60; i++)
            {
                var clock = Stopwatch.StartNew();
                IReadOnlyList<DisplayItem2> items = session.Prompt.Preview.Items(new GeoPoint2(i, 2 * i));
                double took = clock.Elapsed.TotalMilliseconds;
                Assert.NotEmpty(items);

                // The first builds what the block is drawn by, and compiles.
                if (i > 2)
                {
                    frames.Add(took);
                }
            }

            return held;
        }
    }
}
