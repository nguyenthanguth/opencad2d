using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A TEXT set to Fit or Aligned of a DXF another program wrote, whose height and width factor do not fill its two points,
    /// is drawn between them as AutoCAD 2021 computes it on opening: "ABC" 5 high from (0, 0) to (100, 0) set to Fit is
    /// opened with a width factor of 7.5, and set to Aligned from (0, 20) to (100, 120) 53.033 high at 45 degrees.
    /// </summary>
    public sealed class FittedTextOfDxfDisplayTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "d1-fit-" + Guid.NewGuid().ToString("N"));

        public FittedTextOfDxfDisplayTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        // "ABC" set to the mode between the two points, its numbers worked out by the fonts as AutoCAD saves them, and, where
        // asked for, its height and width factor put back to 5 and 1 as another program leaves them.
        private DisplayText2 Shown(DxfTextHorizontalMode mode, GeoPoint3 from, GeoPoint3 to, bool asAnotherProgram)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            database.TextStyleTable["Standard"].FileName = "arial.ttf";
            var text = new DxfDBText
            {
                Position = from,
                TextString = "ABC",
                Height = 5.0,
            };
            database.ModelSpace.AppendEntity(text);
            text.HorizontalMode = mode;
            text.AlignmentPoint = to;
            text.Position = from;

            if (asAnotherProgram)
            {
                database.FontSearchPath = string.Empty;
                text.Height = 5.0;
                text.WidthFactor = 1.0;
            }
            else
            {
                Assert.True(text.Height > 40.0 || text.WidthFactor > 2.0, text.Height + " " + text.WidthFactor);
            }

            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".dxf");
            database.Save(path);
            CadDocument document = CadDocument.Open(path);

            return new DisplayBuilder(document.Database, document)
                .Build(document.Database.ModelSpace, true)
                .Items.OfType<DisplayText2>()
                .Single();
        }

        [Theory]
        [InlineData(DxfTextHorizontalMode.TextFit, 100.0, 0.0)]
        [InlineData(DxfTextHorizontalMode.TextAlign, 100.0, 100.0)]
        public void ItIsDrawnBetweenItsTwoPoints(DxfTextHorizontalMode mode, double x, double y)
        {
            var from = new GeoPoint3(0, 0, 0);
            var to = new GeoPoint3(x, y, 0);
            DisplayText2 expected = Shown(mode, from, to, false);
            DisplayText2 shown = Shown(mode, from, to, true);

            Assert.Equal(expected.Height, shown.Height, 3);
            Assert.Equal(expected.Rotation, shown.Rotation, 9);
            Assert.Equal(expected.Bounds.MaxX, shown.Bounds.MaxX, 3);
            Assert.Equal(expected.Bounds.MaxY, shown.Bounds.MaxY, 3);
        }

        // What a build measured is kept with the text, and measured anew after an edit of anything it was measured by.
        [Fact]
        public void ATextEditedIsMeasuredAnewByTheNextBuild()
        {
            var from = new GeoPoint3(0, 0, 0);
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable["Standard"].FileName = "arial.ttf";
            var text = new DxfDBText
            {
                Position = from,
                TextString = "ABC",
                Height = 5.0,
            };
            database.ModelSpace.AppendEntity(text);
            text.HorizontalMode = DxfTextHorizontalMode.TextFit;
            text.AlignmentPoint = new GeoPoint3(100, 0, 0);
            text.Position = from;
            text.WidthFactor = 1.0;
            string path = Path.Combine(_folder, "edited.dxf");
            database.Save(path);
            CadDocument document = CadDocument.Open(path);
            DxfDBText read = document.Database.ModelSpace.OfType<DxfDBText>().Single();

            double Width() =>
                new DisplayBuilder(document.Database, document)
                    .Build(document.Database.ModelSpace, true)
                    .Items.OfType<DisplayText2>()
                    .Single()
                    .Bounds.MaxX;

            double first = Width();
            Assert.Equal(first, Width(), 9);

            read.AlignmentPoint = new GeoPoint3(60, 0, 0);
            double moved = Width();
            Assert.Equal(first * 0.6, moved, 3);

            read.TextString = "ABCABC";
            Assert.InRange(Width(), moved * 0.9, moved * 1.1);
        }

        // "ABC" set to Fit from (0, 0) to (100, 0), 5 high in Standard of arial.ttf, saved and opened again.
        private CadDocument Opened()
        {
            var from = new GeoPoint3(0, 0, 0);
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable["Standard"].FileName = "arial.ttf";
            var text = new DxfDBText
            {
                Position = from,
                TextString = "ABC",
                Height = 5.0,
            };
            database.ModelSpace.AppendEntity(text);
            text.HorizontalMode = DxfTextHorizontalMode.TextFit;
            text.AlignmentPoint = new GeoPoint3(100, 0, 0);
            text.Position = from;
            text.WidthFactor = 1.0;
            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".dxf");
            database.Save(path);
            CadDocument document = CadDocument.Open(path);

            // Opening writes the factor that fills the points: put back to 1, so that the width shown is what a build measures.
            document.Database.ModelSpace.OfType<DxfDBText>().Single().WidthFactor = 1.0;
            return document;
        }

        private static double Width(CadDocument document) =>
            new DisplayBuilder(document.Database, document)
                .Build(document.Database.ModelSpace, true)
                .Items.OfType<DisplayText2>()
                .Single()
                .Bounds.MaxX;

        // The typeface of a style stands in its extended data and not in the text nor in the style's file name.
        [Fact]
        public void ATextIsMeasuredAnewAfterItsStyleTakesAnotherTypeface()
        {
            CadDocument changed = Opened();
            double arial = Width(changed);
            var face = new DxfFontDescriptor("Courier New", false, false, 0, 0);
            changed.Database.TextStyleTable["Standard"].Font = face;

            CadDocument fresh = Opened();
            fresh.Database.TextStyleTable["Standard"].Font = face;

            Assert.NotEqual(Math.Round(arial, 3), Math.Round(Width(fresh), 3));
            Assert.Equal(Width(fresh), Width(changed), 6);
        }

        [Fact]
        public void WhatWasKeptFollowsAnEntmodItsUndoAndItsRedo()
        {
            CadDocument document = Opened();
            string handle = document.Database.ModelSpace.OfType<DxfDBText>().Single().Handle;
            CadCommandSession session = EditingDrawings.Session(document);
            double first = Width(document);

            // REDO does not follow the U of what a form changed before the drawing has a step (AutoCAD 2021), so a command goes
            // first.
            EditingDrawings.Run(session, "REGEN");

            EditingDrawings.Run(
                session,
                "(entmod (subst (list 11 60.0 0.0 0.0) (assoc 11 (entget (handent \""
                    + handle
                    + "\"))) (entget (handent \""
                    + handle
                    + "\"))))"
            );
            double moved = Width(document);
            Assert.Equal(first * 0.6, moved, 3);

            EditingDrawings.Run(session, "U");
            Assert.Equal(first, Width(document), 6);

            EditingDrawings.Run(session, "REDO");
            Assert.Equal(moved, Width(document), 6);
        }

        // A preview's text stands in no space, and an attribute's record is one of those of its INSERT.
        [Fact]
        public void ATextInNoSpaceAndAnAttributeAreMeasuredAndMeasuredAnew()
        {
            CadDocument document = Opened();
            DxfDBText read = document.Database.ModelSpace.OfType<DxfDBText>().Single();
            var builder = new DisplayBuilder(document.Database, document);
            double Loose(DxfEntity entity) =>
                builder.BuildLoose(new[] { entity }).OfType<DisplayText2>().Single().Bounds.MaxX;

            Assert.Equal(Width(document), Loose((DxfDBText)read.Clone()), 6);

            var block = new DxfBlockTableRecord { Name = "TAGGED" };
            document.Database.BlockTable.Add(block);
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            document.Database.ModelSpace.AppendEntity(insert);
            read.Erase();
            var attribute = new DxfAttributeReference
            {
                Tag = "A",
                TextString = "ABC",
                Position = new GeoPoint3(0, 0, 0),
                Height = 5.0,
            };
            insert.AttributeCollection.AppendAttribute(attribute);
            attribute.HorizontalMode = DxfTextHorizontalMode.TextFit;
            attribute.AlignmentPoint = new GeoPoint3(100, 0, 0);
            attribute.Position = new GeoPoint3(0, 0, 0);
            attribute.WidthFactor = 1.0;

            double first = Width(document);
            attribute.AlignmentPoint = new GeoPoint3(60, 0, 0);

            Assert.Equal(first * 0.6, Width(document), 3);
        }
    }
}
