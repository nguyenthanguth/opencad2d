using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <see cref="CadDynamicBlocks.Describe"/>: what the definition of a dynamic block holds, read as the Block Editor lists it
    /// (DOOR with a value set and a stretch, SIGN with two visibility states, NEEDLE with a rotation and PANEL with a lookup).
    /// </summary>
    public class DynamicBlockDescribeTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-6, 1E-6);

        [Fact]
        public void ADoor_IsDescribedWithItsLinearParameterItsValueSetAndItsStretch()
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Door(out _), "door.dxf");

            CadDynamicBlockInfo info = CadDynamicBlocks.Describe(document, "DOOR");

            Assert.NotNull(info);
            Assert.Equal("DOOR", info.Name);
            CadDynamicParameterInfo width = Assert.Single(info.Parameters);
            Assert.Equal("Linear parameter", width.Kind);
            Assert.Equal(new[] { "Width" }, width.Labels);
            Assert.True(width.BasePoint.Value.IsEqualTo(new GeoPoint3(0, 0, 0), Tol));
            Assert.True(width.EndPoint.Value.IsEqualTo(new GeoPoint3(900, 0, 0), Tol));
            DxfBlockParameterValueSet set = Assert.Single(width.ValueSets);
            Assert.Empty(set.Values);
            Assert.Equal(600.0, set.Minimum, 9);
            Assert.Equal(1200.0, set.Maximum, 9);
            Assert.Equal(100.0, set.Increment, 9);
            Assert.Empty(width.VisibilityStates);
            Assert.Empty(width.LookupRows);
            CadDynamicActionInfo stretch = Assert.Single(info.Actions);
            Assert.Equal("Stretch action", stretch.Kind);
            Assert.Equal(width.Name, stretch.Parameter);
            Assert.Equal(3, stretch.Entities);
        }

        [Fact]
        public void ASign_IsDescribedWithItsVisibilityStatesAndTheEntitiesEachShows()
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Sign(out _), "sign.dxf");

            CadDynamicBlockInfo info = CadDynamicBlocks.Describe(document, "sign");

            CadDynamicParameterInfo visibility = Assert.Single(info.Parameters);
            Assert.Equal("Visibility parameter", visibility.Kind);
            Assert.Equal(new[] { "Visibility1" }, visibility.Labels);
            Assert.Equal(new[] { "Cross", "Tick" }, visibility.VisibilityStates.Select(s => s.Name));
            DxfBlockVisibilityState cross = visibility.VisibilityStates[0];
            DxfLine crossLine = Assert.IsType<DxfLine>(Assert.Single(cross.Entities));
            Assert.True(crossLine.EndPoint.IsEqualTo(new GeoPoint3(40, 40, 0), Tol));
            Assert.Empty(info.Actions);
        }

        [Fact]
        public void ANeedle_IsDescribedWithItsRotationAndItsRotateAction()
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Needle(out _), "needle.dxf");

            CadDynamicBlockInfo info = CadDynamicBlocks.Describe(document, "NEEDLE");

            CadDynamicParameterInfo angle = Assert.Single(info.Parameters);
            Assert.Equal("Rotation parameter", angle.Kind);
            Assert.Equal(new[] { "Angle1" }, angle.Labels);
            Assert.True(angle.BasePoint.Value.IsEqualTo(new GeoPoint3(50, 25, 0), Tol));
            CadDynamicActionInfo rotate = Assert.Single(info.Actions);
            Assert.Equal("Rotate action", rotate.Kind);
            Assert.Equal(angle.Name, rotate.Parameter);
            Assert.Equal(1, rotate.Entities);
        }

        [Fact]
        public void APanel_IsDescribedWithTheRowsOfItsLookupTable_InTheOrderTheBlockKeepsThem()
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Panel(out _), "panel.dxf");

            CadDynamicBlockInfo info = CadDynamicBlocks.Describe(document, "PANEL");

            Assert.Equal(
                new[] { "Linear parameter", "Linear parameter", "Lookup parameter" },
                info.Parameters.Select(p => p.Kind)
            );
            Assert.Equal(new[] { "Width", "Height", "Size" }, info.Parameters.Select(p => p.Labels[0]));
            Assert.Equal(
                new[] { "Stretch action", "Stretch action", "Lookup action" },
                info.Actions.Select(a => a.Kind)
            );
            CadDynamicParameterInfo size = info.Parameters[2];
            Assert.Equal(new[] { "Width", "Height" }, size.LookupColumns);
            Assert.Equal(new[] { "Small", "Large" }, size.LookupRows.Select(r => r.Label));
            Assert.Equal(
                new[] { 100.0, 50.0 },
                size.LookupRows[0].Cells.Select(c => double.Parse(c, System.Globalization.CultureInfo.InvariantCulture))
            );
            Assert.Equal(
                new[] { 200.0, 80.0 },
                size.LookupRows[1].Cells.Select(c => double.Parse(c, System.Globalization.CultureInfo.InvariantCulture))
            );
            Assert.Empty(info.Parameters[0].LookupColumns);
        }

        [Fact]
        public void TheInputColumnsOfALookup_AreNamedByTheLabelsOfTheirProperties_WhateverTheKindOfParameter()
        {
            var database = new DxfDatabase("AC1032");
            var xyBlock = new DxfBlockTableRecord { Name = "XYBLOCK", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(xyBlock);
            var outline = new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0));
            xyBlock.AppendEntity(outline);
            DxfBlockXYParameter xy = xyBlock.AddXYParameter(
                "Width",
                null,
                "Depth",
                null,
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 50, 0)
            );
            xyBlock.AddStretchAction(xy, new GeoPoint2(90, 40), new GeoPoint2(110, 60), new[] { outline });
            xyBlock.AddLookupParameter(
                "Size",
                null,
                new GeoPoint3(50, -20, 0),
                new[] { DxfBlockLookupInput.X(xy), DxfBlockLookupInput.Y(xy) },
                new[] { new DxfBlockLookupRow("Small", 100, 50), new DxfBlockLookupRow("Deep", 100, 120) }
            );
            var polarBlock = new DxfBlockTableRecord { Name = "POLARBLOCK", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(polarBlock);
            var arm = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            polarBlock.AppendEntity(arm);
            DxfBlockPolarParameter polar = polarBlock.AddPolarParameter(
                "Length",
                null,
                "Turn",
                null,
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -20,
                null,
                null
            );
            polarBlock.AddPolarStretchAction(
                polar,
                new GeoPoint2(90, -5),
                new GeoPoint2(110, 5),
                new DxfEntity[] { arm },
                new DxfEntity[0]
            );
            polarBlock.AddLookupParameter(
                "Pick",
                null,
                new GeoPoint3(50, -30, 0),
                new[] { DxfBlockLookupInput.Distance(polar), DxfBlockLookupInput.Angle(polar) },
                new[] { new DxfBlockLookupRow("A", 100, 0), new DxfBlockLookupRow("B", 150, Math.PI / 2) }
            );
            var rotationBlock = new DxfBlockTableRecord { Name = "ROTBLOCK", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(rotationBlock);
            var needle = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0));
            rotationBlock.AppendEntity(needle);
            DxfBlockRotationParameter angle = rotationBlock.AddRotationParameter(
                "Turning",
                null,
                new GeoPoint3(0, 0, 0),
                30,
                0
            );
            rotationBlock.AddRotateAction(angle, new[] { needle });
            rotationBlock.AddLookupParameter(
                "Way",
                null,
                new GeoPoint3(0, -20, 0),
                new[] { DxfBlockLookupInput.Angle(angle) },
                new[] { new DxfBlockLookupRow("East", 0), new DxfBlockLookupRow("North", Math.PI / 2) }
            );
            CadDocument document = CadDocument.From(database, "lookups.dxf");

            Assert.Equal(
                new[] { "Width", "Depth" },
                CadDynamicBlocks.Describe(document, "XYBLOCK").Parameters.Last().LookupColumns
            );
            Assert.Equal(
                new[] { "Length", "Turn" },
                CadDynamicBlocks.Describe(document, "POLARBLOCK").Parameters.Last().LookupColumns
            );
            Assert.Equal(
                new[] { "Turning" },
                CadDynamicBlocks.Describe(document, "ROTBLOCK").Parameters.Last().LookupColumns
            );
        }

        [Fact]
        public void APlainBlockAnAnonymousBlockAndAMissingBlock_AreNotDescribed()
        {
            DxfDatabase database = DynamicBlockDrawings.Door(out string handle);
            var plain = new DxfBlockTableRecord { Name = "PLAIN", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(plain);
            plain.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));
            CadDocument document = CadDocument.From(database, "door.dxf");
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { handle }, "Width", "1100").Succeeded);
            string anonymous = ((DxfBlockReference)document.FindEntity(handle)).Name;
            Assert.StartsWith("*U", anonymous, StringComparison.Ordinal);

            Assert.Null(CadDynamicBlocks.Describe(document, "PLAIN"));
            Assert.Null(CadDynamicBlocks.Describe(document, anonymous));
            Assert.Null(CadDynamicBlocks.Describe(document, "NOSUCH"));
        }

        [Fact]
        public void TheArguments_AreChecked()
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Door(out _), "door.dxf");

            Assert.Throws<ArgumentNullException>(() => CadDynamicBlocks.Describe(null, "DOOR"));
            Assert.Throws<ArgumentNullException>(() => CadDynamicBlocks.Describe(document, null));
        }

        [Fact]
        public void TheDescriptionIsTheSame_AfterTheDrawingIsSavedAsDxfAndAsDwgAndOpenedAgain()
        {
            string folder = Path.Combine(Path.GetTempPath(), "opencad2d-dyn-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                foreach (string extension in new[] { ".dxf", ".dwg" })
                {
                    foreach (
                        Func<DxfDatabase> make in new Func<DxfDatabase>[]
                        {
                            () => DynamicBlockDrawings.Door(out _),
                            () => DynamicBlockDrawings.Sign(out _),
                            () => DynamicBlockDrawings.Needle(out _),
                            () => DynamicBlockDrawings.Panel(out _),
                        }
                    )
                    {
                        CadDocument before = CadDocument.From(make(), "before.dxf");
                        string name = before
                            .Database.BlockTable.First(b =>
                                !b.IsLayout && !b.IsAnonymous && !b.Name.StartsWith("*", StringComparison.Ordinal)
                            )
                            .Name;
                        string path = Path.Combine(folder, name + extension);
                        before.SaveAs(path);

                        CadDocument after = CadDocument.Open(path);

                        CadDynamicBlockInfo expected = CadDynamicBlocks.Describe(before, name);
                        CadDynamicBlockInfo actual = CadDynamicBlocks.Describe(after, name);
                        Assert.NotNull(actual);
                        Assert.Equal(expected.Parameters.Select(p => p.Kind), actual.Parameters.Select(p => p.Kind));
                        Assert.Equal(
                            expected.Parameters.Select(p => string.Join("/", p.Labels)),
                            actual.Parameters.Select(p => string.Join("/", p.Labels))
                        );
                        Assert.Equal(
                            expected.Actions.Select(a => a.Kind + a.Entities),
                            actual.Actions.Select(a => a.Kind + a.Entities)
                        );
                        Assert.Equal(
                            expected.Parameters.SelectMany(p => p.VisibilityStates).Select(s => s.Name),
                            actual.Parameters.SelectMany(p => p.VisibilityStates).Select(s => s.Name)
                        );
                        Assert.Equal(
                            expected
                                .Parameters.SelectMany(p => p.LookupRows)
                                .Select(r => r.Label + ":" + string.Join(",", r.Cells)),
                            actual
                                .Parameters.SelectMany(p => p.LookupRows)
                                .Select(r => r.Label + ":" + string.Join(",", r.Cells))
                        );
                        Assert.Equal(
                            expected
                                .Parameters.SelectMany(p => p.ValueSets)
                                .Select(v => v == null ? "none" : v.Minimum + ".." + v.Maximum + "/" + v.Increment),
                            actual
                                .Parameters.SelectMany(p => p.ValueSets)
                                .Select(v => v == null ? "none" : v.Minimum + ".." + v.Maximum + "/" + v.Increment)
                        );
                    }
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
