using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Objects pasted follow the UCS as AutoCAD 2021's WBLOCK and INSERT do (measured in accoreconsole): their coordinates to
    /// the UCS they were copied in are their coordinates to the UCS they are pasted in, at the insertion point.
    /// </summary>
    public class ClipboardUcsTests
    {
        private static (CadCommandSession session, CadDocument document, string handle) Copied(string turn)
        {
            var database = new DxfDatabase("AC1032");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            database.ModelSpace.AppendEntity(line);
            CadDocument document = CadDocument.From(database);
            CadCommandSession session = Session(document);
            session.Clipboard = new CadMemoryClipboard();
            Run(session, "UCS", "Z", turn);
            Run(session, "COPYBASE", "0,0", new[] { line.Handle }, Enter);
            return (session, document, line.Handle);
        }

        private static void Turn(CadCommandSession session, string by) => Run(session, "UCS", "Z", by);

        private static DxfLine Last(CadDocument document) => All<DxfLine>(document.ModelSpace).Last();

        [Theory]
        // Copied in a UCS turned 30 degrees, pasted in one turned 90: the line is turned 60 degrees.
        [InlineData("30", "60", 60.0)]
        // Back to the world: turned back by 30.
        [InlineData("30", "330", 330.0)]
        // The same UCS both times: moved and no more.
        [InlineData("30", "0", 0.0)]
        public void PasteClip_TurnsTheObjectsFromTheUcsCopiedInToTheOnePastedIn(
            string copied,
            string further,
            double angle
        )
        {
            (CadCommandSession session, CadDocument document, _) = Copied(copied);
            Turn(session, further);
            GeoPoint3 at = session.Ucs.ToWorld(new GeoPoint3(1000, 500, 0));

            Run(session, "PASTECLIP", "1000,500");

            double turned = angle * Math.PI / 180.0;
            Near(at, Last(document).StartPoint);
            Near(at + new GeoVector3(100 * Math.Cos(turned), 100 * Math.Sin(turned), 0), Last(document).EndPoint);
            Assert.True(document.Undo());
            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.True(document.Redo());
            Near(at, Last(document).StartPoint);
        }

        /// <summary>A viewport cannot be turned itself: pasted under a turned UCS it becomes what ROTATE makes of it.</summary>
        [Theory]
        [InlineData("30", false)]
        [InlineData("90", false)]
        [InlineData("30", true)]
        public void PasteClip_TurnsAViewportAsRotateDoes(string angle, bool clipped)
        {
            CadDocument source = Blank();
            CadCommandSession copied = Session(source);
            copied.Clipboard = new CadMemoryClipboard();
            source.CurrentSpace = source.Spaces[1];

            if (clipped)
            {
                Run(copied, "PLINE", "10,10", "110,10", "110,60", "60,90", "C");
                string boundary = All<DxfPolyline>(source.CurrentSpace).Single().Handle;
                Run(copied, "MV", "Object", new[] { boundary });
            }
            else
            {
                Run(copied, "MV", P(10, 10), P(110, 60));
            }

            Run(copied, "COPYBASE", "0,0", "ALL", Enter);

            string Pasted(bool turned)
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                session.Clipboard = copied.Clipboard;
                document.CurrentSpace = document.Spaces[1];

                if (turned)
                {
                    Run(session, "UCS", "Z", angle);
                    Run(session, "PASTECLIP", "0,0");
                }
                else
                {
                    Run(session, "PASTECLIP", "0,0");
                    Run(session, "ROTATE", "ALL", Enter, "0,0", angle);
                }

                DxfViewport viewport = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1);
                return FormattableString.Invariant(
                    $"{viewport.CenterPoint.X:F6} {viewport.CenterPoint.Y:F6} {viewport.Width:F6} {viewport.Height:F6} {viewport.TwistAngle:F6} {viewport.ViewHeight:F6} {viewport.ViewCenter.X:F6} {viewport.ViewCenter.Y:F6} {viewport.NonRectClipEntity != null}"
                );
            }

            Assert.Equal(Pasted(false), Pasted(true));
        }

        [Fact]
        public void PasteBlock_TurnsTheReference()
        {
            (CadCommandSession session, CadDocument document, _) = Copied("30");
            Turn(session, "60");
            GeoPoint3 at = session.Ucs.ToWorld(new GeoPoint3(1000, 500, 0));

            Run(session, "PASTEBLOCK", "1000,500");

            DxfBlockReference insert = All<DxfBlockReference>(document.ModelSpace).Last();
            Near(at, insert.Position);
            Assert.Equal(Math.PI / 3.0, insert.Rotation, 9);
        }

        [Fact]
        public void PasteOrig_LeavesTheObjectsWhereTheyWere()
        {
            (CadCommandSession session, _, _) = Copied("30");
            var other = CadDocument.From(new DxfDatabase("AC1032"));
            CadCommandSession second = Session(other);
            second.Clipboard = session.Clipboard;
            Run(second, "UCS", "Z", "90");

            Run(second, "PASTEORIG");

            Near(new GeoPoint3(0, 0, 0), Last(other).StartPoint);
            Near(new GeoPoint3(100, 0, 0), Last(other).EndPoint);
        }
    }
}
