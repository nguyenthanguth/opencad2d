using System;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 parity tests for audit45 MLEADER findings (rows #1, #2, #3, #9, #16):
    /// style defaults and default text, vertical/side attachment layout and TextAlignAlwaysLeft,
    /// multi-point/unlimited Landing-first and Content-first leaders with angle constraints,
    /// Options validation loops/messages, and prompt default transitions.
    /// </summary>
    public sealed class Audit45MLeaderParityTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfMLeaderStyle AddCustomStyle(
            CadDocument document,
            string name,
            Action<DxfMLeaderStyle> configure
        )
        {
            Assert.True(CadMLeaderStyleEditor.Add(document, name, "Standard").Succeeded);
            DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(document.Database, name);
            style.TextHeight = 0.18;
            style.ArrowSize = 0.18;
            style.DoglegLength = 0.36;
            style.LandingGap = 0.09;
            configure(style);
            document.Database.MLeaderstyle = name;
            return style;
        }

        private static GeoPoint3 ReadContextBasePoint(DxfDatabase database, string handle)
        {
            string[] lines = database.ToText().Replace("\r\n", "\n").Split('\n');

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i].Trim() != "0" || lines[i + 1].Trim() != "MULTILEADER")
                {
                    continue;
                }

                bool matched = false;
                bool inContext = false;
                double x = double.NaN;
                double y = double.NaN;
                double z = double.NaN;

                for (int j = i + 2; j + 1 < lines.Length; j += 2)
                {
                    string code = lines[j].Trim();
                    string value = lines[j + 1].Trim();

                    if (code == "0")
                    {
                        break;
                    }

                    if (!inContext && code == "5" && string.Equals(value, handle, StringComparison.OrdinalIgnoreCase))
                    {
                        matched = true;
                    }
                    else if (matched && code == "300" && value == "CONTEXT_DATA{")
                    {
                        inContext = true;
                    }
                    else if (inContext)
                    {
                        if (code == "10" && double.IsNaN(x))
                        {
                            x = double.Parse(value, CultureInfo.InvariantCulture);
                        }
                        else if (code == "20" && double.IsNaN(y))
                        {
                            y = double.Parse(value, CultureInfo.InvariantCulture);
                        }
                        else if (code == "30" && double.IsNaN(z))
                        {
                            z = double.Parse(value, CultureInfo.InvariantCulture);
                            return new GeoPoint3(x, y, z);
                        }
                    }
                }
            }

            throw new InvalidOperationException($"CONTEXT_DATA 10 not found for MULTILEADER {handle}.");
        }

        #region Row 1 - Style defaults (MaxPoints, Angles, DefaultMText)

        [Fact]
        public void Row01_MLeader_ReadsMaxPointsAndAngleConstraintsFromCurrentStyle()
        {
            CadDocument document = BlankWithMLeaderStyle();
            AddCustomStyle(document, "CMLS_ANG", s =>
            {
                s.MaxLeaderSegmentsPoints = 3;
                s.FirstSegmentAngleConstraint = DxfAngleConstraint.Degrees045;
                s.SecondSegmentAngleConstraint = DxfAngleConstraint.Degrees030;
            });

            CadCommandSession session = Start(document, "MLEADER", "O", "M");
            Assert.Equal("Enter the maximum points for leader line <3>:", session.PromptText);
            Run(session, Enter, "F");
            Assert.Equal("Enter first angle constraint <45>:", session.PromptText);
            Run(session, Enter, "S");
            Assert.Equal("Enter second angle constraint <30>:", session.PromptText);
            Run(session, Enter, "X");

            // Segment 1 from (0,0) to (10,8) snaps to 45 deg -> (9,9); segment 2 from (9,9) to (19,11) snaps to 0 deg (mult of 30) -> (19,9).
            Run(session, P(0, 0));
            Assert.Equal("Specify next point:", session.PromptText);
            Run(session, P(10, 8));
            Assert.Equal("Specify leader landing location:", session.PromptText);
            Run(session, P(19, 11), "Styled");
            Assert.False(session.IsRunning);

            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Assert.Equal(3, mleader.VerticesCount(0));
            Near(new GeoPoint3(0, 0, 0), mleader.GetVertex(0, 0), 1E-6);
            Near(new GeoPoint3(9, 9, 0), mleader.GetVertex(0, 1), 1E-6);
            Near(new GeoPoint3(19, 9, 0), mleader.GetVertex(0, 2), 1E-6);
            AssertReopens(document);
        }

        [Fact]
        public void Row01_MLeader_DefaultMText_PromptsOverwriteInAllPlacementOrders()
        {
            CadDocument document = BlankWithMLeaderStyle();
            AddCustomStyle(document, "CMLS_DEF", s =>
            {
                s.DefaultMText = new DxfMText { Contents = "DEF_NOTE" };
            });

            // Arrowhead first, No (default) keeps DEF_NOTE.
            CadCommandSession session = Start(document, "MLEADER", P(0, 0), P(10, 10));
            Assert.Equal("Overwrite default text [Yes/No] <No>:", session.PromptText);
            Run(session, "N");
            Assert.False(session.IsRunning);
            Assert.Equal("DEF_NOTE", All<DxfMLeader>(document.ModelSpace).Last().MText.Contents);

            // Arrowhead first, Yes asks Enter text:.
            Run(session, "MLEADER", P(0, 20), P(10, 30), "Y");
            Assert.Equal("Enter text:", session.PromptText);
            Run(session, "Custom1");
            Assert.False(session.IsRunning);
            Assert.Equal("Custom1", All<DxfMLeader>(document.ModelSpace).Last().MText.Contents);

            // Landing first also asks Overwrite default text [Yes/No] <No>:.
            Run(session, "MLEADER", "L", P(20, 0), P(0, 0));
            Assert.Equal("Overwrite default text [Yes/No] <No>:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("DEF_NOTE", All<DxfMLeader>(document.ModelSpace).Last().MText.Contents);

            // Content first with DefaultMText offers OVerwrite and uses DEF_NOTE directly when picking a point.
            Run(session, "MLEADER", "C");
            Assert.Equal(
                "Specify insertion point for text or [OVerwrite/leader arrowHead first/leader Landing first/Options] <Options>:",
                session.PromptText
            );
            Run(session, P(30, 20), P(10, 0));
            Assert.False(session.IsRunning);
            Assert.Equal("DEF_NOTE", All<DxfMLeader>(document.ModelSpace).Last().MText.Contents);

            // Content first with OVerwrite switches to Specify first corner of text -> opposite corner -> Enter text.
            Run(session, "MLEADER", "OV");
            Assert.Equal(
                "Specify first corner of text or [leader arrowHead first/leader Landing first/Options] <Options>:",
                session.PromptText
            );
            Run(session, P(30, 40), P(45, 30), "Overwritten", P(10, 20));
            Assert.False(session.IsRunning);
            Assert.Equal("Overwritten", All<DxfMLeader>(document.ModelSpace).Last().MText.Contents);
            AssertReopens(document);
        }

        #endregion

        #region Row 2 - Vertical attachment, Left/Right attachments, TextAlignAlwaysLeft

        [Fact]
        public void Row02_LandWords_VerticalAttachment_AboveBelowMultilineAndAlwaysLeft()
        {
            // Default txt style (no descender / top overshoot): matches AutoCAD 2021 probe2b (txt.shx) vertical numbers.
            CadDocument txtDoc = BlankWithMLeaderStyle();
            AddCustomStyle(txtDoc, "CMLSV", s =>
            {
                s.TextAttachmentDirection = DxfTextAttachmentDirection.AttachmentVertical;
                s.SetTextAttachmentType(DxfTextAttachmentType.AttachmentCenter, DxfLeaderDirectionType.BottomLeader);
                s.SetTextAttachmentType(DxfTextAttachmentType.AttachmentCenter, DxfLeaderDirectionType.TopLeader);
            });

            // Above (landing.Y >= arrow.Y): TopCenter at (10, 10 + 0.09 + 0.18 = 10.27), CONTEXT_DATA 10 at (10, 10), no horizontal dogleg.
            Run(Session(txtDoc), "MLEADER", P(0, 0), P(10, 10), "B-12");
            DxfMLeader above = All<DxfMLeader>(txtDoc.ModelSpace).Last();
            Assert.Equal(DxfAttachmentPoint.TopCenter, above.MText.Attachment);
            Near(new GeoPoint3(10.0, 10.27, 0.0), above.MText.Location, Tolerance.Default.EqualPoint);
            Near(
                new GeoPoint3(10.0, 10.0, 0.0),
                ReadContextBasePoint(txtDoc.Database, above.Handle),
                Tolerance.Default.EqualPoint
            );
            Assert.Equal(new GeoPoint3(0, 0, 0), above.GetFirstVertex(0));
            Assert.Equal(new GeoPoint3(10, 10, 0), above.GetLastVertex(0));
            // Explode draws no dogleg DxfLine and a single leader polyline.
            Assert.Empty(above.Explode().OfType<DxfLine>());
            Assert.Single(above.Explode().OfType<DxfPolyline>());

            // Below (landing.Y < arrow.Y): TopCenter at (10, 9.91), CONTEXT_DATA 10 at (10, 9.64) (AutoCAD probe2b:223), dogleg dir (-1, 0, 0).
            Run(Session(txtDoc), "MLEADER", P(0, 20), P(10, 10), "B-12");
            DxfMLeader below = All<DxfMLeader>(txtDoc.ModelSpace).Last();
            Assert.Equal(DxfAttachmentPoint.TopCenter, below.MText.Attachment);
            Near(new GeoPoint3(10.0, 9.91, 0.0), below.MText.Location, Tolerance.Default.EqualPoint);
            Near(
                new GeoPoint3(10.0, 9.64, 0.0),
                ReadContextBasePoint(txtDoc.Database, below.Handle),
                Tolerance.Default.EqualPoint
            );
            Assert.Equal(new GeoVector3(-1, 0, 0), below.GetDogleg(0));

            // 2-line above and below: whole = 0.18 + 5/3 * 0.18 = 0.48 -> above Y = 10.57, 10 = (10, 10); below Y = 9.91, 10 = (10, 9.34) (probe2b:577).
            Run(Session(txtDoc), "MLEADER", P(0, 0), P(10, 10), "L1\\PL2");
            DxfMLeader above2 = All<DxfMLeader>(txtDoc.ModelSpace).Last();
            Near(new GeoPoint3(10.0, 10.57, 0.0), above2.MText.Location, Tolerance.Default.EqualPoint);
            Near(
                new GeoPoint3(10.0, 10.0, 0.0),
                ReadContextBasePoint(txtDoc.Database, above2.Handle),
                Tolerance.Default.EqualPoint
            );

            Run(Session(txtDoc), "MLEADER", P(0, 20), P(10, 10), "L1\\PL2");
            DxfMLeader below2 = All<DxfMLeader>(txtDoc.ModelSpace).Last();
            Near(new GeoPoint3(10.0, 9.91, 0.0), below2.MText.Location, Tolerance.Default.EqualPoint);
            Near(
                new GeoPoint3(10.0, 9.34, 0.0),
                ReadContextBasePoint(txtDoc.Database, below2.Handle),
                Tolerance.Default.EqualPoint
            );

            // Vertical + TextAlignAlwaysLeft = true with unread txt font: uses OpenCAD2D's 0.7 * height * chars fallback
            // width estimate (0.7 * 0.18 * 5 = 0.63 -> half = 0.315 -> X = 9.685; AutoCAD's txt.shx gives 9.58).
            AddCustomStyle(txtDoc, "CMLSV_AL_TXT", s =>
            {
                s.TextAttachmentDirection = DxfTextAttachmentDirection.AttachmentVertical;
                s.TextAlignAlwaysLeft = true;
            });
            Run(Session(txtDoc), "MLEADER", P(0, 0), P(10, 10), "HELLO");
            DxfMLeader vertAlTxt = All<DxfMLeader>(txtDoc.ModelSpace).Last();
            Assert.Equal(DxfAttachmentPoint.TopLeft, vertAlTxt.MText.Attachment);
            Near(new GeoPoint3(9.685, 10.27, 0.0), vertAlTxt.MText.Location, Tolerance.Default.EqualPoint);
            Near(
                new GeoPoint3(10.0, 10.0, 0.0),
                ReadContextBasePoint(txtDoc.Database, vertAlTxt.Handle),
                Tolerance.Default.EqualPoint
            );
            AssertReopens(txtDoc);

            // Vertical + TextAlignAlwaysLeft = true with measured arial.ttf font: TopLeft shifted left by exact half measured width.
            CadDocument document = BlankWithMLeaderStyle();
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            Assert.True(
                CadDimensionWords.TryMeasure(
                    document.Database.TextStyleTable["Standard"],
                    "B-12",
                    0.18,
                    out double b12Width,
                    out _
                )
            );
            AddCustomStyle(document, "CMLSV_AL", s =>
            {
                s.TextAttachmentDirection = DxfTextAttachmentDirection.AttachmentVertical;
                s.TextAlignAlwaysLeft = true;
            });
            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "B-12");
            DxfMLeader vertAl = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(DxfAttachmentPoint.TopLeft, vertAl.MText.Attachment);
            Near(
                new GeoPoint3(10.0 - (b12Width / 2.0), 10.2707, 0.0),
                vertAl.MText.Location,
                Tolerance.Default.EqualPoint
            );
            Near(
                new GeoPoint3(10.0, 10.0, 0.0),
                ReadContextBasePoint(document.Database, vertAl.Handle),
                Tolerance.Default.EqualPoint
            );
            AssertReopens(document);
        }

        [Fact]
        public void Row02_LandWords_HorizontalAttachmentsAndTextAlignAlwaysLeft()
        {
            CadDocument document = BlankWithMLeaderStyle();
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            AddCustomStyle(document, "CMLS1", s =>
            {
                s.DoglegLength = 1.2;
                s.SetTextAttachmentType(DxfTextAttachmentType.AttachmentTopOfTop, DxfLeaderDirectionType.LeftLeader);
                s.SetTextAttachmentType(DxfTextAttachmentType.AttachmentAllLine, DxfLeaderDirectionType.RightLeader);
                s.TextAlignAlwaysLeft = true;
            });

            // Right of arrow (LeftLeader = TopOfTop): Y = 10.0 (not 10.09), X = 10 + 1.2 + 0.09 = 11.29, TopLeft.
            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "B-12");
            DxfMLeader rightSide = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(DxfAttachmentPoint.TopLeft, rightSide.MText.Attachment);
            Assert.Equal(11.29, rightSide.MText.Location.X, 6);
            Assert.Equal(10.0, rightSide.MText.Location.Y, 6);
            Assert.Equal("B-12", rightSide.MText.Contents);

            // Left of arrow (RightLeader = AllLine, TextAlignAlwaysLeft = true):
            // \L prepended, Y = 10 + 0.18 + 0.18/5 = 10.216, TopLeft at exact 40 - 1.29 - measuredWidth.
            Assert.True(
                CadDimensionWords.TryMeasure(
                    document.Database.TextStyleTable["Standard"],
                    "B-12",
                    0.18,
                    out double b12Width,
                    out _
                )
            );
            Run(Session(document), "MLEADER", P(50, 0), P(40, 10), "B-12");
            DxfMLeader leftSide = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(DxfAttachmentPoint.TopLeft, leftSide.MText.Attachment);
            Assert.StartsWith("\\L", leftSide.MText.Contents, StringComparison.Ordinal);
            Near(new GeoPoint3(38.71 - b12Width, 10.216, 0.0), leftSide.MText.Location, Tolerance.Default.EqualPoint);

            // AttachmentMiddle (2) on 2-line Arial text: ink stack 0.4807 -> Y = 10 + 0.4807 / 2 = 10.2404.
            AddCustomStyle(document, "CMLS_MID", s =>
            {
                s.SetTextAttachmentType(DxfTextAttachmentType.AttachmentMiddle, DxfLeaderDirectionType.LeftLeader);
            });
            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "L1\\PL2");
            DxfMLeader mid2 = All<DxfMLeader>(document.ModelSpace).Last();
            Near(new GeoPoint3(10.45, 10.2404, 0.0), mid2.MText.Location, Tolerance.Default.EqualPoint);

            // AttachmentBottomOfBottom (4) on 2-line Arial text: ink stack 0.4807 -> Y = 10.4807.
            AddCustomStyle(document, "CMLS_BOT", s =>
            {
                s.SetTextAttachmentType(
                    DxfTextAttachmentType.AttachmentBottomOfBottom,
                    DxfLeaderDirectionType.LeftLeader
                );
            });
            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "L1\\PL2");
            DxfMLeader bot2 = All<DxfMLeader>(document.ModelSpace).Last();
            Near(new GeoPoint3(10.45, 10.4807, 0.0), bot2.MText.Location, Tolerance.Default.EqualPoint);
            AssertReopens(document);
        }

        [Fact]
        public void Row02_LandWords_ArialDescenders_VerticalAndHorizontalAttachmentsMatchAutoCad()
        {
            // AutoCAD 2021 probe4-arial-descenders.utf8.txt (arial.ttf, h=0.18, gap=0.09, dogleg=0.36, landing=(10,10)):
            // Vertical stacks by the ink box (ActualHeight, including top-cap overshoot for HELLO / B-12 and 2-line pitch 0.4807),
            // and horizontal attachments 1..8 use the last line's baseline descender depth (0.05292 for gjpqy > h/5 = 0.036).
            CadDocument document = BlankWithMLeaderStyle();
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            AddCustomStyle(document, "VA_ARIAL", s =>
            {
                s.TextAttachmentDirection = DxfTextAttachmentDirection.AttachmentVertical;
                s.SetTextAttachmentType(DxfTextAttachmentType.AttachmentCenter, DxfLeaderDirectionType.BottomLeader);
                s.SetTextAttachmentType(DxfTextAttachmentType.AttachmentCenter, DxfLeaderDirectionType.TopLeader);
            });

            // Vertical above/below: HELLO (probe4:111-112), B-12 (probe4:135-136), gjpqy (probe4:123-124),
            // L1\Pgjpqy (probe4:147-148), gjpqy\PL2 (probe4:159-160). All asserted at AutoCAD's numbers with Tolerance.Default.EqualPoint.
            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "HELLO");
            DxfMLeader vHelloAbove = All<DxfMLeader>(document.ModelSpace).Last();
            Near(new GeoPoint3(10.0, 10.2763, 0.0), vHelloAbove.MText.Location, Tolerance.Default.EqualPoint);
            Near(
                new GeoPoint3(10.0, 10.0, 0.0),
                ReadContextBasePoint(document.Database, vHelloAbove.Handle),
                Tolerance.Default.EqualPoint
            );

            Run(Session(document), "MLEADER", P(0, 20), P(10, 10), "HELLO");
            DxfMLeader vHelloBelow = All<DxfMLeader>(document.ModelSpace).Last();
            Near(new GeoPoint3(10.0, 9.91, 0.0), vHelloBelow.MText.Location, Tolerance.Default.EqualPoint);
            Near(
                new GeoPoint3(10.0, 9.63374, 0.0),
                ReadContextBasePoint(document.Database, vHelloBelow.Handle),
                Tolerance.Default.EqualPoint
            );

            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "B-12");
            DxfMLeader vB12Above = All<DxfMLeader>(document.ModelSpace).Last();
            Near(new GeoPoint3(10.0, 10.2707, 0.0), vB12Above.MText.Location, Tolerance.Default.EqualPoint);

            Run(Session(document), "MLEADER", P(0, 20), P(10, 10), "B-12");
            DxfMLeader vB12Below = All<DxfMLeader>(document.ModelSpace).Last();
            Near(
                new GeoPoint3(10.0, 9.63926, 0.0),
                ReadContextBasePoint(document.Database, vB12Below.Handle),
                Tolerance.Default.EqualPoint
            );

            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "gjpqy");
            DxfMLeader vAbove = All<DxfMLeader>(document.ModelSpace).Last();
            Near(new GeoPoint3(10.0, 10.3229, 0.0), vAbove.MText.Location, Tolerance.Default.EqualPoint);
            Near(
                new GeoPoint3(10.0, 10.0, 0.0),
                ReadContextBasePoint(document.Database, vAbove.Handle),
                Tolerance.Default.EqualPoint
            );

            Run(Session(document), "MLEADER", P(0, 20), P(10, 10), "gjpqy");
            DxfMLeader vBelow = All<DxfMLeader>(document.ModelSpace).Last();
            Near(new GeoPoint3(10.0, 9.91, 0.0), vBelow.MText.Location, Tolerance.Default.EqualPoint);
            Near(
                new GeoPoint3(10.0, 9.58708, 0.0),
                ReadContextBasePoint(document.Database, vBelow.Handle),
                Tolerance.Default.EqualPoint
            );

            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "L1\\Pgjpqy");
            DxfMLeader vBottomDescAbove = All<DxfMLeader>(document.ModelSpace).Last();
            Near(new GeoPoint3(10.0, 10.6237, 0.0), vBottomDescAbove.MText.Location, Tolerance.Default.EqualPoint);

            Run(Session(document), "MLEADER", P(0, 20), P(10, 10), "L1\\Pgjpqy");
            DxfMLeader vBottomDescBelow = All<DxfMLeader>(document.ModelSpace).Last();
            Near(
                new GeoPoint3(10.0, 9.28634, 0.0),
                ReadContextBasePoint(document.Database, vBottomDescBelow.Handle),
                Tolerance.Default.EqualPoint
            );

            Run(Session(document), "MLEADER", P(0, 0), P(10, 10), "gjpqy\\PL2");
            DxfMLeader vTopDescAbove = All<DxfMLeader>(document.ModelSpace).Last();
            Near(new GeoPoint3(10.0, 10.5707, 0.0), vTopDescAbove.MText.Location, Tolerance.Default.EqualPoint);

            Run(Session(document), "MLEADER", P(0, 20), P(10, 10), "gjpqy\\PL2");
            DxfMLeader vTopDescBelow = All<DxfMLeader>(document.ModelSpace).Last();
            Near(
                new GeoPoint3(10.0, 9.33926, 0.0),
                ReadContextBasePoint(document.Database, vTopDescBelow.Handle),
                Tolerance.Default.EqualPoint
            );

            // Horizontal ATT=1, 5, 6, 8 with gjpqy, gjpqy\PL2, L1\Pgjpqy (exact AutoCAD probe4:210-332 numbers).
            var cases = new (DxfTextAttachmentType Att, string Text, double ExpectedY)[]
            {
                (DxfTextAttachmentType.AttachmentMiddleOfTop, "gjpqy", 10.1165),
                (DxfTextAttachmentType.AttachmentMiddleOfTop, "gjpqy\\PL2", 10.09),
                (DxfTextAttachmentType.AttachmentMiddleOfTop, "L1\\Pgjpqy", 10.1165),
                (DxfTextAttachmentType.AttachmentBottomLine, "gjpqy", 10.2329),
                (DxfTextAttachmentType.AttachmentBottomLine, "gjpqy\\PL2", 10.5167),
                (DxfTextAttachmentType.AttachmentBottomLine, "L1\\Pgjpqy", 10.5337),
                (DxfTextAttachmentType.AttachmentBottomOfTopLine, "gjpqy", 10.2329),
                (DxfTextAttachmentType.AttachmentBottomOfTopLine, "gjpqy\\PL2", 10.216),
                (DxfTextAttachmentType.AttachmentBottomOfTopLine, "L1\\Pgjpqy", 10.2329),
                (DxfTextAttachmentType.AttachmentAllLine, "gjpqy", 10.2329),
                (DxfTextAttachmentType.AttachmentAllLine, "gjpqy\\PL2", 10.216),
                (DxfTextAttachmentType.AttachmentAllLine, "L1\\Pgjpqy", 10.2329),
            };

            foreach (var item in cases)
            {
                string styleName = "HA_" + (int)item.Att;

                if (CadMLeaderStyleEditor.Find(document.Database, styleName) == null)
                {
                    AddCustomStyle(document, styleName, s =>
                    {
                        s.SetTextAttachmentType(item.Att, DxfLeaderDirectionType.LeftLeader);
                        s.SetTextAttachmentType(item.Att, DxfLeaderDirectionType.RightLeader);
                    });
                }
                else
                {
                    document.Database.MLeaderstyle = styleName;
                }

                Run(Session(document), "MLEADER", P(0, 0), P(10, 10), item.Text);
                DxfMLeader ml = All<DxfMLeader>(document.ModelSpace).Last();
                Near(new GeoPoint3(10.45, item.ExpectedY, 0.0), ml.MText.Location, Tolerance.Default.EqualPoint);
            }

            AssertReopens(document);
        }

        [Fact]
        public void Row02_StandardStyle_RightAttachmentMatchesTemplateAndNoStyleDrawing()
        {
            // AutoCAD 2021 templates (acadiso.dwt / acad.dwt) keep Standard 178 = 1 (AttachmentMiddleOfTop).
            Assert.Equal(DxfTextAttachmentType.AttachmentMiddleOfTop, new CadMLeaderStyleSettings().RightAttachment);
            // A metric drawing read with no multileader style gets the same no-style Standard (measured in accoreconsole on a DXF with
            // MEASUREMENT 1: text and arrows 4, gap 2, landing 0.36, break 0.125, right attachment 178 = 6).

            CadDocument metricBlank = Blank();
            Run(Session(metricBlank), "MLEADER", P(50, 0), P(30, 20), "B-12");
            DxfMLeaderStyle metricStandard = CadMLeaderStyleEditor.Find(metricBlank.Database, "Standard");
            Assert.Equal(
                DxfTextAttachmentType.AttachmentBottomOfTopLine,
                metricStandard.GetTextAttachmentType(DxfLeaderDirectionType.RightLeader)
            );
            DxfMLeader metricLeft = Assert.Single(All<DxfMLeader>(metricBlank.ModelSpace));
            Near(
                new GeoPoint3(
                    30.0 - metricStandard.DoglegLength - metricStandard.LandingGap,
                    20.0 + metricStandard.TextHeight + (metricStandard.TextHeight / 5.0),
                    0.0
                ),
                metricLeft.MText.Location,
                Tolerance.Default.EqualPoint
            );

            // Fixture BlankWithMLeaderStyle matches the template Standard (178 = 1).
            CadDocument fixture = BlankWithMLeaderStyle();
            DxfMLeaderStyle fixtureStandard = CadMLeaderStyleEditor.Find(fixture.Database, "Standard");
            Assert.Equal(
                DxfTextAttachmentType.AttachmentMiddleOfTop,
                fixtureStandard.GetTextAttachmentType(DxfLeaderDirectionType.RightLeader)
            );

            // An imperial drawing read with no multileader style gets AutoCAD 2021's no-style Standard (01-mleader.utf8.txt:82:
            // text/arrow 0.18, dogleg 0.36, gap 0.09, break 0.125, right attachment 178 = 6 AttachmentBottomOfTopLine -> h + h/5).
            var imperialDb = new DxfDatabase("AC1027") { Measurement = DxfMeasurementValue.English };
            CadDocument imperialNoStyle = CadDocument.From(imperialDb, "no-style-imperial.dxf");
            Run(Session(imperialNoStyle), "MLEADER", P(50, 0), P(30, 20), "B-12");
            DxfMLeaderStyle imperialStandard = CadMLeaderStyleEditor.Find(imperialNoStyle.Database, "Standard");
            Assert.Equal(
                DxfTextAttachmentType.AttachmentBottomOfTopLine,
                imperialStandard.GetTextAttachmentType(DxfLeaderDirectionType.RightLeader)
            );
            DxfMLeader imperialLeft = Assert.Single(All<DxfMLeader>(imperialNoStyle.ModelSpace));
            Near(
                new GeoPoint3(
                    30.0 - imperialStandard.DoglegLength - imperialStandard.LandingGap,
                    20.0 + imperialStandard.TextHeight + (imperialStandard.TextHeight / 5.0),
                    0.0
                ),
                imperialLeft.MText.Location,
                Tolerance.Default.EqualPoint
            );
            AssertReopens(metricBlank);
            AssertReopens(imperialNoStyle);
        }

        #endregion

        #region Row 3 - Maxpoints > 2 and 0 in Landing/Content first, angles, right-side MText, Block landing

        [Fact]
        public void Row03_LandingFirstAndContentFirst_SupportMaxPoints3And4And0AndAngleMapping()
        {
            CadDocument document = BlankWithMLeaderStyle();
            DxfMLeaderStyle std = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            std.TextHeight = 0.18;
            std.DoglegLength = 0.36;
            std.LandingGap = 0.09;

            // Arrowhead first with Maxpoints = 0 disables angle constraints (F=45, S=30 ignored).
            CadCommandSession session = Start(
                document,
                "MLEADER",
                "O",
                "L",
                "S",
                "C",
                "N",
                "M",
                "0",
                "F",
                "45",
                "S",
                "30",
                "X",
                P(0, 60),
                P(10, 62),
                P(20, 69),
                Enter
            );
            Assert.False(session.IsRunning);
            DxfMLeader ahM0 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(3, ahM0.VerticesCount(0));
            Near(new GeoPoint3(0, 60, 0), ahM0.GetVertex(0, 0), 1E-6);
            Near(new GeoPoint3(10, 62, 0), ahM0.GetVertex(0, 1), 1E-6);
            Near(new GeoPoint3(20, 69, 0), ahM0.GetVertex(0, 2), 1E-6);

            // Landing first with M=3, F=30, S=45:
            // AutoCAD 2021 probe3b LF_M3_F30_S45: landing (50,20), next (40,24) -> S=45 snaps to (40,20),
            // arrowhead (30,28) -> F=30 snaps to (29.035898, 26.330127).
            Run(session, "MLEADER", "O", "M", "3", "F", "30", "S", "45", "X", "L", P(50, 20));
            Assert.Equal("Specify next point:", session.PromptText);
            Run(session, P(40, 24));
            Assert.Equal("Specify leader arrowhead location:", session.PromptText);
            Run(session, P(30, 28));
            Assert.False(session.IsRunning);
            DxfMLeader lfM3 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(3, lfM3.VerticesCount(0));
            Near(new GeoPoint3(29.035898, 26.330127, 0), lfM3.GetVertex(0, 0), 1E-4);
            Near(new GeoPoint3(40, 20, 0), lfM3.GetVertex(0, 1), 1E-4);
            Near(new GeoPoint3(50, 20, 0), lfM3.GetVertex(0, 2), 1E-4);

            // Landing first with M=4, F=30, S=45:
            // AutoCAD 2021 probe3b LF_M4_F30_S45: (50,40) -> (40,44) unconstrained -> (30,48) S=45 -> (30,44) -> (20,52) F=30 -> (19.0359, 50.3301).
            Run(session, "MLEADER", "O", "M", "4", "X", P(50, 40), P(40, 44), P(30, 48), P(20, 52));
            Assert.False(session.IsRunning);
            DxfMLeader lfM4 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(4, lfM4.VerticesCount(0));
            Near(new GeoPoint3(19.035898, 50.330127, 0), lfM4.GetVertex(0, 0), 1E-4);
            Near(new GeoPoint3(30, 44, 0), lfM4.GetVertex(0, 1), 1E-4);
            Near(new GeoPoint3(40, 44, 0), lfM4.GetVertex(0, 2), 1E-4);
            Near(new GeoPoint3(50, 40, 0), lfM4.GetVertex(0, 3), 1E-4);

            // Landing first with M=0: asks "Specify next point or [End] <End>:", unconstrained, reversed to arrow..landing.
            Run(session, "MLEADER", "O", "M", "0", "X", P(50, 80));
            Assert.Equal("Specify next point or [End] <End>:", session.PromptText);
            Run(session, P(40, 82), P(30, 90), Enter);
            Assert.False(session.IsRunning);
            DxfMLeader lfM0 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(3, lfM0.VerticesCount(0));
            Near(new GeoPoint3(30, 90, 0), lfM0.GetVertex(0, 0), 1E-6);
            Near(new GeoPoint3(40, 82, 0), lfM0.GetVertex(0, 1), 1E-6);
            Near(new GeoPoint3(50, 80, 0), lfM0.GetVertex(0, 2), 1E-6);

            // Content first MText with M=3, F=30, S=45:
            // AutoCAD 2021 probe3b CF_MTXT_M3_F30_S45: landing (99.55, -0.09), next (90,4) -> (92.73, 6.73), arrow (80,8) -> (80, 6.73).
            Run(
                session,
                "MLEADER",
                "O",
                "C",
                "M",
                "M",
                "3",
                "F",
                "30",
                "S",
                "45",
                "X",
                "C",
                P(100, 0),
                P(115, -10),
                "CF3"
            );
            Assert.Equal("Specify next point:", session.PromptText);
            Run(session, P(90, 4));
            Assert.Equal("Specify leader arrowhead location:", session.PromptText);
            Run(session, P(80, 8));
            Assert.False(session.IsRunning);
            DxfMLeader cfM3 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(3, cfM3.VerticesCount(0));
            Near(new GeoPoint3(80, 6.73, 0), cfM3.GetVertex(0, 0), 1E-2);
            Near(new GeoPoint3(92.73, 6.73, 0), cfM3.GetVertex(0, 1), 1E-2);
            Near(new GeoPoint3(99.55, -0.09, 0), cfM3.GetVertex(0, 2), 1E-2);

            // Content first MText with M=0: asks "Specify next point or [End] <End>:", unconstrained.
            Run(session, "MLEADER", "O", "M", "0", "X", P(100, 60), P(115, 50), "CFM0");
            Assert.Equal("Specify next point or [End] <End>:", session.PromptText);
            Run(session, P(90, 62), P(80, 65), Enter);
            Assert.False(session.IsRunning);
            DxfMLeader cfM0 = All<DxfMLeader>(document.ModelSpace).Last();
            Assert.Equal(3, cfM0.VerticesCount(0));
            Near(new GeoPoint3(80, 65, 0), cfM0.GetVertex(0, 0), 1E-6);
            Near(new GeoPoint3(90, 62, 0), cfM0.GetVertex(0, 1), 1E-6);
            AssertReopens(document);
        }

        [Fact]
        public void Row03_ContentFirst_MTextArrowOnRightAndBlockAngleFromLanding()
        {
            // Unread default txt font in the metric template fixture (RightAttachment = 1 -> rightBelow = h/2 = 0.09):
            // uses OpenCAD2D's 0.7 * height * chars width estimate (0.7 * 0.18 * 8 = 1.008, NOT AutoCAD txt.shx 1.26)
            // so the words stay near boxLeft = 100 instead of jumping to boxRight = 115.
            CadDocument defaultDoc = BlankWithMLeaderStyle();
            DxfMLeaderStyle defaultStd = CadMLeaderStyleEditor.Find(defaultDoc.Database, "Standard");
            defaultStd.TextHeight = 0.18;
            defaultStd.DoglegLength = 0.36;
            defaultStd.LandingGap = 0.09;

            CadCommandSession defaultSession = Start(
                defaultDoc,
                "MLEADER",
                "C",
                P(100, 100),
                P(115, 90),
                "RightArr",
                P(130, 110)
            );
            Assert.False(defaultSession.IsRunning);
            DxfMLeader cfDefault = Assert.Single(All<DxfMLeader>(defaultDoc.ModelSpace));
            Assert.Equal(DxfAttachmentPoint.TopRight, cfDefault.MText.Attachment);
            Near(new GeoPoint3(101.008, 100.0, 0.0), cfDefault.MText.Location, Tolerance.Default.EqualPoint);
            Near(new GeoPoint3(101.458, 99.91, 0.0), cfDefault.GetLastVertex(0), Tolerance.Default.EqualPoint);
            AssertReopens(defaultDoc);

            // Unread txt font in an imperial no-style drawing (Standard 178 = 6 -> rightBelow = h + h/5 = 0.216):
            // 0.7 * height estimate puts MText at (101.008, 100) and landing at (101.458, 99.784)
            // (AutoCAD with txt.shx gives (101.26, 100) and (101.71, 99.76)).
            CadDocument noStyleImp = CadDocument.From(
                new DxfDatabase("AC1027") { Measurement = DxfMeasurementValue.English },
                "cf-right-imperial.dxf"
            );
            CadCommandSession impSession = Start(
                noStyleImp,
                "MLEADER",
                "C",
                P(100, 100),
                P(115, 90),
                "RightArr",
                P(130, 110)
            );
            Assert.False(impSession.IsRunning);
            DxfMLeader cfImp = Assert.Single(All<DxfMLeader>(noStyleImp.ModelSpace));
            Assert.Equal(DxfAttachmentPoint.TopRight, cfImp.MText.Attachment);
            Near(new GeoPoint3(101.008, 100.0, 0.0), cfImp.MText.Location, Tolerance.Default.EqualPoint);
            Near(new GeoPoint3(101.458, 99.784, 0.0), cfImp.GetLastVertex(0), Tolerance.Default.EqualPoint);
            AssertReopens(noStyleImp);

            // Measured TrueType font (arial.ttf) with RightAttachment = 6: exact measured width and descender depth
            // from 'g' (depth 0.05292 -> rightBelow 0.23292 -> landing Y 99.76708).
            CadDocument document = BlankWithMLeaderStyle();
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            DxfMLeaderStyle std = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            std.TextHeight = 0.18;
            std.DoglegLength = 0.36;
            std.LandingGap = 0.09;
            std.SetTextAttachmentType(
                DxfTextAttachmentType.AttachmentBottomOfTopLine,
                DxfLeaderDirectionType.RightLeader
            );
            Assert.True(
                CadDimensionWords.TryMeasure(
                    document.Database.TextStyleTable["Standard"],
                    "RightArr",
                    0.18,
                    out double arialWidth,
                    out _,
                    out double arialDepth
                )
            );

            CadCommandSession session = Start(
                document,
                "MLEADER",
                "C",
                P(100, 100),
                P(115, 90),
                "RightArr",
                P(130, 110)
            );
            Assert.False(session.IsRunning);
            DxfMLeader cfRight = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Assert.Equal(DxfAttachmentPoint.TopRight, cfRight.MText.Attachment);
            Near(new GeoPoint3(100.0 + arialWidth, 100.0, 0.0), cfRight.MText.Location, Tolerance.Default.EqualPoint);
            Near(
                new GeoPoint3(100.0 + arialWidth + 0.45, 100.0 - (0.18 + arialDepth), 0.0),
                cfRight.GetLastVertex(0),
                Tolerance.Default.EqualPoint
            );
            Near(
                new GeoPoint3(100.0 + arialWidth + 0.45, 99.7671, 0.0),
                cfRight.GetLastVertex(0),
                Tolerance.Default.EqualPoint
            );

            // Content first Block with First angle = 45:
            // AutoCAD 2021 01b:799-804: circle radius 2 at (50,80), dogleg 0.36 -> landing (47.64,80),
            // arrow input (40,70) constrained around landing (47.64,80) at 45 deg -> (38.82, 71.18).
            Run(session, "CIRCLE", P(0, 0), "2", "-BLOCK", "BLK1", P(0, 0), "L", Enter);
            Run(session, "MLEADER", "O", "C", "B", "BLK1", "M", "2", "F", "45", "X", P(50, 80), P(40, 70));
            Assert.False(session.IsRunning);
            DxfMLeader cfBlk = All<DxfMLeader>(document.ModelSpace).Last();
            Near(new GeoPoint3(47.64, 80, 0), cfBlk.GetLastVertex(0), 1E-4);
            Near(new GeoPoint3(38.82, 71.18, 0), cfBlk.GetFirstVertex(0), 1E-2);
            AssertReopens(document);
        }

        #endregion

        #region Row 9 - Options validation and error messages

        [Fact]
        public void Row09_MLeaderOptions_ValidatesMaxPointsAnglesAndLandingDistance()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Start(document, "MLEADER", "O", "M");

            // Maxpoints: non-integer -> Requires a positive integer.; negative -> Value must be positive.; 1 -> Invalid Input.
            Run(session, "abc");
            Assert.Equal("Requires a positive integer.", session.History.Last());
            Assert.Equal("Enter the maximum points for leader line <2>:", session.PromptText);

            Run(session, "-1");
            Assert.Equal("Value must be positive.", session.History.Last());
            Assert.Equal("Enter the maximum points for leader line <2>:", session.PromptText);

            Run(session, "1");
            Assert.Equal("Invalid Input.", session.History.Last());
            Assert.Equal("Enter the maximum points for leader line <2>:", session.PromptText);

            Run(session, "0");
            Assert.StartsWith("Enter an option", session.PromptText, StringComparison.Ordinal);

            // Fixed landing distance: negative -> Value must be positive. and loops; 0 accepted.
            Run(session, "A", "Y", "-5");
            Assert.Equal("Value must be positive.", session.History.Last());
            Assert.StartsWith("Specify fixed landing distance <", session.PromptText, StringComparison.Ordinal);
            Run(session, "0");
            Assert.StartsWith("Enter an option", session.PromptText, StringComparison.Ordinal);

            // First angle: only {15, 30, 45, 60, 90, 180} accepted; 0, 10, 20, 120, -15, 360 -> Invalid Input. and loop.
            Run(session, "F");
            foreach (string bad in new[] { "0", "10", "20", "120", "-15", "360" })
            {
                Run(session, bad);
                Assert.Equal("Invalid Input.", session.History.Last());
                Assert.Equal("Enter first angle constraint <0>:", session.PromptText);
            }

            foreach (string good in new[] { "15", "30", "45", "60", "90", "180" })
            {
                Run(session, good);
                Assert.Equal(
                    "Enter an option [Leader type/leader lAnding/Content type/Maxpoints/First angle/Second angle/eXit options] <First angle>:",
                    session.PromptText
                );
                if (good != "180")
                {
                    Run(session, "F");
                }
            }

            // Second angle: same set {15, 30, 45, 60, 90, 180}; rejects 0 and 20 with Invalid Input. and loops.
            Run(session, "S", "0");
            Assert.Equal("Invalid Input.", session.History.Last());
            Assert.Equal("Enter second angle constraint <0>:", session.PromptText);
            Run(session, "20");
            Assert.Equal("Invalid Input.", session.History.Last());
            Run(session, "60");
            Assert.Equal(
                "Enter an option [Leader type/leader lAnding/Content type/Maxpoints/First angle/Second angle/eXit options] <Second angle>:",
                session.PromptText
            );
            Run(session, Esc);
        }

        #endregion

        #region Row 16 - Opposite corner refusal and per-order default transitions

        [Fact]
        public void Row16_MLeaderPrompts_OppositeCornerRefusalAndPerOrderDefaults()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Start(document, "MLEADER");

            // Switching orders remembers the last keyword picked at each prompt (AutoCAD 2021 probe3:558-587).
            Assert.Equal(
                "Specify leader arrowhead location or [leader Landing first/Content first/Options] <Options>:",
                session.PromptText
            );
            Run(session, "L");
            Assert.Equal(
                "Specify leader landing location or [leader arrowHead first/Content first/Options] <Options>:",
                session.PromptText
            );
            Run(session, "H");
            Assert.Equal(
                "Specify leader arrowhead location or [leader Landing first/Content first/Options] <leader Landing first>:",
                session.PromptText
            );
            Run(session, "C");
            Assert.Equal(
                "Specify first corner of text or [leader arrowHead first/leader Landing first/Options] <Options>:",
                session.PromptText
            );
            Run(session, "L");
            Assert.Equal(
                "Specify leader landing location or [leader arrowHead first/Content first/Options] <leader arrowHead first>:",
                session.PromptText
            );
            Run(session, "C");
            Assert.Equal(
                "Specify first corner of text or [leader arrowHead first/leader Landing first/Options] <leader Landing first>:",
                session.PromptText
            );

            // Specify opposite corner refuses non-point text with "Point or option keyword required." (AutoCAD 2021 01:142-144).
            Run(session, P(0, 0), "abc");
            Assert.Equal("Point or option keyword required.", session.History.Last());
            Assert.Equal("Specify opposite corner:", session.PromptText);
            Run(session, Esc);

            // In Content first (reached from H -> C so H remembers <Content first>), entering Options and setting
            // Content type = None falls back to Arrowhead first with <Content first> (AutoCAD 2021 probe3b:342-348).
            Run(session, "MLEADER", "O", "C", "N", "X");
            Assert.Equal(
                "Specify leader arrowhead location or [leader Landing first/Content first/Options] <Content first>:",
                session.PromptText
            );
            Run(session, Esc);
        }

        [Fact]
        public void Row16_MLeaderPrompts_BlockAndMTextContentFirstKeepSeparateDefaults()
        {
            // AutoCAD 2021 01b-mleader.utf8.txt:417, 737, 864: picking H at MText Content-first leaves Block Content-first at <Options>,
            // and picking L at Block Content-first leaves MText Content-first at <leader arrowHead first>.
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Start(document, "CIRCLE", P(0, 0), "2", "-BLOCK", "BLK1", P(0, 0), "L", Enter);

            Run(session, "MLEADER", "C", "H");
            Run(session, "O", "C", "B", "BLK1", "X", "C");
            Assert.Equal(
                "Specify insertion point for block or [leader arrowHead first/leader Landing first/Options] <Options>:",
                session.PromptText
            );

            Run(session, "L", "C");
            Assert.Equal(
                "Specify insertion point for block or [leader arrowHead first/leader Landing first/Options] <leader Landing first>:",
                session.PromptText
            );

            Run(session, "O", "C", "M", "X");
            Assert.Equal(
                "Specify first corner of text or [leader arrowHead first/leader Landing first/Options] <leader arrowHead first>:",
                session.PromptText
            );
            Run(session, Esc);
        }

        #endregion
    }
}
