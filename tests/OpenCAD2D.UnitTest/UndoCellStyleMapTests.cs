using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// U gives back a table style as it was: the cell style map a save makes in its copy of the drawing is not left in the
    /// drawing read back, and a save after U writes the same bytes as before the edit.
    /// </summary>
    public class UndoCellStyleMapTests
    {
        [Theory]
        [InlineData("AC1021")]
        [InlineData("AC1027")]
        [InlineData("AC1032")]
        public void AfterU_TheTableStyleIsWithoutTheMapASaveMakes(string version)
        {
            var db = new DxfDatabase(version);
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 1, 0)));
            CadDocument document = CadDocument.From(db, "map.dxf");
            CadCommandSession session = Session(document);

            foreach (string line in new[] { "-TABLE", "2", "2", "0,0" })
            {
                session.FeedLine(line);
            }

            session.Escape();
            const string map =
                "(progn (setq d (dictsearch (namedobjdict) \"ACAD_TABLESTYLE\") s (dictsearch (cdr (assoc -1 d)) \"Standard\")) (princ (if (assoc 360 s) \"\\n#map\" \"\\n#none\")) (princ))";
            string Said()
            {
                session.FeedLine(map);
                return session.History.Last(l => l.Contains("#"));
            }

            string Saved(string target = null)
            {
                var stream = new MemoryStream();

                if (target == null)
                {
                    document.Database.Save(stream);
                }
                else
                {
                    document.Database.Save(stream, target);
                }

                return Encoding.UTF8.GetString(stream.ToArray());
            }

            Assert.Contains("#none", Said());
            string before = Saved();
            string before2004 = Saved("AC1018");

            session.FeedLine("LINE");
            session.FeedLine("0,0");
            session.FeedLine("5,5");
            session.FeedLine("");
            session.FeedLine("U");

            Assert.Equal(before, Saved());
            Assert.Equal(before2004, Saved("AC1018"));
            Assert.Contains("#none", Said());
        }
    }
}
