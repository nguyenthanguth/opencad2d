using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The <c>hatchFromHandles</c> edit of <see cref="CadMake"/>: a hatch of the area the objects of some handles enclose, made
    /// from those objects alone, in one undo step, with the layer, colour and pattern given.
    /// </summary>
    public class MakeHatchFromHandlesTests
    {
        private static DxfPolyline Square(double x, double size)
        {
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, new GeoPoint2(x, 0), 0, 0, 0);
            polyline.AddVertexAt(1, new GeoPoint2(x + size, 0), 0, 0, 0);
            polyline.AddVertexAt(2, new GeoPoint2(x + size, size), 0, 0, 0);
            polyline.AddVertexAt(3, new GeoPoint2(x, size), 0, 0, 0);
            polyline.Closed = true;
            return polyline;
        }

        [Fact]
        public void AClosedPolylineAndACircleInsideIt_MakeOneHatchWithAnIsland_InOneUndoStep()
        {
            var database = new DxfDatabase("AC1027");
            DxfPolyline square = Square(0.0, 100.0);
            var island = new DxfCircle { Center = new GeoPoint3(50, 50, 0), Radius = 10 };
            database.ModelSpace.AppendEntity(square);
            database.ModelSpace.AppendEntity(island);
            CadDocument document = CadDocument.From(database, "hatch.dxf");
            int before = document.UndoPosition;

            IReadOnlyList<string> made = CadMake.Run(
                document,
                "hatchFromHandles",
                new CadMakeArgs()
                    .Set("handles", new[] { square.Handle, island.Handle })
                    .Set("pattern", "SOLID")
                    .Set("layer", "Fill")
                    .Set("color", 3.0)
            );

            var hatch = (DxfHatch)document.FindEntity(Assert.Single(made));
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Equal(10000.0 - Math.PI * 100.0, hatch.Area, 3);
            Assert.Equal("Fill", hatch.Layer);
            Assert.Equal(3, hatch.ColorIndex);
            Assert.True(ReferenceEquals(document.ModelSpace, document.FindSpace(hatch.Handle)));
            Assert.Equal(before + 1, document.UndoPosition);
            Assert.True(document.Undo());
            DxfEntity gone = document.FindEntity(hatch.Handle);
            Assert.True(gone == null || gone.IsErased);
            Assert.NotNull(document.FindEntity(square.Handle));
        }

        [Fact]
        public void AHandleTwice_AHandleOfNothing_AndALayoutTheDrawingLacks_AreRefused_WithNothingMade()
        {
            var database = new DxfDatabase("AC1027");
            DxfPolyline square = Square(0.0, 100.0);
            database.ModelSpace.AppendEntity(square);
            CadDocument document = CadDocument.From(database, "hatch.dxf");
            int before = document.UndoPosition;

            ArgumentException twice = Assert.Throws<ArgumentException>(() =>
                CadMake.Run(
                    document,
                    "hatchFromHandles",
                    new CadMakeArgs().Set("handles", new[] { square.Handle, square.Handle.ToLowerInvariant() })
                )
            );
            ArgumentException none = Assert.Throws<ArgumentException>(() =>
                CadMake.Run(document, "hatchFromHandles", new CadMakeArgs().Set("handles", new[] { "FFFFF" }))
            );
            ArgumentException elsewhere = Assert.Throws<ArgumentException>(() =>
                CadMake.Run(
                    document,
                    "hatchFromHandles",
                    new CadMakeArgs().Set("handles", new[] { square.Handle }).Set("layout", "Layout1")
                )
            );

            Assert.Contains("given twice", twice.Message);
            Assert.Contains("no entity with the handle FFFFF", none.Message);
            Assert.Contains("Layout1", elsewhere.Message);
            Assert.Equal(before, document.UndoPosition);
        }

        [Fact]
        public void WithoutLayer_HatchLandsOnCurrentLayer_WhileExplicitZeroStaysZero()
        {
            var database = new DxfDatabase("AC1027");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "HatchLayer", ColorIndex = 1 });
            database.Clayer = "HatchLayer";
            DxfPolyline square = Square(0.0, 100.0);
            database.ModelSpace.AppendEntity(square);
            CadDocument document = CadDocument.From(database, "hatch.dxf");

            IReadOnlyList<string> onCurrent = CadMake.Run(
                document,
                "hatchFromHandles",
                new CadMakeArgs().Set("handles", new[] { square.Handle })
            );
            var hatchOnCurrent = (DxfHatch)document.FindEntity(Assert.Single(onCurrent));
            Assert.Equal("HatchLayer", hatchOnCurrent.Layer);

            IReadOnlyList<string> onZero = CadMake.Run(
                document,
                "hatchFromHandles",
                new CadMakeArgs().Set("handles", new[] { square.Handle }).Set("layer", "0")
            );
            var hatchOnZero = (DxfHatch)document.FindEntity(Assert.Single(onZero));
            Assert.Equal("0", hatchOnZero.Layer);
        }
    }
}
