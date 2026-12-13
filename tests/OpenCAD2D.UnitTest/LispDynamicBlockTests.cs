using System;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Dynamic blocks through ActiveX: <c>vla-getdynamicblockproperties</c> and the property objects it gives, <c>vla-resetblock</c>
    /// and <c>vla-converttostaticblock</c>, over DOOR, SIGN, NEEDLE and PANEL made by <c>make_dynamic</c> (a plain block each, an
    /// INSERT of it at the origin, an INSERT of the plain block PLAIN at (0, 600)). The rows marked <c>AutoCAD 2021</c> are what
    /// the full AutoCAD 2021 answered on the same blocks (probe of 2026-12-13): a variant 8201 of objects, a value a variant of a
    /// double 5, of a string 8 or of an array of two doubles 8197, the values allowed a variant 8204, and the text of each refusal.
    /// </summary>
    public sealed class LispDynamicBlockTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>The scene: the dynamic block of a drawing and its INSERT <c>ins</c> (the entity name <c>eins</c>), <c>plain</c>, a PLAIN block reference, in a session whose LISP has <c>p0</c> the first property of <c>ins</c> read.</summary>
        private static CadCommandSession Scene(
            out CadDocument document,
            Func<DxfDatabase> make,
            string block,
            string spec
        )
        {
            DxfDatabase database = make();
            var plainBlock = new DxfBlockTableRecord { Name = "PLAIN", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(plainBlock);
            plainBlock.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            var plainInsert = new DxfBlockReference(new GeoPoint3(0, 600, 0), plainBlock);
            database.ModelSpace.AppendEntity(plainInsert);
            string first = database.ModelSpace.OfType<DxfBlockReference>().First().Handle;
            document = CadDocument.From(database, "dyn.dxf");
            CadMake.Run(
                document,
                "make_dynamic",
                new CadMakeArgs().Set("block", block).Set("spec", PlainBlockDrawings.Json(spec)).Set("replace", false)
            );
            CadCommandSession session = Session(document);
            Value(session, "(vl-load-com)");
            Value(
                session,
                "(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)) eins (handent \""
                    + first
                    + "\") ins (vlax-ename->vla-object eins) plain (vlax-ename->vla-object (handent \""
                    + plainInsert.Handle
                    + "\")))"
            );
            Value(
                session,
                "(setq props (vlax-safearray->list (vlax-variant-value (vla-getdynamicblockproperties ins))))"
            );
            return session;
        }

        private static CadCommandSession Door(out CadDocument document) =>
            Scene(out document, () => PlainBlockDrawings.Door(out _), "DOOR", PlainBlockDrawings.DoorSpec);

        private static CadCommandSession Sign(out CadDocument document) =>
            Scene(out document, () => PlainBlockDrawings.Sign(out _), "SIGN", PlainBlockDrawings.SignSpec);

        private static CadCommandSession Needle(out CadDocument document) =>
            Scene(out document, () => PlainBlockDrawings.Needle(out _), "NEEDLE", PlainBlockDrawings.NeedleSpec);

        private static CadCommandSession Panel(out CadDocument document) =>
            Scene(out document, () => PlainBlockDrawings.Panel(out _), "PANEL", PlainBlockDrawings.PanelSpec);

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form.Length > 0 && form[0] != '(' && form[0] != '!' ? "!" + form : form);
            string text = string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
            return Regex.Replace(text, @"(#<VLA-OBJECT \w+) [0-9a-f]{16}>", "$1 @>");
        }

        private static string Error(CadCommandSession session, string form)
        {
            string text = Value(session, form);
            Assert.StartsWith("; error: ", text);
            return text.Substring("; error: ".Length);
        }

        private const string DoubleVariant = "(vlax-make-variant {0} vlax-vbDouble)";

        private static string Put(CadCommandSession session, string property, string value) =>
            Value(session, "(vla-put-value " + property + " " + value + ")");

        private static string Named(string name) =>
            "(car (vl-remove-if-not '(lambda (p) (= (vla-get-propertyname p) \""
            + name
            + "\")) (vlax-safearray->list (vlax-variant-value (vla-getdynamicblockproperties ins)))))";

        [Fact]
        public void GetDynamicBlockProperties_OfADoor_IsAVariantOfObjectsOfItsTwoProperties()
        {
            CadCommandSession session = Door(out _);

            // AutoCAD 2021: VARIANT 8201, a safearray of objects 0 to 1: Width and Origin, the origin shown by none.
            Assert.Equal("8201", Value(session, "(vlax-variant-type (vla-getdynamicblockproperties ins))"));
            Assert.Equal("#<variant 8201 ...>", Value(session, "(vla-getdynamicblockproperties ins)"));
            Assert.Equal("2", Value(session, "(length props)"));
            Assert.Equal("#<VLA-OBJECT IAcadDynamicBlockReferenceProperty @>", Value(session, "(car props)"));
            Assert.Equal("(\"Width\" \"Origin\")", Value(session, "(mapcar 'vla-get-propertyname props)"));
            Assert.Equal(
                "(0 1)",
                Value(
                    session,
                    "(list (vlax-safearray-get-l-bound (vlax-variant-value (vla-getdynamicblockproperties ins)) 1) (vlax-safearray-get-u-bound (vlax-variant-value (vla-getdynamicblockproperties ins)) 1))"
                )
            );
        }

        [Fact]
        public void TheMembersOfADoorsWidth_AreThoseAutoCADGave()
        {
            CadCommandSession session = Door(out _);
            Value(session, "(setq w (car props) o (cadr props))");

            // AutoCAD 2021: Width 900.0 as a variant 5, Distance (2), not read only, shown, no description, no list.
            Assert.Equal("#<variant 5 900>", Value(session, "(vla-get-value w)"));
            Assert.Equal("5", Value(session, "(vlax-variant-type (vla-get-value w))"));
            Assert.Equal("900.0", Value(session, "(vlax-get w 'Value)"));
            Assert.Equal(":vlax-false", Value(session, "(vla-get-readonly w)"));
            Assert.Equal(":vlax-true", Value(session, "(vla-get-show w)"));
            Assert.Equal("2", Value(session, "(vla-get-unitstype w)"));
            Assert.Equal("\"\"", Value(session, "(vla-get-description w)"));
            Assert.Equal("8204", Value(session, "(vlax-variant-type (vla-get-allowedvalues w))"));
            Assert.Equal("nil", Value(session, "(vlax-get w 'AllowedValues)"));
            Assert.Equal(
                "-1",
                Value(session, "(vlax-safearray-get-u-bound (vlax-variant-value (vla-get-allowedvalues w)) 1)")
            );

            // The Origin is not shown, not a distance, and is the array of two doubles the parameter's base point is.
            Assert.Equal(":vlax-false", Value(session, "(vla-get-show o)"));
            Assert.Equal("0", Value(session, "(vla-get-unitstype o)"));
            Assert.Equal("8197", Value(session, "(vlax-variant-type (vla-get-value o))"));
            Assert.Equal("(0.0 0.0)", Value(session, "(vlax-get o 'Value)"));
        }

        [Fact]
        public void TheInterfaceMembersOfAProperty_AreAvailableAndOnlyItsValueIsWritable()
        {
            CadCommandSession session = Door(out _);
            Value(session, "(setq w (car props))");

            foreach (
                string name in new[] { "PropertyName", "AllowedValues", "ReadOnly", "UnitsType", "Show", "Description" }
            )
            {
                Assert.Equal("T", Value(session, "(vlax-property-available-p w '" + name + ")"));
                Assert.Equal("nil", Value(session, "(vlax-property-available-p w '" + name + " T)"));
            }

            Assert.Equal("T", Value(session, "(vlax-property-available-p w 'Value T)"));
            Assert.Equal("nil", Value(session, "(vlax-property-available-p w 'PropertyTypeCode)"));
        }

        [Fact]
        public void TwoReadsOfAProperty_AreNotEqualObjects_AndAReadValueIsOfAnInterfaceThatHasNoObjectID()
        {
            CadCommandSession session = Door(out _);

            // AutoCAD 2021: equal and eq are nil between two reads; vlax-erased-p of one is unable to get ObjectID.
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(equal (car props) (car (vlax-safearray->list (vlax-variant-value (vla-getdynamicblockproperties ins)))))"
                )
            );
            Assert.Equal("T", Value(session, "(equal (car props) (car props))"));
            Assert.Equal(
                "unable to get ObjectID: #<VLA-OBJECT IAcadDynamicBlockReferenceProperty @>",
                Error(session, "(vlax-erased-p (car props))")
            );
        }

        [Fact]
        public void APlainBlockReference_GivesAnEmptyArray_AndTheMethodsPassItOver()
        {
            CadCommandSession session = Door(out CadDocument document);

            // AutoCAD 2021: a variant 8201 of bounds 0 to -1; RESETBLOCK passes over a plain block reference with no error.
            Assert.Equal("8201", Value(session, "(vlax-variant-type (vla-getdynamicblockproperties plain))"));
            Assert.Equal(
                "-1",
                Value(
                    session,
                    "(vlax-safearray-get-u-bound (vlax-variant-value (vla-getdynamicblockproperties plain)) 1)"
                )
            );
            Assert.Equal("0", Value(session, "(vlax-get plain 'IsDynamicBlock)"));
            Assert.Equal("-1", Value(session, "(vlax-get ins 'IsDynamicBlock)"));
            Assert.Equal("nil", Value(session, "(vlax-invoke plain 'GetDynamicBlockProperties)"));
            Assert.Equal(":vlax-false", Value(session, "(vla-get-isdynamicblock plain)"));
            Assert.Equal("\"PLAIN\"", Value(session, "(vla-get-effectivename plain)"));
            Assert.Equal("nil", Value(session, "(vla-resetblock plain)"));
        }

        [Fact]
        public void AWidthPutAsAVariantOfADouble_IsTakenToTheValueSet_AndTheBlockReferenceIsDynamicStill()
        {
            CadCommandSession session = Door(out CadDocument document);
            Value(session, "(setq w " + Named("Width") + ")");

            // AutoCAD 2021: 1130 becomes 1100 at once, 5 becomes 600 and 99999 becomes 1200 (the value set 600 to 1200 by 100).
            Assert.Equal("nil", Put(session, "w", string.Format(DoubleVariant, "1130.0")));
            Assert.Equal("1100.0", Value(session, "(vlax-get w 'Value)"));
            Assert.Equal("1100.0", Value(session, "(vlax-get " + Named("Width") + " 'Value)"));
            Assert.Equal("\"DOOR\"", Value(session, "(vla-get-effectivename ins)"));
            Assert.Equal(":vlax-true", Value(session, "(vla-get-isdynamicblock ins)"));
            Assert.StartsWith("\"*U", Value(session, "(vla-get-name ins)"));
            Assert.Equal("nil", Put(session, "w", "5.0"));
            Assert.Equal("600.0", Value(session, "(vlax-get w 'Value)"));
            Assert.Equal("nil", Put(session, "w", string.Format(DoubleVariant, "99999.0")));
            Assert.Equal("1200.0", Value(session, "(vlax-get w 'Value)"));
            Assert.Equal("nil", Value(session, "(vla-update ins)"));
            DxfBlockReference insert = document.Database.ModelSpace.OfType<DxfBlockReference>().First(e => !e.IsErased);
            Assert.Equal(
                1200.0,
                (double)insert.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width").Value,
                6
            );
        }

        [Fact]
        public void AValuePutOfTheWrongType_IsInvalidInputAndChangesNothing()
        {
            CadCommandSession session = Door(out CadDocument document);
            Value(session, "(setq w " + Named("Width") + ")");

            // AutoCAD 2021: a string, and an integer variant, into a distance: Automation Error. Invalid input.
            Assert.Equal(
                "Automation Error. Invalid input",
                Error(session, "(vla-put-value w (vlax-make-variant \"abc\" vlax-vbString))")
            );
            Assert.Equal(
                "Automation Error. Invalid input",
                Error(session, "(vla-put-value w (vlax-make-variant 5 vlax-vbInteger))")
            );
            Assert.Equal("Automation Error. Invalid input", Error(session, "(vla-put-value w 700)"));
            Assert.Equal("900.0", Value(session, "(vlax-get w 'Value)"));
        }

        [Fact]
        public void APut_IsOneUndoStepOfTheEvaluation()
        {
            CadCommandSession session = Door(out CadDocument document);
            Value(session, "(setq w " + Named("Width") + ")");
            Put(session, "w", string.Format(DoubleVariant, "1130.0"));

            Assert.True(document.Undo());

            Assert.Equal("900.0", Value(session, "(vlax-get " + Named("Width") + " 'Value)"));
            Assert.NotNull(CadDynamicBlocks.Describe(document, "DOOR"));
        }

        [Fact]
        public void ASignsStates_AreAnArrayOfStringVariants_AndAStateItHasNotIsPassedOverWithNoError()
        {
            CadCommandSession session = Sign(out _);
            Value(session, "(setq v (car props))");

            // AutoCAD 2021: Visibility1 "Cross" a variant 8, NoUnits (0), allowed "Cross" and "Tick" a variant 8204 of variants 8.
            Assert.Equal("1", Value(session, "(length props)"));
            Assert.Equal("#<variant 8 Cross>", Value(session, "(vla-get-value v)"));
            Assert.Equal("0", Value(session, "(vla-get-unitstype v)"));
            Assert.Equal("8204", Value(session, "(vlax-variant-type (vla-get-allowedvalues v))"));
            Assert.Equal(
                "(\"Cross\" \"Tick\")",
                Value(
                    session,
                    "(mapcar 'vlax-variant-value (vlax-safearray->list (vlax-variant-value (vla-get-allowedvalues v))))"
                )
            );
            Assert.Equal(
                "(8 8)",
                Value(
                    session,
                    "(mapcar 'vlax-variant-type (vlax-safearray->list (vlax-variant-value (vla-get-allowedvalues v))))"
                )
            );
            Assert.Equal("nil", Put(session, "v", "(vlax-make-variant \"abc\" vlax-vbString)"));
            Assert.Equal("\"Cross\"", Value(session, "(vlax-get v 'Value)"));
            Assert.Equal("nil", Put(session, "v", "(vlax-make-variant \"Tick\" vlax-vbString)"));
            Assert.Equal("\"Tick\"", Value(session, "(vlax-get v 'Value)"));
            Assert.Equal("Automation Error. Invalid input", Error(session, "(vla-put-value v 5.0)"));
            Assert.Equal(
                "Automation Error. Invalid input",
                Error(session, "(vla-put-value v (vlax-make-variant 5 vlax-vbInteger))")
            );
        }

        [Fact]
        public void ANeedlesAngle_IsInRadiansWithAngularUnits_AndItsOriginIsReadOnly()
        {
            CadCommandSession session = Needle(out _);
            Value(session, "(setq a (car props) o (cadr props))");

            // AutoCAD 2021: Angle1 a variant 5 of 0.0, Angular (1); the Origin read only, (50 25); a read only property is Invalid input.
            Assert.Equal("(\"Angle1\" \"Origin\")", Value(session, "(mapcar 'vla-get-propertyname props)"));
            Assert.Equal("1", Value(session, "(vla-get-unitstype a)"));
            Assert.Equal(":vlax-true", Value(session, "(vla-get-readonly o)"));
            Assert.Equal("(50.0 25.0)", Value(session, "(vlax-get o 'Value)"));
            Assert.Equal(
                "Automation Error. Invalid input",
                Error(
                    session,
                    "(vla-put-value o (vlax-make-variant (vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 1)) '(1.0 2.0)) 8197))"
                )
            );
            Assert.Equal("nil", Put(session, "a", string.Format(DoubleVariant, "1.5707963267949")));
            Assert.Equal("1.5708", Value(session, "(rtos (vlax-get a 'Value) 2 4)").Trim('"'));
        }

        [Fact]
        public void APanelsLookup_GivesItsFiveProperties_ASizeSetsWidthAndHeight_AndALabelItHasNotIsRefused()
        {
            CadCommandSession session = Panel(out _);

            // AutoCAD 2021: Width, Origin, Height, Origin, Size, the Size a variant 8 of Small with allowed Small and Large.
            Assert.Equal(
                "(\"Width\" \"Origin\" \"Height\" \"Origin\" \"Size\")",
                Value(session, "(mapcar 'vla-get-propertyname props)")
            );
            Value(session, "(setq s " + Named("Size") + ")");
            Assert.Equal("\"Small\"", Value(session, "(vlax-get s 'Value)"));
            Assert.Equal(
                "Automation Error. Invalid input",
                Error(session, "(vla-put-value s (vlax-make-variant \"NoSuchState\" vlax-vbString))")
            );
            Assert.Equal("Automation Error. Invalid input", Error(session, "(vla-put-value s 5.0)"));
            Assert.Equal("nil", Put(session, "s", "(vlax-make-variant \"Large\" vlax-vbString)"));
            Assert.Equal("\"Large\"", Value(session, "(vlax-get " + Named("Size") + " 'Value)"));
            Assert.Equal("200.0", Value(session, "(vlax-get " + Named("Width") + " 'Value)"));
            Assert.Equal("80.0", Value(session, "(vlax-get " + Named("Height") + " 'Value)"));
        }

        [Fact]
        public void ResetBlock_PutsTheDoorBackToItsOwnBlockAndWidth()
        {
            CadCommandSession session = Door(out _);
            Put(session, Named("Width"), string.Format(DoubleVariant, "1130.0"));
            Assert.StartsWith("\"*U", Value(session, "(vla-get-name ins)"));

            // AutoCAD 2021: the block reference places DOOR again, Width 900.0.
            Assert.Equal("nil", Value(session, "(vla-resetblock ins)"));
            Assert.Equal("\"DOOR\"", Value(session, "(vla-get-name ins)"));
            Assert.Equal("900.0", Value(session, "(vlax-get " + Named("Width") + " 'Value)"));
        }

        [Fact]
        public void ConvertToStaticBlock_OfADynamicInsert_PlacesAStaticBlockOfThatName()
        {
            CadCommandSession session = Door(out CadDocument document);
            Put(session, Named("Width"), string.Format(DoubleVariant, "1130.0"));

            // AutoCAD 2021: the block reference places S2, which is no dynamic block; it lists no property.
            Assert.Equal("nil", Value(session, "(vla-converttostaticblock ins \"S2\")"));
            Assert.Equal("\"S2\"", Value(session, "(vla-get-name ins)"));
            Assert.Equal("\"S2\"", Value(session, "(vla-get-effectivename ins)"));
            Assert.Equal(":vlax-false", Value(session, "(vla-get-isdynamicblock ins)"));
            Assert.Equal(
                ":vlax-false",
                Value(session, "(vla-get-isdynamicblock (vla-item (vla-get-blocks doc) \"S2\"))")
            );
            Assert.Equal(
                "-1",
                Value(
                    session,
                    "(vlax-safearray-get-u-bound (vlax-variant-value (vla-getdynamicblockproperties ins)) 1)"
                )
            );
            Assert.Equal(4, document.Database.BlockTable["S2"].Count(e => !e.IsErased));
            Assert.Equal(
                ":vlax-true",
                Value(session, "(vla-get-isdynamicblock (vla-item (vla-get-blocks doc) \"DOOR\"))")
            );
        }

        [Fact]
        public void ConvertToStaticBlock_Refuses_ADuplicateNameAndAnInvalidOne_AndAnEmptyNameMakesAnAnonymousBlock()
        {
            CadCommandSession session = Door(out CadDocument document);

            // AutoCAD 2021: Duplicate key for a block of the name; Invalid input for a/b; an empty name an anonymous *U block.
            Assert.Equal("Automation Error. Duplicate key", Error(session, "(vla-converttostaticblock ins \"PLAIN\")"));
            Assert.Equal("Automation Error. Duplicate key", Error(session, "(vla-converttostaticblock ins \"door\")"));
            Assert.Equal("Automation Error. Invalid input", Error(session, "(vla-converttostaticblock ins \"a/b\")"));
            Assert.Equal("nil", Value(session, "(vla-converttostaticblock ins \"\")"));
            Assert.StartsWith("\"*U", Value(session, "(vla-get-name ins)"));
            Assert.Equal(":vlax-false", Value(session, "(vla-get-isdynamicblock ins)"));
            Assert.Equal(
                "-1",
                Value(
                    session,
                    "(vlax-safearray-get-u-bound (vlax-variant-value (vla-getdynamicblockproperties ins)) 1)"
                )
            );
        }

        [Fact]
        public void ConvertToStaticBlock_OfAPlainBlockReference_PlacesACopyOfItsBlockUnderTheName()
        {
            CadCommandSession session = Door(out CadDocument document);

            // AutoCAD 2021: a plain block reference is taken to a new block STATICX that draws what it drew.
            Assert.Equal("nil", Value(session, "(vla-converttostaticblock plain \"STATICX\")"));
            Assert.Equal("\"STATICX\"", Value(session, "(vla-get-name plain)"));
            Assert.Single(document.Database.BlockTable["STATICX"], e => !e.IsErased);
            Assert.Single(document.Database.BlockTable["PLAIN"], e => !e.IsErased);
        }

        [Fact]
        public void ConvertToStaticBlock_OfAPlainBlockReference_KeepsTheBlocksAttributeFlagCommentsAndExtendedData()
        {
            CadCommandSession session = Door(out CadDocument document);
            DxfBlockTableRecord plain = document.Database.BlockTable["PLAIN"];
            plain.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "v", "TAG1", "Tag", null) { Height = 2.5 }
            );
            plain.Comments = "a note";
            plain.XData = new[] { new DxfTypedValue(1001, "GHAPP"), new DxfTypedValue(1000, "hello") };

            Assert.Equal("nil", Value(session, "(vla-converttostaticblock plain \"STATICX\")"));

            DxfBlockTableRecord copy = document.Database.BlockTable["STATICX"];
            Assert.True(copy.HasAttributeDefinitions);
            Assert.Equal("a note", copy.Comments);
            Assert.Equal("hello", Assert.Single(copy.GetXDataForApplication("GHAPP"), v => v.TypeCode == 1000).Value);
            Assert.Equal(2, copy.Count(e => !e.IsErased));
        }

        [Fact]
        public void ConvertToStaticBlock_OfANameThatStartsWithAStar_MakesAnAnonymousBlock_ExceptStarUAndDigits()
        {
            CadCommandSession session = Door(out CadDocument document);

            // AutoCAD 2021: "*X" is no error and the reference places an anonymous *U block; "*U9" is Invalid input.
            Assert.Equal("Automation Error. Invalid input", Error(session, "(vla-converttostaticblock plain \"*U9\")"));
            Assert.Equal("\"PLAIN\"", Value(session, "(vla-get-name plain)"));
            Assert.Equal("nil", Value(session, "(vla-converttostaticblock plain \"*X\")"));
            Assert.StartsWith("\"*U", Value(session, "(vla-get-name plain)"));
            Assert.False(document.Database.BlockTable.Has("*X"));
        }

        [Fact]
        public void AProperty_IsNoObjectWithAnID_SoWriteEnabledAndReadEnabledSayUnableToGetObjectID()
        {
            CadCommandSession session = Door(out _);

            // AutoCAD 2021: vlax-write-enabled-p and vlax-read-enabled-p of a property are unable to get ObjectID, as vlax-erased-p is,
            // also when the block reference is on a locked layer (which is nil for the block reference).
            string expected = "unable to get ObjectID: #<VLA-OBJECT IAcadDynamicBlockReferenceProperty @>";
            Assert.Equal(expected, Error(session, "(vlax-write-enabled-p (car props))"));
            Assert.Equal(expected, Error(session, "(vlax-read-enabled-p (car props))"));
            Assert.Equal("T", Value(session, "(vlax-write-enabled-p ins)"));
        }

        [Fact]
        public void AProperty_OfAnErasedBlockReference_IsAnObjectWasErasedError()
        {
            CadCommandSession session = Door(out _);
            Value(session, "(setq w (car props))");
            Value(session, "(entdel eins)");

            Assert.Equal("Automation Error. Object was erased", Error(session, "(vla-get-value w)"));
            Assert.Equal("Automation Error. Object was erased", Error(session, "(vla-get-propertyname w)"));
        }

        [Fact]
        public void AValuePutOnALockedLayer_IsRefused()
        {
            CadCommandSession session = Door(out CadDocument document);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "Locked" });
            document.Database.LayerTable["Locked"].IsLocked = true;
            (
                (DxfBlockReference)
                    document.FindEntity(document.Database.ModelSpace.OfType<DxfBlockReference>().First().Handle)
            ).Layer = "Locked";
            Value(session, "(setq w " + Named("Width") + ")");

            Assert.Equal(
                "Automation Error. On locked layer",
                Error(session, "(vla-put-value w (vlax-make-variant 1000.0 vlax-vbDouble))")
            );
            Assert.Equal("Automation Error. On locked layer", Error(session, "(vla-resetblock ins)"));
            Assert.Equal("Automation Error. On locked layer", Error(session, "(vla-converttostaticblock ins \"X1\")"));
            Assert.False(document.Database.BlockTable.Has("X1"));
            Assert.Equal("900.0", Value(session, "(vlax-get w 'Value)"));
        }
    }
}
