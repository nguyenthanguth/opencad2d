using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Names typed with a space, at the prompts AutoCAD 2021 was asked about (accoreconsole): a layer state, a layer to
    /// delete or merge, and the view whose layer snapshot is edited take the whole line; a multiline style ends at the space.
    /// </summary>
    public class TypedNameSpaceTests
    {
        private static CadDocument Drawing(out CadCommandSession session)
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));
            CadDocument document = CadDocument.From(db, "names.dxf");
            session = Session(document);
            return document;
        }

        private static void Type(CadCommandSession session, params string[] lines)
        {
            foreach (string line in lines)
            {
                session.FeedLine(line);
            }
        }

        [Theory]
        [InlineData("R", "Unknown layer state name.")]
        [InlineData("D", "Unknown layer state name.")]
        public void ALayerStateTypedWithASpace_IsFound(string option, string refusal)
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Type(session, "-LAYER", "stAte", "Save", "st a", "", "", "");
            Type(session, "-LAYER", "stAte", option, "st a", "", "");

            Assert.DoesNotContain(refusal, session.History);
            Assert.Equal(option == "D", !session.History.Contains("st a") && !Has(session, "st a"));
        }

        private static bool Has(CadCommandSession session, string state)
        {
            int before = session.History.Count;
            Type(session, "-LAYER", "stAte", "?", "", "");
            return session.History.Skip(before).Any(l => l.Contains("\"" + state + "\"") || l.Trim() == state);
        }

        [Theory]
        [InlineData("LAYDEL")]
        [InlineData("LAYMRG")]
        public void TheLayerNamedAtLayerDeleteAndMerge_IsTypedWithASpace(string command)
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Type(session, "-LAYER", "New", "zz a", "New", "zz b", "");
            Type(session, command, "N", "zz a", "");

            Assert.DoesNotContain("Invalid Layer name.", session.History);

            if (command == "LAYMRG")
            {
                Type(session, "N", "zz b", "Yes");
            }
            else
            {
                Type(session, "Yes");
            }

            Assert.False(document.Database.LayerTable.Has("zz a"));
        }

        [Fact]
        public void TheViewWhoseLayerSnapshotIsEdited_IsTypedWithASpace()
        {
            Drawing(out CadCommandSession session);
            Type(session, "-VIEW", "Save", "vw a");
            Type(session, "-VIEW", "sEttings", "L", "vw a");

            Assert.DoesNotContain("No matching view names found.", session.History);
            session.Escape();
        }

        [Fact]
        public void AMultilineStyleName_EndsAtTheSpace()
        {
            Drawing(out CadCommandSession session);
            Type(session, "MLINE", "STyle");
            int before = session.History.Count;
            Type(session, "ml a");

            // AutoCAD reads "ml", then "a", each asked for again.
            Assert.Equal(2, session.History.Skip(before).Count(l => l.StartsWith("Enter mline style name or [?]")));
            session.Escape();
        }
    }
}
