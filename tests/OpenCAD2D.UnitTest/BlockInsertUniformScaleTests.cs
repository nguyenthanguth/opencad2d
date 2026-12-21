using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// INSERT with the scale given, not asked (the Blocks palette's boxes): a block that scales only uniformly, or one exploded,
    /// takes X on all three axes, as AutoCAD 2021 forces a uniform scale; the record placed decides, not the file it came from.
    /// </summary>
    public class BlockInsertUniformScaleTests
    {
        /// <summary>A metric drawing with a block GB of a line from (0, 0) to (0, 20), the line drawn from (100, 70) to (100, 90).</summary>
        private static CadDocument WithBlock(DxfBlockScaling scaling)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 70, 0), new GeoPoint3(100, 90, 0)));
            CadDocument document = CadDocument.From(database, "blocks.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-B", "GB", P(100, 70), document.ModelSpace.Block.Select(e => e.Handle).ToArray(), Enter);
            document.Database.BlockTable["GB"].BlockScaling = scaling;
            return document;
        }

        /// <summary>Inserts GB with the scale given, not asked, at (10, 20), from a file where one is named; REDEFINE answered No.</summary>
        private static CadDocument Insert(CadDocument document, string file, GeoVector3 scale, bool explode = false)
        {
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "REDEFINE")
                {
                    e.Answer = "No";
                    e.Handled = true;
                }
                else if (e.Name == "INSERT")
                {
                    var r = (CadInsertRequest)e.Payload;
                    r.Name = "GB";
                    r.FileName = file;
                    r.SpecifyPointOnScreen = false;
                    r.Point = new GeoPoint3(10, 20, 0);
                    r.SpecifyScaleOnScreen = false;
                    r.Scale = scale;
                    r.Explode = explode;
                    r.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
            Run(session, "INSERT");
            return document;
        }

        private static string Saved(string folder, DxfBlockScaling scaling)
        {
            string file = Path.Combine(folder, "other.dxf");
            WithBlock(scaling).Database.Save(file);
            return file;
        }

        [Fact]
        public void TheCurrentDrawingsUniformBlock_IsPlacedAlike_WhateverTheFileItCameFromHolds()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-uni-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = Insert(
                    WithBlock(DxfBlockScaling.Uniform),
                    Saved(folder, DxfBlockScaling.Any),
                    new GeoVector3(-1, 1, 1)
                );

                DxfBlockReference placed = All<DxfBlockReference>(document.ModelSpace).Last();
                Assert.Equal(new GeoVector3(-1, -1, -1), placed.ScaleFactors);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void TheCurrentDrawingsFreeBlock_KeepsItsThreeScales_WhateverTheFileItCameFromHolds()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-uni-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = Insert(
                    WithBlock(DxfBlockScaling.Any),
                    Saved(folder, DxfBlockScaling.Uniform),
                    new GeoVector3(-1, 1, 1)
                );

                DxfBlockReference placed = All<DxfBlockReference>(document.ModelSpace).Last();
                Assert.Equal(new GeoVector3(-1, 1, 1), placed.ScaleFactors);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void AnExplodedInsert_KeepsItsThreeScales_AsAutoCadsInsertAsksXAndYForIt()
        {
            CadDocument document = Insert(WithBlock(DxfBlockScaling.Any), null, new GeoVector3(-1, 1, 1), true);

            // The line (0, 0)-(0, 20) of the block, scaled -1 along X and 1 along Y, about the point (10, 20): (10, 20)-(10, 40).
            DxfLine piece = All<DxfLine>(document.ModelSpace).Last();
            Near(new GeoPoint3(10, 20, 0), piece.StartPoint);
            Near(new GeoPoint3(10, 40, 0), piece.EndPoint);
        }

        [Fact]
        public void AnInsertWhoseScaleIsGiven_StillRefusesANoughtInAnyAxis_OnAUniformBlock()
        {
            CadDocument document = Insert(WithBlock(DxfBlockScaling.Uniform), null, new GeoVector3(1, 1, 0));

            // -BLOCK took the line away and no INSERT was made: the one asked for was refused.
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
        }
    }
}
