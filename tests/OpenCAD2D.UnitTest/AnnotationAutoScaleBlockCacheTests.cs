using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// CANNOSCALE with ANNOAUTOSCALE on gives the annotative objects of model space the scale. An INSERT is annotative as its
    /// block is, and the answer costs a look at the block's extended data and at the dynamic block it stands for, so a plan of
    /// thousands of INSERTs of a few blocks asks it once for each block, and every INSERT gets the scale it got when each was
    /// asked alone.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class AnnotationAutoScaleBlockCacheTests
    {
        private readonly ITestOutputHelper _output;

        public AnnotationAutoScaleBlockCacheTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>The INSERTs of a plan, by the kind of block each places.</summary>
        private sealed class Plan
        {
            public CadDocument Document;
            public List<string> Annotative = new List<string>();
            public List<string> Plain = new List<string>();
            public List<string> PlainWithAnnotativeAttribute = new List<string>();
            public List<string> DynamicAnnotative = new List<string>();
            public List<string> DynamicAnnotativeCopies = new List<string>();
            public List<string> DynamicPlain = new List<string>();
            public List<string> DynamicPlainCopies = new List<string>();
            public List<string> AnnotativeErased = new List<string>();
            public List<string> AnnotativeOnLockedLayer = new List<string>();
            public string AnnotativeText;
            public string PlainLine;
        }

        private static DxfBlockTableRecord DynamicPanel(DxfDatabase db, string name)
        {
            var block = new DxfBlockTableRecord { Name = name, Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            DxfLine[] lines =
            {
                new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(0, 0, 0)),
            };

            foreach (DxfLine line in lines)
            {
                block.AppendEntity(line);
            }

            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                "Overall width",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -20,
                DxfBlockParameterValueSet.List(new[] { 100.0, 150, 200 })
            );
            block.AddStretchAction(width, new GeoPoint2(90, -10), new GeoPoint2(110, 60), lines.Take(3));
            return block;
        }

        /// <summary>
        /// A plan of <paramref name="each"/> INSERTs of each of: an annotative block, a plain one, a plain one with an annotative
        /// attribute definition, a dynamic block whose base is annotative, and a dynamic block whose base is plain; the first
        /// <paramref name="widths"/> of each dynamic block set to a Width, which makes them place an anonymous *U block. Besides,
        /// an annotative INSERT erased, one on a locked layer, an annotative TEXT and a plain LINE. Scales 1:1, 1:50 and 1:100.
        /// </summary>
        private static Plan Build(int each, int widths, int fillers = 0)
        {
            var db = new DxfDatabase("AC1032");
            DxfObjectContextCollection scales = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");

            foreach (double d in new[] { 1.0, 50.0, 100.0 })
            {
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:" + d.ToString("0"),
                        PaperUnits = 1,
                        DrawingUnits = d,
                    }
                );
            }

            db.Cannoscale = "1:1";
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });

            var anno = new DxfBlockTableRecord { Name = "OC_ANNO" };
            db.BlockTable.Add(anno);
            anno.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            anno.Annotative = DxfAnnotativeStates.True;

            var plain = new DxfBlockTableRecord { Name = "OC_PLAIN" };
            db.BlockTable.Add(plain);
            plain.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 5, 0)));

            var withAttribute = new DxfBlockTableRecord { Name = "OC_PLAINATT" };
            db.BlockTable.Add(withAttribute);
            withAttribute.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 8, 0)));
            var definition = new DxfAttributeDefinition(new GeoPoint3(1, 1, 0), "P1", "TAG", "Tag", null);
            withAttribute.AppendEntity(definition);
            definition.Annotative = DxfAnnotativeStates.True;

            DxfBlockTableRecord dynamicAnnotative = DynamicPanel(db, "OC_DYNANNO");
            dynamicAnnotative.Annotative = DxfAnnotativeStates.True;
            DxfBlockTableRecord dynamicPlain = DynamicPanel(db, "OC_DYNPLAIN");

            for (int i = 0; i < fillers; i++)
            {
                var filler = new DxfBlockTableRecord { Name = "OC_FILL" + i };
                db.BlockTable.Add(filler);
                filler.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(i + 1, 1, 0)));
            }

            foreach (DxfBlockTableRecord block in new[] { anno, plain, withAttribute })
            {
                var notes = new List<DxfTypedValue> { new DxfTypedValue(1001, "OC_NOTES") };

                for (int i = 0; i < 400; i++)
                {
                    notes.Add(new DxfTypedValue(1000, "note " + i));
                }

                block.XData = notes;
                block.CreateExtensionDictionary();
                block.ExtensionDictionary.SetAt(
                    "OC_NOTE",
                    new DxfXrecord { Data = new[] { new DxfTypedValue(1, "x") } }
                );
            }

            var plan = new Plan();
            var dynamicSet = new List<string>();

            for (int i = 0; i < each; i++)
            {
                double x = (i % 100) * 300.0;
                double y = (i / 100) * 300.0;
                DxfBlockReference Put(DxfBlockTableRecord block, double dy, List<string> into)
                {
                    var insert = new DxfBlockReference(new GeoPoint3(x, y + dy, 0), block);
                    db.ModelSpace.AppendEntity(insert);
                    into.Add(insert.Handle);
                    return insert;
                }

                Put(anno, 0, plan.Annotative);
                Put(plain, 100000, plan.Plain);
                Put(withAttribute, 200000, plan.PlainWithAnnotativeAttribute);
                Put(dynamicAnnotative, 300000, plan.DynamicAnnotative);
                Put(dynamicPlain, 400000, plan.DynamicPlain);
            }

            var erased = new DxfBlockReference(new GeoPoint3(-500, 0, 0), anno);
            db.ModelSpace.AppendEntity(erased);
            plan.AnnotativeErased.Add(erased.Handle);
            erased.Erase();

            var locked = new DxfBlockReference(new GeoPoint3(-500, 500, 0), anno) { Layer = "LOCKED" };
            db.ModelSpace.AppendEntity(locked);
            plan.AnnotativeOnLockedLayer.Add(locked.Handle);

            var text = new DxfDBText
            {
                Position = new GeoPoint3(-500, 1000, 0),
                TextString = "NOTE",
                Height = 2.5,
            };
            db.ModelSpace.AppendEntity(text);
            text.Annotative = DxfAnnotativeStates.True;
            plan.AnnotativeText = text.Handle;

            var line = new DxfLine(new GeoPoint3(-500, 1500, 0), new GeoPoint3(-400, 1500, 0));
            db.ModelSpace.AppendEntity(line);
            plan.PlainLine = line.Handle;

            plan.Document = CadDocument.From(db, "plan.dxf");

            for (int i = 0; i < widths && i < each; i++)
            {
                Assert.True(
                    CadDynamicBlocks
                        .SetProperty(plan.Document, new[] { plan.DynamicAnnotative[i] }, "Width", "150")
                        .Succeeded
                );
                Assert.True(
                    CadDynamicBlocks
                        .SetProperty(plan.Document, new[] { plan.DynamicPlain[i] }, "Width", "200")
                        .Succeeded
                );
                plan.DynamicAnnotativeCopies.Add(plan.DynamicAnnotative[i]);
                plan.DynamicPlainCopies.Add(plan.DynamicPlain[i]);
            }

            plan.DynamicAnnotative.RemoveRange(0, plan.DynamicAnnotativeCopies.Count);
            plan.DynamicPlain.RemoveRange(0, plan.DynamicPlainCopies.Count);
            return plan;
        }

        private static DxfEntity Find(Plan plan, string handle) =>
            plan.Document.Database.ModelSpace.First(e => string.Equals(e.Handle, handle, StringComparison.Ordinal));

        private static bool Has(Plan plan, string handle, string scaleName)
        {
            DxfAnnotationScale scale = CadCommands.ScaleNamed(plan.Document.Database, scaleName);
            return Find(plan, handle).HasContext(scale);
        }

        /// <summary>
        /// An MD5 of what each object of model space holds, in its order: its handle, its name and the names of its annotation
        /// scales. (The text of the drawing is not the same from one run to the next, for the GUIDs it writes.)
        /// </summary>
        private static string Digest(DxfDatabase db)
        {
            var text = new StringBuilder();

            foreach (DxfEntity entity in db.ModelSpace)
            {
                text.Append(entity.Handle).Append(' ').Append(entity.GetType().Name).Append(':');

                foreach (string name in entity.GetContexts().Select(c => c.Name))
                {
                    text.Append(' ').Append(name);
                }

                text.Append('\n');
            }

            using (MD5 md5 = MD5.Create())
            {
                return BitConverter
                    .ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(text.ToString())))
                    .Replace("-", string.Empty);
            }
        }

        [Fact]
        public void An_annotative_block_and_a_dynamic_block_with_an_annotative_base_get_the_scale_a_plain_one_does_not()
        {
            Plan plan = Build(4, 2);
            Assert.Equal(2, plan.DynamicAnnotativeCopies.Count);
            Assert.StartsWith(
                "*U",
                ((DxfBlockReference)Find(plan, plan.DynamicAnnotativeCopies[0])).Name,
                StringComparison.Ordinal
            );
            Assert.StartsWith(
                "*U",
                ((DxfBlockReference)Find(plan, plan.DynamicPlainCopies[0])).Name,
                StringComparison.Ordinal
            );

            int given = CadAnnotationScale.Set(plan.Document.Database, "1:50", 4);

            // 4 + 2 + 2 INSERTs of the annotative blocks (4 annotative, 2 still on the dynamic base, 2 *U copies), the one on
            // the locked layer (taken, as ANNOAUTOSCALE 4 takes all), and the text. Not the erased one, not the plain blocks.
            Assert.Equal(4 + 2 + 2 + 1 + 1, given);
            Assert.All(plan.Annotative, h => Assert.True(Has(plan, h, "1:50")));
            Assert.All(plan.DynamicAnnotative, h => Assert.True(Has(plan, h, "1:50")));
            Assert.All(plan.DynamicAnnotativeCopies, h => Assert.True(Has(plan, h, "1:50")));
            Assert.All(plan.AnnotativeOnLockedLayer, h => Assert.True(Has(plan, h, "1:50")));
            Assert.True(Has(plan, plan.AnnotativeText, "1:50"));
            Assert.All(plan.Plain, h => Assert.False(Has(plan, h, "1:50")));
            Assert.All(plan.PlainWithAnnotativeAttribute, h => Assert.False(Has(plan, h, "1:50")));
            Assert.All(plan.DynamicPlain, h => Assert.False(Has(plan, h, "1:50")));
            Assert.All(plan.DynamicPlainCopies, h => Assert.False(Has(plan, h, "1:50")));
            Assert.False(Has(plan, plan.PlainLine, "1:50"));
        }

        [Fact]
        public void A_locked_layer_is_left_where_ANNOAUTOSCALE_leaves_it_and_an_INSERT_that_has_the_scale_is_left_alone()
        {
            Plan plan = Build(3, 1);
            DxfDatabase db = plan.Document.Database;

            Assert.Equal(3 + 3 + 1, CadAnnotationScale.Set(db, "1:100", 1));

            // ANNOAUTOSCALE 1 leaves the locked layer's INSERT out; the second run gives nothing, all hold 1:100 already.
            Assert.False(Has(plan, plan.AnnotativeOnLockedLayer[0], "1:100"));
            Assert.Equal(0, CadAnnotationScale.Set(db, "1:100", 1));
            Assert.Equal(1, CadAnnotationScale.Set(db, "1:100", 4));
            Assert.True(Has(plan, plan.AnnotativeOnLockedLayer[0], "1:100"));
        }

        [Fact]
        public void Every_INSERT_gets_the_scale_it_gets_when_each_is_asked_alone()
        {
            Plan plan = Build(12, 3);
            DxfDatabase db = plan.Document.Database;
            DxfAnnotationScale scale = CadCommands.ScaleNamed(db, "1:50");

            // The oracle: the answer of each entity's own Annotative, with no cache.
            List<string> expected = db
                .ModelSpace.Where(e => !e.IsErased && e.Annotative == DxfAnnotativeStates.True)
                .Select(e => e.Handle)
                .OrderBy(h => h, StringComparer.Ordinal)
                .ToList();

            int given = CadAnnotationScale.Set(db, "1:50", 4);

            List<string> got = db
                .ModelSpace.Where(e => !e.IsErased && e.HasContext(scale))
                .Select(e => e.Handle)
                .OrderBy(h => h, StringComparer.Ordinal)
                .ToList();
            Assert.Equal(expected, got);
            Assert.Equal(expected.Count, given);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void A_plan_of_thousands_of_INSERTs_is_given_the_scale_without_asking_each_INSERT_its_block()
        {
            Plan plan = Build(1500, 5, 3000);
            DxfDatabase db = plan.Document.Database;
            List<DxfEntity> entities = db.ModelSpace.ToList();

            // The cost the loop had: each INSERT asked its own Annotative.
            var alone = Stopwatch.StartNew();
            int annotative = 0;

            foreach (DxfEntity entity in entities)
            {
                if (!entity.IsErased && entity.Annotative == DxfAnnotativeStates.True)
                {
                    annotative++;
                }
            }

            alone.Stop();

            var first = Stopwatch.StartNew();
            int given = CadAnnotationScale.Set(db, "1:50", 4);
            first.Stop();

            // The same run again: every annotative object holds the scale, so what it costs is the question asked of each.
            var cached = Stopwatch.StartNew();
            int again = CadAnnotationScale.Set(db, "1:50", 4);
            cached.Stop();

            _output.WriteLine(
                $"INSERTs {entities.Count}, annotative {annotative}, given {given}: each asked alone {alone.Elapsed.TotalMilliseconds:0.0} ms,"
                    + $" first run {first.Elapsed.TotalMilliseconds:0.0} ms, second run {cached.Elapsed.TotalMilliseconds:0.0} ms, contexts digest {Digest(db)}"
            );
            Assert.Equal(annotative, given);
            Assert.Equal(0, again);
            Assert.True(
                cached.Elapsed.TotalMilliseconds < alone.Elapsed.TotalMilliseconds / 2,
                $"ApplyAutoScale {cached.Elapsed.TotalMilliseconds:0.0} ms is not under half the {alone.Elapsed.TotalMilliseconds:0.0} ms of asking each INSERT alone."
            );
        }
    }
}
