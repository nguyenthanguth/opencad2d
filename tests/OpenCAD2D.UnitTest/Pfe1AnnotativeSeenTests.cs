using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A drawing counts as annotative (so that a viewport at another scale draws model space again) where an object in it is
    /// annotative, not where an object merely holds an extension dictionary, as a text with a field, a hatch or a group
    /// does: on a plan of 309 000 objects of which 503 hold one and none is annotative, a viewport at 1:500 made the
    /// layout draw model space a second time, 3 s.
    /// </summary>
    public sealed class Pfe1AnnotativeSeenTests
    {
        private static DxfAnnotationScale AddScale(CadDocument document, string name, double drawingUnits)
        {
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );
            var scale = new DxfAnnotationScale
            {
                Name = name,
                PaperUnits = 1,
                DrawingUnits = drawingUnits,
            };
            scales.AddContext(scale);
            return scale;
        }

        private static bool Seen(CadDocument document) =>
            new DisplayBuilder(document.Database, document).Build(document.Database.ModelSpace, true).AnnotativeSeen;

        /// <summary>A drawing with scales 1:1 and 1:50 and 1:1 current, a text, a multiline text and an INSERT each holding an extension dictionary and none annotative.</summary>
        private static CadDocument WithDictionaries(
            out DxfDBText text,
            out DxfMText mtext,
            out DxfBlockReference insert
        )
        {
            CadDocument document = Blank();
            AddScale(document, "1:1", 1);
            AddScale(document, "1:50", 50);
            document.Database.Cannoscale = "1:1";
            text = new DxfDBText
            {
                TextString = "A",
                Height = 5,
                Position = GeoPoint3.Origin,
            };
            document.Database.ModelSpace.AppendEntity(text);
            text.CreateExtensionDictionary();
            mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 20, 0),
                TextHeight = 5,
                Contents = "B",
            };
            document.Database.ModelSpace.AppendEntity(mtext);
            mtext.CreateExtensionDictionary();
            var block = new DxfBlockTableRecord { Name = "PFE_PLAIN" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            insert = new DxfBlockReference(new GeoPoint3(0, 40, 0), block);
            document.Database.ModelSpace.AppendEntity(insert);
            insert.CreateExtensionDictionary();
            return document;
        }

        [Fact]
        public void ATextAMultilineTextAndAnInsertThatHoldAnExtensionDictionary_ButAreNotAnnotative_DoNotMakeTheDrawingAnnotative()
        {
            CadDocument document = WithDictionaries(out _, out _, out _);

            Assert.False(Seen(document));
        }

        [Fact]
        public void AnAnnotativeText_MakesTheDrawingAnnotative_AmongObjectsThatAreNot()
        {
            CadDocument document = WithDictionaries(out DxfDBText text, out _, out _);
            text.Annotative = DxfAnnotativeStates.True;
            text.AddContext(
                (DxfAnnotationScale)
                    document
                        .Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                        .GetContext("1:1")
            );

            Assert.True(Seen(document));
        }

        [Fact]
        public void AnAnnotativeMultilineText_MakesTheDrawingAnnotative()
        {
            CadDocument document = WithDictionaries(out _, out DxfMText mtext, out _);
            mtext.Annotative = DxfAnnotativeStates.True;
            mtext.AddContext(
                (DxfAnnotationScale)
                    document
                        .Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                        .GetContext("1:1")
            );

            Assert.True(Seen(document));
        }

        [Fact]
        public void AnInsertOfAnAnnotativeBlock_MakesTheDrawingAnnotative()
        {
            CadDocument document = WithDictionaries(out _, out _, out DxfBlockReference insert);
            DxfBlockTableRecord block = document.Database.BlockTable["PFE_PLAIN"];
            block.Annotative = DxfAnnotativeStates.True;
            insert.AddContext(
                (DxfAnnotationScale)
                    document
                        .Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                        .GetContext("1:50")
            );

            Assert.True(Seen(document));
        }

        [Fact]
        public void AnAnnotativeDimension_HoldingContexts_MakesTheDrawingAnnotative()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled();
            AnnotativeDimensionTests.Linear(document);

            Assert.True(Seen(document));
        }
    }
}
