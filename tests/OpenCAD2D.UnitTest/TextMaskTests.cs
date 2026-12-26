using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TEXTMASK and TEXTUNMASK, the Express Tools commands: a TEXT masked by a wipeout tied to it in an unnamed group, an
    /// MTEXT by its background, with AutoCAD's offset factor of 0.35.
    /// </summary>
    public class TextMaskTests
    {
        private static DxfDBText Text(CadDocument document, string words = "AB", double y = 20.0)
        {
            var text = new DxfDBText
            {
                TextString = words,
                Position = new GeoPoint3(10, y, 0),
                Height = 5.0,
            };
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, text));
            return text;
        }

        private static DxfMText MText(CadDocument document)
        {
            var text = new DxfMText
            {
                Contents = "words",
                Location = new GeoPoint3(50, 50, 0),
                TextHeight = 5.0,
            };
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, text));
            return text;
        }

        [Fact]
        public void TextMask_PutsAWipeoutUnderTheText_InAGroupOnItsLayer_AsOneUndoStep()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "WORDS" });
            DxfDBText text = Text(document);
            var line = new DxfLine(new GeoPoint3(0, 22, 0), new GeoPoint3(40, 22, 0));
            document.ApplyEdit("draw", null, s =>
            {
                text.Layer = "WORDS";
                s.Append(document.ModelSpace, line);
            });
            CadCommandSession session = Session(document);

            Run(session, "TEXTMASK");
            Assert.Contains("Current settings: Offset factor = 0.3500, Mask type = Wipeout", session.History);
            Assert.Equal("Select text objects to mask or [Offset]:", session.PromptText);
            Run(session, new[] { text.Handle }, Enter);

            DxfWipeout wipeout = Assert.Single(All<DxfWipeout>(document.ModelSpace));
            Assert.Equal("WORDS", wipeout.Layer);
            DxfGroup group = Assert.Single(document.Groups());
            Assert.Equal(
                new[] { text.Handle, wipeout.Handle }.OrderBy(h => h),
                group.GetAllEntityIds().Select(e => e.Handle).OrderBy(h => h)
            );
            // The text, under the line before, is now above the wipeout, which is above the line.
            var order = document.ModelSpace.Block.DrawOrderTable.GetFullDrawOrder().Select(e => e.Handle).ToList();
            Assert.Equal(new[] { line.Handle, wipeout.Handle, text.Handle }, order.ToArray());
            // The box of the letters, 0.35 of the height 5 wider on each side.
            GeoAabb3 mask = wipeout.GeometricExtents;
            // Capitals 5 high from y 20, 1.75 beyond them on every side.
            Assert.Equal(18.25, mask.Min.Y, 1);
            Assert.Equal(26.75, mask.Max.Y, 1);
            Assert.InRange(mask.Min.X, 8.0, 9.5);
            AssertReopens(document);

            document.Undo();
            Assert.Empty(All<DxfWipeout>(document.ModelSpace));
            Assert.Empty(document.Groups());
        }

        [Fact]
        public void TextMask_TakesAnOffset_AndMasksAnMTextByItsBackground()
        {
            CadDocument document = Blank();
            DxfMText words = MText(document);
            CadCommandSession session = Session(document);

            Run(session, "TEXTMASK", "O");
            Assert.Equal("Enter offset factor relative to text height <0.3500>:", session.PromptText);
            Run(session, "0.5", new[] { words.Handle }, Enter);

            Assert.True(words.BackgroundFill);
            Assert.True(words.UseBackgroundColor);
            Assert.Equal(1.5, words.BackgroundScaleFactor, 9);
            Assert.Empty(All<DxfWipeout>(document.ModelSpace));
            AssertReopens(document);
            Run(session, "TEXTMASK");
            Assert.Contains("Current settings: Offset factor = 0.5000, Mask type = Wipeout", session.History);
            Run(session, Enter);
        }

        [Fact]
        public void TextMask_AgainReplacesTheMask_AndTextUnmaskTakesItOff()
        {
            CadDocument document = Blank();
            DxfDBText text = Text(document);
            DxfMText words = MText(document);
            DxfDBText plain = Text(document, "plain", 80.0);
            CadCommandSession session = Session(document);
            Run(session, "TEXTMASK", new[] { text.Handle, words.Handle }, Enter);
            Run(session, "TEXTMASK", new[] { text.Handle }, Enter);

            Assert.Single(All<DxfWipeout>(document.ModelSpace));
            Assert.Single(document.Groups());

            Run(session, "TEXTUNMASK");
            Assert.Contains("Select text or MText object from which mask is to be removed.", session.History);
            Run(session, new[] { text.Handle, words.Handle, plain.Handle }, Enter);

            Assert.Contains("Removed mask from 2 text objects.", session.History);
            Assert.Empty(All<DxfWipeout>(document.ModelSpace));
            Assert.Empty(document.Groups());
            Assert.False(((DxfMText)document.FindEntity(words.Handle)).BackgroundFill);
            document.Undo();
            Assert.Single(All<DxfWipeout>(document.ModelSpace));
            Assert.True(((DxfMText)document.FindEntity(words.Handle)).BackgroundFill);
            Run(session, "TEXTUNMASK", new[] { plain.Handle }, Enter);
            Assert.Contains("No masked text objects selected.", session.History);
        }

        [Fact]
        public void TextMask_RunsFromAutoLisp_AndLeavesALockedLayer()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "L" });
            DxfDBText text = Text(document);
            DxfDBText locked = Text(document, "no", 80.0);
            document.ApplyEdit("lock", null, s =>
            {
                locked.Layer = "L";
                s.Database.LayerTable["L"].IsLocked = true;
            });

            Run(Session(document), "(command \"TEXTMASK\" (ssget \"X\") \"\")");

            Assert.Single(All<DxfWipeout>(document.ModelSpace));
            Assert.Single(document.Groups());
        }
    }
}
