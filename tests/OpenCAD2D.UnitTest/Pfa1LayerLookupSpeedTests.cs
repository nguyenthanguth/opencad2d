using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The commands that look at every object of a drawing and ask what its layer is (SELECTALL, SELECTSIMILAR, the Purge
    /// dialog and -PURGE) in a drawing of 100 000 lines on 300 layers: each layer is found by its name in one step, so a
    /// whole-drawing command takes a fraction of a second where it took 13 s for SELECTALL and 45 s for the dialog; and
    /// the same objects are found, in the same order.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Pfa1LayerLookupSpeedTests : IDisposable
    {
        private const int Layers = 300;
        private const int Lines = 100000;

        public void Dispose() => WaitingRoutines.EndAll();

        private static string LayerName(int i) => "PFA_L" + i.ToString("000", CultureInfo.InvariantCulture);

        private static bool Frozen(int layer) => layer % 11 == 3;

        private static bool Off(int layer) => layer % 13 == 5;

        private static bool Locked(int layer) => layer % 7 == 2;

        /// <summary>Whether line number <paramref name="j"/> has no length: one in 200, on whatever layer it is on.</summary>
        private static bool ZeroLength(int j) => j % 200 == 7;

        /// <summary>
        /// 100 000 lines on 300 layers, line j on layer j mod 300 (every 17th written in lower case, as an entity may spell its
        /// layer), the layers frozen, off and locked at every 11th, 13th and 7th, one line in 200 of no length. The lines are
        /// returned in the order of model space.
        /// </summary>
        private static CadDocument Build(out List<DxfLine> lines)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < Layers; i++)
            {
                db.LayerTable.Add(
                    new DxfLayerTableRecord
                    {
                        Name = LayerName(i),
                        IsFrozen = Frozen(i),
                        IsOff = Off(i),
                        IsLocked = Locked(i),
                    }
                );
            }

            lines = new List<DxfLine>(Lines);

            for (int j = 0; j < Lines; j++)
            {
                double x = (j % 500) * 10.0;
                double y = (j / 500) * 10.0;
                var end = ZeroLength(j) ? new GeoPoint3(x, y, 0) : new GeoPoint3(x + 8.0, y + 3.0, 0);
                string layer = LayerName(j % Layers);
                var line = new DxfLine(new GeoPoint3(x, y, 0), end)
                {
                    Layer = j % 17 == 0 ? layer.ToLowerInvariant() : layer,
                };
                db.ModelSpace.AppendEntity(line);
                lines.Add(line);
            }

            return CadDocument.From(db, "pfa1.dxf");
        }

        [Fact]
        public void SelectAll_OfOneHundredThousandLinesOnThreeHundredLayers_TakesTheLinesOnLayersNotFrozen_InTheOrderOfTheSpace()
        {
            CadDocument document = Build(out List<DxfLine> lines);
            CadCommandSession session = Session(document);
            string[] expected = lines.Where((_, j) => !Frozen(j % Layers)).Select(l => l.Handle).ToArray();
            List<string> taken = null;

            SpeedGuard.AssertWithin(3.0, () => taken = session.SelectableWorkingSpaceHandles());

            Assert.Equal(expected.Length, taken.Count);
            Assert.True(expected.SequenceEqual(taken));
        }

        [Fact]
        public void SelectSimilar_OfOneHundredThousandLinesOnThreeHundredLayers_TakesTheLinesOfTheLayerThatAreDrawn()
        {
            CadDocument document = Build(out List<DxfLine> lines);

            // Layer 1 is neither frozen, off nor locked; layer 5 is off and layer 3 is frozen, so nothing is found on them.
            foreach (int layer in new[] { 1, 5, 3 })
            {
                string[] expected = lines
                    .Where((_, j) => j % Layers == layer && !Frozen(layer) && !Off(layer))
                    .Select(l => l.Handle)
                    .ToArray();
                string seed = lines[layer].Handle;
                List<string> found = null;

                SpeedGuard.AssertWithin(3.0, () =>
                    found = CadSelectSimilar.Find(document, document.ModelSpace, new[] { seed }, CadSelectSimilar.Layer)
                );

                Assert.True(expected.SequenceEqual(found));
            }
        }

        [Fact]
        public void TheCheckThatAnObjectIsDrawn_OnOneHundredThousandLines_GivesWhatTheLayersSay()
        {
            CadDocument document = Build(out List<DxfLine> lines);
            bool[] drawn = null;

            SpeedGuard.AssertWithin(3.0, () =>
                drawn = lines.Select(line => CadDocument.IsDrawn(document.Database, line, null)).ToArray()
            );

            Assert.True(
                drawn.SequenceEqual(Enumerable.Range(0, Lines).Select(j => !Off(j % Layers) && !Frozen(j % Layers)))
            );
        }

        [Fact]
        public void ThePurgeDialog_OnOneHundredThousandLinesOnThreeHundredLayers_CountsTheLinesOfNoLengthAndListsWhatUsesALayer()
        {
            CadDocument document = Build(out List<DxfLine> lines);
            CadCommandSession session = Session(document);
            CadPurgeRequest shown = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "PURGE")
                {
                    shown = (CadPurgeRequest)e.Payload;
                    e.Handled = true;
                }
            };

            SpeedGuard.AssertWithin(10.0, () =>
            {
                shown = null;
                Run(session, "PURGE");
            });

            Assert.NotNull(shown);

            // The zero-length lines on layers that are not locked.
            Assert.Equal(Enumerable.Range(0, Lines).Count(j => ZeroLength(j) && !Locked(j % Layers)), shown.ZeroLength);
            Assert.Equal(0, shown.EmptyText);

            // The lines on a layer, as Select Objects takes them: their handles in ordinal order, each once.
            CadPurgeItem layer = Assert
                .Single(shown.InUse, category => category.Name == "Layers")
                .Items.Single(item => item.Name == LayerName(4));
            string[] onLayer = lines
                .Where((_, j) => j % Layers == 4)
                .Select(l => l.Handle)
                .OrderBy(h => h, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            Assert.Equal(334, onLayer.Length);
            Assert.True(onLayer.SequenceEqual(layer.Objects));
        }

        [Fact]
        public void PurgeZeroLengthGeometry_OnOneHundredThousandLinesOnThreeHundredLayers_ErasesThoseOnLayersNotLocked()
        {
            CadDocument document = Build(out List<DxfLine> lines);
            CadCommandSession session = Session(document);
            int expected = Enumerable.Range(0, Lines).Count(j => ZeroLength(j) && !Locked(j % Layers));
            Assert.True(expected > 0);

            SpeedGuard.AssertWithin(
                5.0,
                () =>
                {
                    Run(session, "-PURGE", "Z");
                },
                attempts: 1
            );

            Assert.Equal(
                expected.ToString(CultureInfo.InvariantCulture) + " zero-length geometry objects deleted.",
                session.History.Last()
            );
            Assert.Equal(
                Enumerable.Range(0, Lines).Where(j => ZeroLength(j) && Locked(j % Layers)).Select(j => lines[j].Handle),
                document
                    .ModelSpace.Block.OfType<DxfLine>()
                    .Where(l => !l.IsErased && l.StartPoint.DistanceTo(l.EndPoint) <= 0.0)
                    .Select(l => l.Handle)
            );
        }
    }
}
