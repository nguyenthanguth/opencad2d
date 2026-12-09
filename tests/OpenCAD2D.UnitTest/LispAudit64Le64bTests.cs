using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for AutoLISP entity-creation and entity-data parity findings from audit64
    /// (package le64b: rows 6, 13, 15, 17, 20, 21), verified against AutoCAD 2021 headless <c>accoreconsole.exe</c>.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispAudit64Le64bTests : IDisposable
    {
        public void Dispose()
        {
            WaitingRoutines.EndAll();
            LispApplication.Reset();
        }

        private static CadCommandSession NewSession() => Session(CadDocument.From(new DxfDatabase("AC1027"), null));

        private static string Value(CadCommandSession session, string expression) =>
            session.Lisp.Run(expression).Output;

        #region Row 6: entmake/entmakex for HATCH, LEADER, DIMENSION and fit-point SPLINE

        [Fact]
        public void Row06_EntmakeAndEntmakex_MakeHatchWithBoundaryOrZeroLoops_AndRejectMissingFields()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (03-entmake-entmakex-nav.txt [em-min-hatch-solid], le64b-probe [r6-hatch-solid]):
            Assert.Equal(
                "(ENAME \"SOLID\" 1)",
                Value(
                    session,
                    "(progn (setq eh (entmakex '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"SOLID\") (70 . 1) (71 . 0) (91 . 1) (92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 0 0) (10 10 0) (10 5 10) (97 . 0) (75 . 0) (76 . 1) (98 . 0)))) (list (type eh) (cdr (assoc 2 (entget eh))) (cdr (assoc 91 (entget eh)))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r6-hatch-min0loop]): 0-loop solid hatch succeeds.
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"SOLID\") (70 . 1) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (98 . 0)))"
                )
            );

            // AutoCAD 2021 (le64b-probe2 [r6-hatch-no*]): missing any required group returns nil.
            Assert.Equal(
                "nil",
                Value(session, "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\")))")
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (70 . 1) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (98 . 0)))"
                )
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"SOLID\") (70 . 1) (71 . 0) (75 . 0) (76 . 1) (98 . 0)))"
                )
            );
        }

        [Fact]
        public void Row06_EntmakeAndEntmakex_MakeLeaderWithVertices_AndFallbackUnknownDimStyle()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (03-entmake-entmakex-nav.txt [em-min-leader], le64b-probe [r6-leader-2pts], le64b-probe3 [leader-no3]):
            // missing group 3 takes the current DIMSTYLE (ISO-25 on a metric blank database).
            Assert.Equal(
                "(ENAME 2 \"ISO-25\")",
                Value(
                    session,
                    "(progn (setq el (entmakex '((0 . \"LEADER\") (100 . \"AcDbEntity\") (100 . \"AcDbLeader\") (10 0 0 0) (10 5 5 0)))) (list (type el) (cdr (assoc 76 (entget el))) (cdr (assoc 3 (entget el)))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r6-leader-0pt]): 0 vertices returns nil; 3 vertices succeeds.
            // Note: GeometryHelper's DxfLeader.Appending currently requires >= 2 vertices (1-vertex LEADER noted in HANDBACK).
            Assert.Equal(
                "(ENAME 3 \"ISO-25\")",
                Value(
                    session,
                    "(progn (setq el3 (entmakex '((0 . \"LEADER\") (100 . \"AcDbEntity\") (100 . \"AcDbLeader\") (10 0 0 0) (10 5 5 0) (10 10 5 0)))) (list (type el3) (cdr (assoc 76 (entget el3))) (cdr (assoc 3 (entget el3)))))"
                )
            );
            Assert.Equal(
                "nil",
                Value(session, "(entmake '((0 . \"LEADER\") (100 . \"AcDbEntity\") (100 . \"AcDbLeader\")))")
            );

            // AutoCAD 2021 (le64b-probe2 [r6-leader-badstyle-get], le64b-probe3 [leader-bad3]): unknown style falls back to current DIMSTYLE.
            Assert.Equal(
                "(3 . \"ISO-25\")",
                Value(
                    session,
                    "(progn (setq el2 (entmakex '((0 . \"LEADER\") (100 . \"AcDbEntity\") (100 . \"AcDbLeader\") (3 . \"NO_SUCH_STYLE\") (10 0 0 0) (10 5 5 0)))) (assoc 3 (entget el2)))"
                )
            );
        }

        [Fact]
        public void Row06_EntmakeAndEntmakex_MakeAllDimensionKinds_WithPictureBlockAndMeasurement()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (06-deep-verify.txt [em-dim-min], le64b-probe [r6-dim-*]):
            Assert.Equal(
                "(ENAME T 32 10.0)",
                Value(
                    session,
                    "(progn (setq d1 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 3 0) (70 . 32) (1 . \"\") (3 . \"Standard\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0) (100 . \"AcDbRotatedDimension\")))) (list (type d1) (wcmatch (cdr (assoc 2 (entget d1))) \"`*D*\") (cdr (assoc 70 (entget d1))) (cdr (assoc 42 (entget d1)))))"
                )
            );
            Assert.Equal(
                "(ENAME T 33 10.0)",
                Value(
                    session,
                    "(progn (setq d2 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 3 0) (70 . 33) (1 . \"\") (3 . \"Standard\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0)))) (list (type d2) (wcmatch (cdr (assoc 2 (entget d2))) \"`*D*\") (cdr (assoc 70 (entget d2))) (cdr (assoc 42 (entget d2)))))"
                )
            );
            Assert.Equal(
                "(ENAME T 36 5.0)",
                Value(
                    session,
                    "(progn (setq d3 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 0 0 0) (70 . 36) (3 . \"Standard\") (100 . \"AcDbRadialDimension\") (15 5 0 0)))) (list (type d3) (wcmatch (cdr (assoc 2 (entget d3))) \"`*D*\") (cdr (assoc 70 (entget d3))) (cdr (assoc 42 (entget d3)))))"
                )
            );
            Assert.Equal(
                "(ENAME T 35 10.0)",
                Value(
                    session,
                    "(progn (setq d4 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 -5 0 0) (70 . 35) (3 . \"Standard\") (100 . \"AcDbDiametricDimension\") (15 5 0 0)))) (list (type d4) (wcmatch (cdr (assoc 2 (entget d4))) \"`*D*\") (cdr (assoc 70 (entget d4))) (cdr (assoc 42 (entget d4)))))"
                )
            );
            Assert.Equal(
                "(ENAME T 102 5.0)",
                Value(
                    session,
                    "(progn (setq d5 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 0 0 0) (70 . 102) (3 . \"Standard\") (100 . \"AcDbOrdinateDimension\") (13 5 5 0) (14 5 10 0)))) (list (type d5) (wcmatch (cdr (assoc 2 (entget d5))) \"`*D*\") (cdr (assoc 70 (entget d5))) (cdr (assoc 42 (entget d5)))))"
                )
            );
            Assert.Equal(
                "(ENAME T 34 T)",
                Value(
                    session,
                    "(progn (setq d6 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 0 0) (70 . 34) (3 . \"Standard\") (100 . \"AcDb2LineAngularDimension\") (13 0 0 0) (14 0 10 0) (15 0 0 0) (16 3 3 0)))) (list (type d6) (wcmatch (cdr (assoc 2 (entget d6))) \"`*D*\") (cdr (assoc 70 (entget d6))) (< (abs (- (cdr (assoc 42 (entget d6))) (/ pi 2.0))) 1e-4)))"
                )
            );
            // AutoCAD 2021 (r3-probe [a-col-same], r3-probe2 [col-arc-on-line]): collinear 2-line angular writes 42 = pi
            // when the arc point is off the common line, and 42 = 0.0 when it lies on the line.
            Assert.Equal(
                "(ENAME T T)",
                Value(
                    session,
                    "(progn (setq d6c (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 0 0) (11 3 3 0) (70 . 34) (3 . \"Standard\") (100 . \"AcDb2LineAngularDimension\") (13 0 0 0) (14 10 0 0) (15 0 0 0) (16 0 10 0)))) (list (type d6c) (not (null (assoc 42 (entget d6c)))) (< (abs (- (cdr (assoc 42 (entget d6c))) pi)) 1e-4)))"
                )
            );
            Assert.Equal(
                "(ENAME T T)",
                Value(
                    session,
                    "(progn (setq d6z (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 0 0) (70 . 34) (3 . \"Standard\") (100 . \"AcDb2LineAngularDimension\") (13 0 0 0) (14 10 0 0) (15 0 0 0) (16 5 0 0)))) (list (type d6z) (not (null (assoc 42 (entget d6z)))) (< (abs (cdr (assoc 42 (entget d6z)))) 1e-4)))"
                )
            );
            Assert.Equal(
                "(ENAME T T)",
                Value(
                    session,
                    "(progn (setq d7 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 3 3 0) (70 . 37) (3 . \"Standard\") (100 . \"AcDb3PointAngularDimension\") (13 10 0 0) (14 0 10 0) (15 0 0 0)))) (list (type d7) (wcmatch (cdr (assoc 2 (entget d7))) \"`*D*\") (< (abs (- (cdr (assoc 42 (entget d7))) (/ pi 2.0))) 1e-4)))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r6-dim-no100], [r6-dim-onlybase100], le64b-probe2 [r6-dim-rot-no-rot100], [r6-dim-badstyle]):
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"DIMENSION\") (10 10 3 0) (11 5 3 0) (70 . 32) (1 . \"\") (3 . \"Standard\") (13 0 0 0) (14 10 0 0)))"
                )
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (70 . 32) (13 0 0 0) (14 10 0 0)))"
                )
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (70 . 32) (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0)))"
                )
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 3 0) (70 . 32) (1 . \"\") (3 . \"NO_SUCH_STYLE\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0) (100 . \"AcDbRotatedDimension\")))"
                )
            );
        }

        [Fact]
        public void Row06_EntmakexCopyOfAllDimensionKinds_SavesValidDxfGroupOrderWithoutStraySubclassCodes()
        {
            CadCommandSession session = NewSession();

            // Create all 7 DIMENSION kinds plus rotated (52 + 50) and aligned (52) dimensions with oblique angles.
            Value(
                session,
                "(setq d0 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 3 0) (70 . 32) (1 . \"\") (3 . \"Standard\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0) (100 . \"AcDbRotatedDimension\"))))"
            );
            Value(
                session,
                "(setq d1 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 3 0) (70 . 33) (1 . \"\") (3 . \"Standard\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0))))"
            );
            Value(
                session,
                "(setq d0b (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 3 0) (70 . 32) (1 . \"\") (52 . 0.5235987755982988) (3 . \"Standard\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0) (50 . 0.25) (100 . \"AcDbRotatedDimension\"))))"
            );
            Value(
                session,
                "(setq d1b (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 3 0) (70 . 33) (1 . \"\") (52 . 0.5235987755982988) (3 . \"Standard\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0))))"
            );
            Value(
                session,
                "(setq d4 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 0 0 0) (11 3 3 0) (70 . 36) (3 . \"Standard\") (100 . \"AcDbRadialDimension\") (15 5 0 0) (40 . 0.0))))"
            );
            Value(
                session,
                "(setq d3 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 -5 0 0) (11 10 0 0) (70 . 35) (3 . \"Standard\") (100 . \"AcDbDiametricDimension\") (15 5 0 0) (40 . 0.0))))"
            );
            Value(
                session,
                "(setq d6 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 0 0 0) (11 5 10 0) (70 . 102) (3 . \"Standard\") (100 . \"AcDbOrdinateDimension\") (13 5 0 0) (14 5 10 0))))"
            );
            Value(
                session,
                "(setq d2 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 0 0) (11 3 3 0) (70 . 34) (3 . \"Standard\") (100 . \"AcDb2LineAngularDimension\") (13 0 0 0) (14 10 0 0) (15 0 0 0) (16 0 10 0))))"
            );
            Value(
                session,
                "(setq d5 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 5 5 0) (11 3 3 0) (70 . 37) (3 . \"Standard\") (100 . \"AcDb3PointAngularDimension\") (13 10 0 0) (14 0 10 0) (15 0 0 0))))"
            );

            // Copy every dimension through (entmakex (entget d)).
            Assert.Equal(
                "(T T T T T T T T T)",
                Value(
                    session,
                    "(setq copies (mapcar '(lambda (d) (entmakex (entget d))) (list d0 d1 d0b d1b d4 d3 d6 d2 d5))) (mapcar '(lambda (c) (not (null c))) copies)"
                )
            );

            // Save to DXF and re-parse, checking every copied dimension's serialized DXF groups per subclass.
            string dxfText = session.Document.Database.ToText();
            DxfDatabase reloaded = DxfDatabase.Parse(dxfText);
            List<DxfDimension> dimensions = reloaded.ModelSpace.OfType<DxfDimension>().ToList();
            Assert.Equal(18, dimensions.Count);

            List<List<KeyValuePair<string, List<int>>>> entitySections = ReadDimensionSubclassCodesFromDxf(dxfText);
            Assert.Equal(18, entitySections.Count);

            // Inspect the 9 copied dimensions (indices 9..17).
            for (int i = 9; i < 18; i++)
            {
                DxfDimension dim = dimensions[i];
                List<KeyValuePair<string, List<int>>> sections = entitySections[i];

                // AcDbDimension base never carries entget-only 54 and always carries measurement 42;
                // 52 sits in AcDbDimension (between 75 and 53/3) only for rotated/aligned.
                List<int> baseCodes = sections.First(s => s.Key == "AcDbDimension").Value;
                Assert.DoesNotContain(54, baseCodes);
                Assert.Contains(42, baseCodes);

                if (dim is DxfRotatedDimension rotated)
                {
                    // AcDbRotatedDimension has no trailing groups after its 100 marker; AcDbAlignedDimension holds only 13/14/50.
                    Assert.Empty(sections.First(s => s.Key == "AcDbRotatedDimension").Value);
                    List<int> alignedCodes = sections.First(s => s.Key == "AcDbAlignedDimension").Value;
                    Assert.DoesNotContain(52, alignedCodes);
                    Assert.DoesNotContain(15, alignedCodes);
                    Assert.DoesNotContain(16, alignedCodes);
                    Assert.DoesNotContain(40, alignedCodes);

                    if (i == 11)
                    {
                        Assert.Contains(52, baseCodes);
                        Assert.True(baseCodes.IndexOf(75) < baseCodes.IndexOf(52));
                        Assert.True(baseCodes.IndexOf(52) < baseCodes.IndexOf(3));
                        Assert.Equal(Math.PI / 6.0, rotated.Oblique, 4);
                        Assert.Equal(0.25, rotated.Rotation, 4);
                    }
                }
                else if (dim is DxfAlignedDimension aligned)
                {
                    List<int> alignedCodes = sections.First(s => s.Key == "AcDbAlignedDimension").Value;
                    Assert.DoesNotContain(52, alignedCodes);
                    Assert.DoesNotContain(15, alignedCodes);
                    Assert.DoesNotContain(16, alignedCodes);
                    Assert.DoesNotContain(40, alignedCodes);
                    Assert.DoesNotContain(50, alignedCodes);

                    if (i == 12)
                    {
                        Assert.Contains(52, baseCodes);
                        Assert.True(baseCodes.IndexOf(75) < baseCodes.IndexOf(52));
                        Assert.True(baseCodes.IndexOf(52) < baseCodes.IndexOf(3));
                        Assert.Equal(Math.PI / 6.0, aligned.Oblique, 4);
                    }
                }
                else if (dim is DxfRadialDimension || dim is DxfDiametricDimension)
                {
                    Assert.DoesNotContain(52, baseCodes);
                    List<int> subCodes = sections.Last().Value;
                    Assert.DoesNotContain(52, subCodes);
                    Assert.DoesNotContain(13, subCodes);
                    Assert.DoesNotContain(14, subCodes);
                    Assert.DoesNotContain(16, subCodes);
                    Assert.DoesNotContain(50, subCodes);
                }
                else if (dim is DxfOrdinateDimension)
                {
                    Assert.DoesNotContain(52, baseCodes);
                    List<int> subCodes = sections.Last().Value;
                    Assert.DoesNotContain(52, subCodes);
                    Assert.DoesNotContain(15, subCodes);
                    Assert.DoesNotContain(16, subCodes);
                    Assert.DoesNotContain(40, subCodes);
                    Assert.DoesNotContain(50, subCodes);
                }
                else if (dim is DxfLineAngularDimension2)
                {
                    Assert.DoesNotContain(52, baseCodes);
                    List<int> subCodes = sections.Last().Value;
                    Assert.DoesNotContain(52, subCodes);
                    Assert.DoesNotContain(40, subCodes);
                    Assert.DoesNotContain(50, subCodes);
                }
                else if (dim is DxfPoint3AngularDimension)
                {
                    Assert.DoesNotContain(52, baseCodes);
                    List<int> subCodes = sections.Last().Value;
                    Assert.DoesNotContain(52, subCodes);
                    Assert.DoesNotContain(16, subCodes);
                    Assert.DoesNotContain(40, subCodes);
                    Assert.DoesNotContain(50, subCodes);
                }
            }
        }

        private static List<List<KeyValuePair<string, List<int>>>> ReadDimensionSubclassCodesFromDxf(string dxfText)
        {
            var result = new List<List<KeyValuePair<string, List<int>>>>();
            string[] lines = dxfText.Replace("\r\n", "\n").Split('\n');
            bool inEntities = false;
            List<KeyValuePair<string, List<int>>> currentEntity = null;
            List<int> currentSection = null;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (!int.TryParse(lines[i].Trim(), out int code))
                {
                    continue;
                }

                string val = lines[i + 1].Trim();

                if (code == 2 && val == "ENTITIES")
                {
                    inEntities = true;
                    continue;
                }

                if (!inEntities)
                {
                    continue;
                }

                if (code == 0 && val == "ENDSEC")
                {
                    break;
                }

                if (code == 0)
                {
                    if (val == "DIMENSION")
                    {
                        currentEntity = new List<KeyValuePair<string, List<int>>>();
                        currentSection = null;
                        result.Add(currentEntity);
                    }
                    else
                    {
                        currentEntity = null;
                        currentSection = null;
                    }

                    continue;
                }

                if (currentEntity == null)
                {
                    continue;
                }

                if (code == 100)
                {
                    currentSection = new List<int>();
                    currentEntity.Add(new KeyValuePair<string, List<int>>(val, currentSection));
                }
                else if (currentSection != null)
                {
                    currentSection.Add(code);
                }
            }

            return result;
        }

        [Fact]
        public void Row06_EntmakeAndEntmakex_PatternHatchRequiresPatternGroups_AndAcceptsCompletePattern()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (m1.out [ha], le64b-r2-probe [h-pat-no*], le64b-r2-dxfout [h-*]):
            // pattern hatch (70=0) without required pattern header (52, 41, 77, 78) or complete pattern line groups returns nil.
            string[] refused =
            {
                "(entmakex '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 1) (92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 40 0) (10 50 0) (10 45 10) (97 . 0) (75 . 0) (76 . 1) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.785398) (43 . 0.0) (44 . 0.0) (45 . -2.245) (46 . 2.245) (79 . 0) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (77 . 0) (78 . 1) (53 . 0.785398) (43 . 0.0) (44 . 0.0) (45 . -2.245) (46 . 2.245) (79 . 0) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (78 . 1) (53 . 0.785398) (43 . 0.0) (44 . 0.0) (45 . -2.245) (46 . 2.245) (79 . 0) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI37\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 2) (53 . 0.785398) (43 . 0.0) (44 . 0.0) (45 . -2.245) (46 . 2.245) (79 . 0) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (43 . 0.0) (44 . 0.0) (45 . -2.245) (46 . 2.245) (79 . 0) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.785398) (44 . 0.0) (45 . -2.245) (46 . 2.245) (79 . 0) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.785398) (43 . 0.0) (45 . -2.245) (46 . 2.245) (79 . 0) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.785398) (43 . 0.0) (44 . 0.0) (46 . 2.245) (79 . 0) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.785398) (43 . 0.0) (44 . 0.0) (45 . -2.245) (79 . 0) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.785398) (43 . 0.0) (44 . 0.0) (45 . -2.245) (46 . 2.245) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI32\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.785398) (43 . 0.0) (44 . 0.0) (45 . -2.245) (46 . 2.245) (79 . 2) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI32\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.785398) (43 . 0.0) (44 . 0.0) (45 . -2.245) (46 . 2.245) (79 . 2) (49 . 1.0) (98 . 0)))",
                "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"_USER\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.0) (43 . 0.0) (44 . 0.0) (45 . 0.0) (46 . 1.0) (79 . 0) (98 . 0)))",
                // AutoCAD 2021 (rvle64b2 ref.out [hatch.lsp 23, 24], var.out [v1, v3, v4]):
                // out-of-order pattern header (41 before 52, 77 before 41) and group 47 before 98 (pattern or SOLID) return nil.
                "(entmakex '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 1) (92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 40 0) (10 50 0) (10 45 10) (97 . 0) (75 . 0) (76 . 1) (41 . 1.0) (52 . 0.0) (77 . 0) (78 . 1) (53 . 0.7853981633974483) (43 . 0.0) (44 . 0.0) (45 . -2.245064030267288) (46 . 2.245064030267288) (79 . 0) (98 . 0)))",
                "(entmakex '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 1) (92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 40 0) (10 50 0) (10 45 10) (97 . 0) (75 . 0) (76 . 1) (52 . 0.0) (77 . 0) (41 . 1.0) (78 . 1) (53 . 0.7853981633974483) (43 . 0.0) (44 . 0.0) (45 . -2.245064030267288) (46 . 2.245064030267288) (79 . 0) (98 . 0)))",
                "(entmakex '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 1) (92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 120 0) (10 130 0) (10 125 10) (97 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.7853981633974483) (43 . 0.0) (44 . 0.0) (45 . -2.245064030267288) (46 . 2.245064030267288) (79 . 0) (47 . 0.5) (98 . 0)))",
                "(entmakex '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 1) (92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 40 0) (10 50 0) (10 45 10) (97 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.7853981633974483) (43 . 0.0) (44 . 0.0) (45 . -2.245064030267288) (46 . 2.245064030267288) (79 . 0) (47 . 0.5) (98 . 1) (10 45 3)))",
                "(entmakex '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"SOLID\") (70 . 1) (71 . 0) (91 . 1) (92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 40 0) (10 50 0) (10 45 10) (97 . 0) (75 . 0) (76 . 1) (47 . 0.5) (98 . 0)))",
            };

            foreach (string form in refused)
            {
                Assert.Equal("nil", Value(session, form));
            }

            // AutoCAD 2021 (le64b-r2-probe [h-pat-full], [h-pat-78-0], [h-pat-user-76-0], le64b-r2-dxfout [h-79-2-ok]):
            // complete pattern hatch, 78=0, dashed 79=2 with two 49s, and user 76=0 all succeed.
            Assert.Equal(
                "(ENAME \"ANSI31\" 0 1)",
                Value(
                    session,
                    "(progn (setq hp (entmakex '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 1) (92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 40 0) (10 50 0) (10 45 10) (97 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.7853981633974483) (43 . 0.0) (44 . 0.0) (45 . -2.245064030267288) (46 . 2.245064030267288) (79 . 0) (98 . 0)))) (list (type hp) (cdr (assoc 2 (entget hp))) (cdr (assoc 70 (entget hp))) (cdr (assoc 78 (entget hp)))))"
                )
            );
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 0) (98 . 0)))"
                )
            );
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI32\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.785398) (43 . 0.0) (44 . 0.0) (45 . -2.245) (46 . 2.245) (79 . 2) (49 . 1.0) (49 . -0.5) (98 . 0)))"
                )
            );
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"_USER\") (70 . 0) (71 . 0) (91 . 0) (75 . 0) (76 . 0) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.0) (43 . 0.0) (44 . 0.0) (45 . 0.0) (46 . 1.0) (79 . 0) (98 . 0)))"
                )
            );
            // AutoCAD 2021 (rvle64b2 var.out [v2, v5, v6, v7], r3-v2 [v2-entget]): 47 after 98 is accepted and dropped
            // from the stored record, seed point after 98 and common group (8 . "0") before or after 98 are accepted.
            Assert.Equal(
                "(ENAME nil)",
                Value(
                    session,
                    "(progn (setq hv2 (entmakex '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 1) (92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 40 0) (10 50 0) (10 45 10) (97 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.7853981633974483) (43 . 0.0) (44 . 0.0) (45 . -2.245064030267288) (46 . 2.245064030267288) (79 . 0) (98 . 0) (47 . 0.5)))) (list (type hv2) (assoc 47 (entget hv2))))"
                )
            );
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmakex '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 1) (92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 40 0) (10 50 0) (10 45 10) (97 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.7853981633974483) (43 . 0.0) (44 . 0.0) (45 . -2.245064030267288) (46 . 2.245064030267288) (79 . 0) (98 . 1) (10 45 3)))"
                )
            );
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmakex '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 1) (92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 40 0) (10 50 0) (10 45 10) (97 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.7853981633974483) (43 . 0.0) (44 . 0.0) (45 . -2.245064030267288) (46 . 2.245064030267288) (79 . 0) (8 . \"0\") (98 . 0)))"
                )
            );
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmakex '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"ANSI31\") (70 . 0) (71 . 0) (91 . 1) (92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 40 0) (10 50 0) (10 45 10) (97 . 0) (75 . 0) (76 . 1) (52 . 0.0) (41 . 1.0) (77 . 0) (78 . 1) (53 . 0.7853981633974483) (43 . 0.0) (44 . 0.0) (45 . -2.245064030267288) (46 . 2.245064030267288) (79 . 0) (98 . 0) (8 . \"0\")))"
                )
            );

            DxfDatabase reloaded = DxfDatabase.Parse(session.Document.Database.ToText());
            DxfHatch hatch = reloaded.ModelSpace.OfType<DxfHatch>().First();
            Assert.Equal("ANSI31", hatch.PatternName);
            Assert.Equal(1, hatch.NumberOfPatternDefinitions);
        }

        [Fact]
        public void Row06_EntmakexDimension_KeepsUserPlacedTextPoint11WhenBit128Set_AndReplacesDefaultWhenClear()
        {
            CadCommandSession session = NewSession();
            // Match AutoCAD blank.dxf Standard (DIMTAD = 0) to verify default placement on the dimension line.
            session.Document.Database.DimStyleTable["Standard"].Dimtad = 0;

            // AutoCAD 2021 (le64b-r2-probe [d11-rot-160]/[d11-rot-32], le64b-r2-dxfout [d11-aln-161]/[d11-aln-33]):
            // bit 128 set (160/161) preserves explicit (11 5 8 0); bit 128 clear (32/33) places 11 at the style's default (5 3 0).
            Assert.Equal(
                "((70 . 160) (11 5.0 8.0 0.0))",
                Value(
                    session,
                    "(progn (setq dUser (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 8 0) (70 . 160) (1 . \"\") (3 . \"Standard\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0) (100 . \"AcDbRotatedDimension\")))) (list (assoc 70 (entget dUser)) (assoc 11 (entget dUser))))"
                )
            );
            Assert.Equal(
                "((70 . 32) (11 5.0 3.0 0.0))",
                Value(
                    session,
                    "(progn (setq dDef (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 8 0) (70 . 32) (1 . \"\") (3 . \"Standard\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0) (100 . \"AcDbRotatedDimension\")))) (list (assoc 70 (entget dDef)) (assoc 11 (entget dDef))))"
                )
            );
            Assert.Equal(
                "((70 . 161) (11 5.0 8.0 0.0))",
                Value(
                    session,
                    "(progn (setq aUser (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 8 0) (70 . 161) (1 . \"\") (3 . \"Standard\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0)))) (list (assoc 70 (entget aUser)) (assoc 11 (entget aUser))))"
                )
            );
            Assert.Equal(
                "((70 . 33) (11 5.0 3.0 0.0))",
                Value(
                    session,
                    "(progn (setq aDef (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 8 0) (70 . 33) (1 . \"\") (3 . \"Standard\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0)))) (list (assoc 70 (entget aDef)) (assoc 11 (entget aDef))))"
                )
            );
        }

        [Fact]
        public void Row06_EntmakeAndEntmakex_MakeSplineFromFitPointsOnly_AndRejectInvalidInputs()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (03-entmake-entmakex-nav.txt [em-min-spline], le64b-probe [r6-spline-fit]):
            Assert.Equal(
                "(ENAME 3 3 5 9)",
                Value(
                    session,
                    "(progn (setq es (entmakex '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (71 . 3) (74 . 3) (11 0 0 0) (11 5 5 0) (11 10 0 0)))) (list (type es) (cdr (assoc 71 (entget es))) (cdr (assoc 74 (entget es))) (cdr (assoc 73 (entget es))) (cdr (assoc 72 (entget es)))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r6-spline-fit-no74], [r6-spline-fit-2pts]):
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (71 . 3) (11 0 0 0) (11 5 5 0) (11 10 0 0)))"
                )
            );
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (71 . 3) (74 . 2) (11 0 0 0) (11 10 0 0)))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r6-spline-fit-1pt], [r6-spline-empty], le64b-probe2 [r6-spline-ctrl-noknot]):
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (71 . 3) (74 . 1) (11 0 0 0)))"
                )
            );
            Assert.Equal(
                "nil",
                Value(session, "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\")))")
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (71 . 3) (10 0 0 0) (10 2 4 0) (10 6 4 0) (10 8 0 0)))"
                )
            );
        }

        #endregion

        #region Row 13: group 5 before 102 and owner 330 after 102 for any 102 block

        [Fact]
        public void Row13_Entget_PlacesGroup5Before102AndOwner330After102_WhenOnlyReactors102Present()
        {
            // Entity with {ACAD_REACTORS (330) and NO {ACAD_XDICTIONARY (360):
            // AutoCAD 2021 (01-entget-types.txt [LEADER-cmd], 02-entmod-entupd.txt [entmod-neg-radius]):
            // order is (-1 0 5 102 330 102 330 100 ...), not (-1 0 330 5 102 330 102 100 ...).
            const string dxf =
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1027\n0\nENDSEC\n"
                + "0\nSECTION\n2\nENTITIES\n"
                + "0\nCIRCLE\n5\n200\n"
                + "102\n{ACAD_REACTORS\n330\n201\n102\n}\n"
                + "330\n1F\n100\nAcDbEntity\n8\n0\n100\nAcDbCircle\n10\n0\n20\n0\n30\n0\n40\n5\n"
                + "0\nENDSEC\n0\nEOF\n";

            CadDocument document = CadDocument.From(DxfDatabase.Parse(dxf), null);
            CadCommandSession session = Session(document);

            Assert.Equal(
                "(-1 0 5 102 330 102 330 100 67 410 8 100 10 40 210)",
                Value(session, "(mapcar 'car (entget (handent \"200\")))")
            );
        }

        #endregion

        #region Row 15: -3 XDATA checks for 1003 layer, 1005 null handle, 1004 odd-length hex

        [Fact]
        public void Row15_XdataMinus3_Checks1003Layer_AllowsNull1005Handle_TruncatesOdd1004Hex()
        {
            CadCommandSession session = NewSession();
            Value(session, "(regapp \"XAPP1\")");
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");

            // 1. 1003 missing layer: AutoCAD 2021 (06-deep-verify.txt [xd-1003-nolay], le64b-probe [r15-em-1003-nolay]):
            Assert.Equal(
                "Invalid layer name in 1003 groupnil",
                Value(session, "(entmod (append (entget e) '((-3 (\"XAPP1\" (1003 . \"NO_SUCH_LAY\"))))))")
            );
            Assert.Equal(
                "Invalid layer name in 1003 groupnil",
                Value(
                    session,
                    "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-3 (\"XAPP1\" (1003 . \"NO_SUCH_LAY\")))))"
                )
            );
            Assert.Equal("nil", Value(session, "(assoc -3 (entget e '(\"XAPP1\")))"));

            // 2. 1005 null handles: AutoCAD 2021 (06-deep-verify.txt [xd-1005-zero], le64b-probe [r15-em-1005-*]):
            Assert.NotEqual("nil", Value(session, "(entmod (append (entget e) '((-3 (\"XAPP1\" (1005 . \"0\"))))))"));
            Assert.Equal("(-3 (\"XAPP1\" (1005 . \"0\")))", Value(session, "(assoc -3 (entget e '(\"XAPP1\")))"));

            Assert.Equal(
                "(-3 (\"XAPP1\" (1005 . \"0\")))",
                Value(
                    session,
                    "(progn (setq e0 (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-3 (\"XAPP1\" (1005 . \"00\")))))) (assoc -3 (entget e0 '(\"XAPP1\"))))"
                )
            );
            Assert.Equal(
                "(-3 (\"XAPP1\" (1005 . \"0\")))",
                Value(
                    session,
                    "(progn (setq ee (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-3 (\"XAPP1\" (1005 . \"\")))))) (assoc -3 (entget ee '(\"XAPP1\"))))"
                )
            );
            Assert.Equal(
                "(-3 (\"XAPP1\" (1005 . \"0\")))",
                Value(
                    session,
                    "(progn (setq ez (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-3 (\"XAPP1\" (1005 . \"ZZZ\")))))) (assoc -3 (entget ez '(\"XAPP1\"))))"
                )
            );
            Assert.Equal("nil", Value(session, "(entmod (append (entget e) '((-3 (\"XAPP1\" (1005 . \"FFFFF\"))))))"));

            // 3. 1004 odd-length hex truncation + uppercasing: AutoCAD 2021 (06-deep-verify.txt [xd-oddhex-read], le64b-probe [r15-em-1004-*]):
            Assert.Equal(
                "((-3 (\"XAPP1\" (1004 . \"AB\"))) 16377)",
                Value(
                    session,
                    "(progn (entmod (append (entget e) '((-3 (\"XAPP1\" (1004 . \"ABC\")))))) (list (assoc -3 (entget e '(\"XAPP1\"))) (xdroom e)))"
                )
            );
            Assert.Equal(
                "(-3 (\"XAPP1\" (1004 . \"\")))",
                Value(
                    session,
                    "(progn (setq ea (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-3 (\"XAPP1\" (1004 . \"A\")))))) (assoc -3 (entget ea '(\"XAPP1\"))))"
                )
            );
            Assert.Equal(
                "(-3 (\"XAPP1\" (1004 . \"ABCD\")))",
                Value(
                    session,
                    "(progn (setq elow (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-3 (\"XAPP1\" (1004 . \"abCd\")))))) (assoc -3 (entget elow '(\"XAPP1\"))))"
                )
            );
        }

        #endregion

        #region Row 17: entmakex of complex entities and blocks

        [Fact]
        public void Row17_Entmakex_OpensPendingPolylineInsertAndBlock_MatchingAutoCad2021Returns()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (06-deep-verify.txt [emx-poly-opens]): entmakex opens POLYLINE with <Entity name: 0>.
            Assert.Equal(
                "(<Entity name: 0> T T)",
                Value(
                    session,
                    "(progn (setq r1 (entmakex '((0 . \"POLYLINE\") (66 . 1) (70 . 0))) r2 (entmake '((0 . \"VERTEX\") (10 0 0 0))) r3 (entmake '((0 . \"SEQEND\")))) (list r1 (not (null r2)) (not (null r3))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r17-poly-emx-all]): entmakex VERTEX -> <Entity name: 0>, entmakex SEQEND -> SEQEND ename.
            Assert.Equal(
                "(<Entity name: 0> <Entity name: 0> <Entity name: 0> ENAME nil \"SEQEND\")",
                Value(
                    session,
                    "(progn (setq p1 (entmakex '((0 . \"POLYLINE\") (66 . 1) (70 . 0))) p2 (entmakex '((0 . \"VERTEX\") (10 0 0 0))) p3 (entmakex '((0 . \"VERTEX\") (10 5 0 0))) p4 (entmakex '((0 . \"SEQEND\")))) (list p1 p2 p3 (type p4) (equal p4 (entlast)) (cdr (assoc 0 (entget p4)))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r17-ins-emx-all]): INSERT 66=1 + ATTRIB + SEQEND via entmakex.
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B17\") (70 . 2) (10 0 0 0)))");
            Value(
                session,
                "(entmake '((0 . \"ATTDEF\") (10 0 0 0) (40 . 1.0) (1 . \"v\") (2 . \"T\") (3 . \"P\") (70 . 0)))"
            );
            Value(session, "(entmake '((0 . \"ENDBLK\")))");
            Assert.Equal(
                "(<Entity name: 0> <Entity name: 0> ENAME nil \"SEQEND\")",
                Value(
                    session,
                    "(progn (setq i1 (entmakex '((0 . \"INSERT\") (2 . \"B17\") (10 0 0 0) (66 . 1))) i2 (entmakex '((0 . \"ATTRIB\") (10 0 0 0) (40 . 1.0) (1 . \"val\") (2 . \"T\") (70 . 0))) i3 (entmakex '((0 . \"SEQEND\")))) (list i1 i2 (type i3) (equal i3 (entlast)) (cdr (assoc 0 (entget i3)))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r17-blk-emx-all], [r17-blk-emx-em], le64b-probe2 [r17-poly-in-blk-emx]):
            Assert.Equal(
                "(<Entity name: 0> <Entity name: 0> nil T)",
                Value(
                    session,
                    "(progn (setq b1 (entmakex '((0 . \"BLOCK\") (2 . \"B17X\") (70 . 0) (10 0 0 0))) b2 (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))) b3 (entmakex '((0 . \"ENDBLK\")))) (list b1 b2 b3 (not (null (tblsearch \"BLOCK\" \"B17X\")))))"
                )
            );
            Assert.Equal(
                "(<Entity name: 0> T \"B17Y\")",
                Value(
                    session,
                    "(progn (setq b4 (entmakex '((0 . \"BLOCK\") (2 . \"B17Y\") (70 . 0) (10 0 0 0))) b5 (entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))) b6 (entmake '((0 . \"ENDBLK\")))) (list b4 (not (null b5)) b6))"
                )
            );
            Assert.Equal(
                "(<Entity name: 0> <Entity name: 0> <Entity name: 0> <Entity name: 0> \"B17P\")",
                Value(
                    session,
                    "(progn (setq a (entmakex '((0 . \"BLOCK\") (2 . \"B17P\") (70 . 0) (10 0 0 0))) b (entmakex '((0 . \"POLYLINE\") (66 . 1) (70 . 0))) c (entmakex '((0 . \"VERTEX\") (10 0 0 0))) d (entmakex '((0 . \"SEQEND\"))) e (entmake '((0 . \"ENDBLK\")))) (list a b c d e))"
                )
            );

            // AutoCAD 2021 (le64b-probe2 [r17-poly-emx-refuse]): refusing entity while complex pending.
            Assert.Equal(
                "Invalid complex object.nil",
                Value(
                    session,
                    "(progn (entmakex '((0 . \"POLYLINE\") (66 . 1) (70 . 0))) (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))"
                )
            );
        }

        #endregion

        #region Row 20: required 100 subclass markers for R13+ entities and group 13 for SOLID/TRACE/3DFACE

        [Theory]
        // AutoCAD 2021 (03-entmake-entmakex-nav.txt, le64b-probe [r20-*], le64b-probe2 [r20-*]):
        [InlineData("(entmake '((0 . \"MTEXT\") (10 0 0 0) (40 . 2.5) (1 . \"hi\")))")]
        [InlineData("(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (10 0 0 0) (1 . \"hi\")))")]
        [InlineData("(entmake '((0 . \"MTEXT\") (100 . \"AcDbMText\") (10 0 0 0) (1 . \"hi\")))")]
        [InlineData(
            "(entmake '((0 . \"MTEXT\") (100 . \"AcDbMText\") (100 . \"AcDbEntity\") (10 0 0 0) (1 . \"hi\")))"
        )]
        [InlineData(
            "(entmake '((0 . \"MTEXT\") (100 . \"acdbentity\") (100 . \"acdbmtext\") (10 0 0 0) (1 . \"hi\")))"
        )]
        [InlineData("(entmake '((0 . \"LWPOLYLINE\") (90 . 2) (10 0 0) (10 5 0)))")]
        [InlineData("(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbPolyline\") (90 . 2) (10 0 0) (10 5 0)))")]
        [InlineData("(entmake '((0 . \"ELLIPSE\") (10 0 0 0) (11 5 0 0) (40 . 0.5)))")]
        [InlineData("(entmake '((0 . \"ELLIPSE\") (100 . \"AcDbEllipse\") (10 0 0 0) (11 5 0 0) (40 . 0.5)))")]
        [InlineData("(entmake '((0 . \"SPLINE\") (71 . 3) (74 . 3) (11 0 0 0) (11 5 5 0) (11 10 0 0)))")]
        [InlineData(
            "(entmake '((0 . \"SPLINE\") (100 . \"AcDbSpline\") (71 . 3) (74 . 3) (11 0 0 0) (11 5 5 0) (11 10 0 0)))"
        )]
        [InlineData("(entmake '((0 . \"RAY\") (10 0 0 0) (11 1 0 0)))")]
        [InlineData("(entmake '((0 . \"RAY\") (100 . \"AcDbRay\") (10 0 0 0) (11 1 0 0)))")]
        [InlineData("(entmake '((0 . \"XLINE\") (10 0 0 0) (11 1 0 0)))")]
        [InlineData("(entmake '((0 . \"XLINE\") (100 . \"AcDbXline\") (10 0 0 0) (11 1 0 0)))")]
        [InlineData("(entmake '((0 . \"LEADER\") (10 0 0 0) (10 5 5 0)))")]
        [InlineData("(entmake '((0 . \"LEADER\") (100 . \"AcDbLeader\") (10 0 0 0) (10 5 5 0)))")]
        [InlineData(
            "(entmake '((0 . \"HATCH\") (10 0 0 0) (210 0 0 1) (2 . \"SOLID\") (70 . 1) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (98 . 0)))"
        )]
        [InlineData(
            "(entmake '((0 . \"HATCH\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"SOLID\") (70 . 1) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (98 . 0)))"
        )]
        [InlineData("(entmake '((0 . \"SOLID\") (10 0 0 0) (11 1 0 0) (12 0 1 0)))")]
        [InlineData("(entmake '((0 . \"TRACE\") (10 0 0 0) (11 1 0 0) (12 0 1 0)))")]
        [InlineData("(entmake '((0 . \"3DFACE\") (10 0 0 0) (11 1 0 0) (12 0 1 0)))")]
        public void Row20_Entmake_RejectsMissing100MarkersOnR13PlusEntities_AndMissingGroup13OnFourCornerEntities(
            string form
        )
        {
            CadCommandSession session = NewSession();
            Assert.Equal("nil", Value(session, form));
            Assert.Equal(0, session.Document.EntityCount);
        }

        #endregion

        #region Row 21: group 420 true colour derives nearest ACI group 62

        [Fact]
        public void Row21_EntmakexWithTrueColor420_SetsNearestAci62_AndDoesNotMatchByLayerFilter()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (07-edge-cases.txt [ssget-truecolor-62-256]):
            Assert.Equal(
                "((62 . 1) (420 . 16711680) nil)",
                Value(
                    session,
                    "(progn (setq e1 (entmakex '((0 . \"POINT\") (10 99 99 0) (420 . 16711680)))) (list (assoc 62 (entget e1)) (assoc 420 (entget e1)) (not (null (ssget \"X\" '((0 . \"POINT\") (62 . 256)))))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r21-tc-orange], [r21-tc-black], [r21-tc-with62-5], [r21-tc-with62-256], [r21-tc-cecolor5]):
            Assert.Equal(
                "((62 . 30) (420 . 16744448))",
                Value(
                    session,
                    "(progn (setq e2 (entmakex '((0 . \"POINT\") (10 0 0 0) (420 . 16744448)))) (list (assoc 62 (entget e2)) (assoc 420 (entget e2))))"
                )
            );
            Assert.Equal(
                "((62 . 18) (420 . 0))",
                Value(
                    session,
                    "(progn (setq e3 (entmakex '((0 . \"POINT\") (10 0 0 0) (420 . 0)))) (list (assoc 62 (entget e3)) (assoc 420 (entget e3))))"
                )
            );
            Assert.Equal(
                "((62 . 1) (420 . 16711680))",
                Value(
                    session,
                    "(progn (setq e4 (entmakex '((0 . \"POINT\") (10 0 0 0) (62 . 5) (420 . 16711680)))) (list (assoc 62 (entget e4)) (assoc 420 (entget e4))))"
                )
            );
            Assert.Equal(
                "((62 . 1) (420 . 16711680))",
                Value(
                    session,
                    "(progn (setq e5 (entmakex '((0 . \"POINT\") (10 0 0 0) (62 . 256) (420 . 16711680)))) (list (assoc 62 (entget e5)) (assoc 420 (entget e5))))"
                )
            );

            Value(session, "(setvar \"CECOLOR\" \"5\")");
            Assert.Equal(
                "((62 . 1) (420 . 16711680))",
                Value(
                    session,
                    "(progn (setq e6 (entmakex '((0 . \"POINT\") (10 0 0 0) (420 . 16711680)))) (list (assoc 62 (entget e6)) (assoc 420 (entget e6))))"
                )
            );
            Value(session, "(setvar \"CECOLOR\" \"BYLAYER\")");
        }

        #endregion
    }
}
