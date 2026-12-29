using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>How many fields an evaluation found and worked out, as AutoCAD's <c>FieldEvaluationResult</c>.</summary>
    public struct FieldEvaluationResult
    {
        internal FieldEvaluationResult(int found, int evaluated)
        {
            Found = found;
            Evaluated = evaluated;
        }

        /// <summary>Gets how many fields were found.</summary>
        public int Found { get; }

        /// <summary>Gets how many were worked out.</summary>
        public int Evaluated { get; }
    }

    /// <summary>
    /// A field, as AutoCAD's <c>Field</c>: its code, as <c>%&lt;\AcVar Date&gt;%</c>, and what it came to. Give one to a text
    /// with <see cref="DBObject.SetField(Field)"/>; it is worked out with the fields the program's FIELD command knows.
    /// </summary>
    public class Field : DBObject
    {
        // What a field not worked out shows.
        private const string Unevaluated = "####";

        // What a field no text holds was last worked out to.
        private string _worked;

        /// <summary>Makes a field of no code, in no drawing.</summary>
        public Field()
            : this(@"%<\AcVar Date>%", true) { }

        /// <summary>Makes a text field of a code, in no drawing.</summary>
        /// <param name="fieldCode">The words, with each field in its markers.</param>
        public Field(string fieldCode)
            : this(fieldCode, true) { }

        /// <summary>Makes a field of a code, in no drawing.</summary>
        /// <param name="fieldCode">The code.</param>
        /// <param name="textField">True for words with fields among them, false for one field in its markers.</param>
        public Field(string fieldCode, bool textField)
            : base(Wrapping.Made(() => new DxfField(fieldCode, textField))) { }

        internal Field(Database database, ulong handle)
            : base(database, handle) { }

        private DxfField Made => (DxfField)Dxf;

        /// <summary>Gets the name of what evaluates the field: <c>_text</c> for words with fields, else as AcVar.</summary>
        public string EvaluatorId => Made.EvaluatorId;

        /// <summary>Gets whether the field is words with fields among them.</summary>
        public bool IsTextField => Made.IsTextField;

        /// <summary>Gets the code without its markers, the codes of the fields among words in their places.</summary>
        /// <returns>The code.</returns>
        public string GetFieldCode() => Home == null ? Codes(Made, false, 0) : CadFields.CodeOf(Made);

        // The code as it is typed, each field in its markers.
        internal string Marked() => IsTextField ? Codes(Made, true, 0) : "%<" + Codes(Made, true, 0) + ">%";

        private static string Codes(DxfField field, bool marked, int depth)
        {
            string code = field.GetFieldCode();
            DxfField[] children = depth < 8 ? field.GetChildren() : Array.Empty<DxfField>();

            for (int i = 0; i < children.Length; i++)
            {
                string child = Codes(children[i], marked, depth + 1);
                code = code.Replace(
                    "%<\\_FldIdx " + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ">%",
                    marked ? "%<" + child + ">%" : child,
                    StringComparison.Ordinal
                );
            }

            return code;
        }

        /// <summary>
        /// Gets what the field came to; #### before it is worked out. The words of a text field are those of the text that
        /// holds it.
        /// </summary>
        /// <returns>The words.</returns>
        public string GetStringValue()
        {
            if (Home == null)
            {
                // Words with no field among them are what they come to.
                return _worked ?? (IsTextField && Made.GetChildren().Length == 0 ? Made.GetFieldCode() : Unevaluated);
            }

            string value =
                IsTextField && Holder() is DxfEntity holder && !(holder is DxfAttributeDefinition)
                    ? CadFields.Words(holder)
                    : CadFields.ValueOf(Made);
            return value.Length > 0 ? value : Unevaluated;
        }

        /// <summary>Gets <see cref="GetStringValue"/>.</summary>
        public object Value => GetStringValue();

        /// <summary>Gets the fields among the words of a text field.</summary>
        /// <returns>The fields.</returns>
        public Field[] GetChildren() =>
            Made.GetChildren().Select(child => Home == null ? (Field)Detached(child) : ChildOf(child)).ToArray();

        /// <summary>Gets the ids of the fields among the words.</summary>
        /// <returns>The ids; none of a field in no drawing.</returns>
        public ObjectId[] GetChildrenIds() =>
            Home == null ? Array.Empty<ObjectId>() : Made.GetChildren().Select(Home.IdOf).ToArray();

        private Field ChildOf(DxfField child) => new Field(Home, Home.IdOf(child).Number) { IsReadEnabled = true };

        /// <summary>Works the field out again, with the words of the text that holds it where one does.</summary>
        public void Evaluate() => Evaluate((int)FieldEvaluationContext.Demand, Database);

        /// <summary>Works the field out again, with the words of the text that holds it where one does.</summary>
        /// <param name="evaluationOptions">What it is worked out for, a <see cref="FieldEvaluationContext"/>.</param>
        /// <param name="database">The drawing.</param>
        /// <exception cref="Runtime.Exception">eNotImplementedYet in a drawing opened in the background.</exception>
        public void Evaluate(int evaluationOptions, Database database)
        {
            Database drawing = Home ?? database ?? HostApplicationServices.WorkingDatabase;

            if (drawing?.Document is not CadDocument document)
            {
                throw new Exception(
                    ErrorStatus.NotImplementedYet,
                    "A field is worked out in the drawing of a document."
                );
            }

            if (Holder() is DxfEntity holder)
            {
                Home.UpdateFields(new[] { holder }, evaluationOptions);
            }
            else
            {
                _worked = CadFields.Evaluated(Marked(), Database.FieldContext(document, evaluationOptions));
            }
        }

        // The entity whose ACAD_FIELD dictionary holds the field, at any depth of fields.
        private DxfEntity Holder()
        {
            DxfDBObject at = Home == null ? null : Dxf;

            for (int up = 0; up < 8 && at != null && !(at is DxfEntity); up++)
            {
                at =
                    ulong.TryParse(at.OwnerHandle, System.Globalization.NumberStyles.HexNumber, null, out ulong owner)
                    && owner != 0
                        ? Home.Find(owner)
                        : null;
            }

            return at as DxfEntity;
        }
    }
}
