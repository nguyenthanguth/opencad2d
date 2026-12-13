using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The public hook code outside the commands (the Python package over a drawing file, a plugin) calls to give a justified text
    /// the first point AutoCAD draws it from (fix3-fb2, F-24): the text it leaves is where the TEXT command puts the same text.
    /// </summary>
    public sealed class CadTextStartTests
    {
        private static readonly string[] Codes = { "MC", "TR", "BL", "C", "R", "M" };

        public static TheoryData<string> Cases()
        {
            var data = new TheoryData<string>();

            foreach (string code in Codes)
            {
                data.Add(code);
            }

            return data;
        }

        /// <summary>A text the TEXT command makes about (100, 50), 10 high, turned 20 degrees: the text the app itself draws.</summary>
        private static DxfDBText Made(CadDocument document, string code, double height, string words)
        {
            Run(
                Session(document),
                "-TEXT",
                "J",
                code,
                P(100, 50),
                height.ToString(CultureInfo.InvariantCulture),
                "20",
                words,
                Enter,
                Esc
            );
            return document.Database.ModelSpace.OfType<DxfDBText>().Single(t => t.TextString == words);
        }

        /// <summary>The text of code that sends the point it stands about as its first point too, as a program that knows no more does.</summary>
        private static DxfDBText SentByCode(CadDocument document, DxfDBText like, string words)
        {
            var text = new DxfDBText
            {
                Position = new GeoPoint3(100, 50, 0),
                AlignmentPoint = new GeoPoint3(100, 50, 0),
                Height = like.Height,
                Rotation = like.Rotation,
                TextString = words,
                Justify = like.Justify,
                TextStyleName = like.TextStyleName,
            };
            document.Database.ModelSpace.AppendEntity(text);
            return text;
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public void ATextAddedByCode_GetsTheFirstPointTheTextCommandGivesIt(string code)
        {
            CadDocument document = Blank();
            DxfDBText made = Made(document, code, 10.0, "Words");
            DxfDBText sent = SentByCode(document, made, "Words2");
            Assert.True(
                Math.Abs(sent.Position.X - sent.AlignmentPoint.X) < 1E-9,
                "a text sent by code holds the point it stands about as its first point"
            );
            DxfDBText reference = Made(Blank(), code, 10.0, "Words2");

            CadTextStart.RealignAdded(document, sent);

            // BL stands on the font's descent, which a machine with no font of a descender (the CI's) leaves at nought, so
            // its first point may stay at the point; the comparison with the TEXT command's own text below holds there too.
            if (code != "BL")
            {
                Assert.NotEqual(100.0, sent.Position.X, 3);
            }

            Near(reference.Position, sent.Position, 1E-6);
            Near(reference.AlignmentPoint, sent.AlignmentPoint, 1E-6);
        }

        [Fact]
        public void ATextChangedByCode_IsGivenItsFirstPointAgain_WhenItsHeightChanged()
        {
            CadDocument document = Blank();
            DxfDBText first = Made(document, "MC", 10.0, "Words");
            DxfDBText sent = SentByCode(document, first, "Words2");
            CadTextStart.RealignAdded(document, sent);
            string key = CadTextStart.KeyOf(sent);
            Assert.NotNull(key);
            sent.Height = 20.0;
            DxfDBText reference = Made(Blank(), "MC", 20.0, "Words3");
            sent.TextString = "Words3";

            CadTextStart.RealignChanged(document, sent, key);

            Near(reference.Position, sent.Position, 1E-6);
        }

        [Fact]
        public void ALineIsNotATextAndATextOnItsBaselineKeepsItsPoint()
        {
            CadDocument document = Blank();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var plain = new DxfDBText
            {
                Position = new GeoPoint3(7, 3, 0),
                Height = 10.0,
                TextString = "Plain",
            };
            document.Database.ModelSpace.AppendEntity(line);
            document.Database.ModelSpace.AppendEntity(plain);

            CadTextStart.RealignAdded(document, line);
            CadTextStart.RealignAdded(document, plain);

            Near(new GeoPoint3(7, 3, 0), plain.Position, 1E-12);
            Assert.Null(CadTextStart.KeyOf(line));
            Assert.Null(CadTextStart.KeyOf(plain));
            Assert.Throws<ArgumentNullException>(() => CadTextStart.RealignAdded(null, plain));
            Assert.Throws<ArgumentNullException>(() => CadTextStart.KeyOf(null));
        }
    }
}
