using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Mcp
{
    /// <summary>
    /// The system variables an agent is told about and may set: the ones that a drawing keeps and that drafting needs (units,
    /// text and linetype scales, the current layer and styles, point look). <c>get_variables</c> reads any variable the engine
    /// knows; <c>set_variable</c> only these, so that a variable of the app itself (OSMODE, FILEDIA, the paths) is never changed
    /// from outside.
    /// </summary>
    internal static class SystemVariables
    {
        /// <summary>What a variable holds.</summary>
        public enum VariableKind
        {
            Integer,
            Real,
            Angle,
            Text,
            Point,
        }

        /// <summary>A documented variable.</summary>
        public sealed class Entry
        {
            public Entry(string name, VariableKind kind, bool settable)
            {
                Name = name;
                Kind = kind;
                Settable = settable;
            }

            public string Name { get; }

            public VariableKind Kind { get; }

            public bool Settable { get; }

            /// <summary>What the variable is for, one line, from the engine's own descriptions (the System Variables window shows the same).</summary>
            public string Meaning => CadVariableDescriptions.Of(Name);
        }

        /// <summary>The documented variables, in alphabetical order.</summary>
        public static readonly IReadOnlyList<Entry> Documented = new[]
        {
            new Entry("ANGBASE", VariableKind.Angle, true),
            new Entry("ANGDIR", VariableKind.Integer, true),
            new Entry("ATTMODE", VariableKind.Integer, true),
            new Entry("AUNITS", VariableKind.Integer, true),
            new Entry("AUPREC", VariableKind.Integer, true),
            new Entry("CANNOSCALE", VariableKind.Text, true),
            new Entry("CECOLOR", VariableKind.Text, true),
            new Entry("CELTSCALE", VariableKind.Real, true),
            new Entry("CELTYPE", VariableKind.Text, true),
            new Entry("CELWEIGHT", VariableKind.Integer, true),
            new Entry("CLAYER", VariableKind.Text, true),
            new Entry("CTAB", VariableKind.Text, false),
            new Entry("DIMSCALE", VariableKind.Real, true),
            new Entry("DIMSTYLE", VariableKind.Text, false),
            new Entry("DWGNAME", VariableKind.Text, false),
            new Entry("DWGPREFIX", VariableKind.Text, false),
            new Entry("EXTMAX", VariableKind.Point, false),
            new Entry("EXTMIN", VariableKind.Point, false),
            new Entry("FILLMODE", VariableKind.Integer, true),
            new Entry("HPNAME", VariableKind.Text, true),
            new Entry("HPSCALE", VariableKind.Real, true),
            new Entry("INSUNITS", VariableKind.Integer, true),
            new Entry("LIMMAX", VariableKind.Point, false),
            new Entry("LIMMIN", VariableKind.Point, false),
            new Entry("LTSCALE", VariableKind.Real, true),
            new Entry("LUNITS", VariableKind.Integer, true),
            new Entry("LUPREC", VariableKind.Integer, true),
            new Entry("MEASUREMENT", VariableKind.Integer, true),
            new Entry("MIRRTEXT", VariableKind.Integer, true),
            new Entry("MSLTSCALE", VariableKind.Integer, true),
            new Entry("PDMODE", VariableKind.Integer, true),
            new Entry("PDSIZE", VariableKind.Real, true),
            new Entry("PLINEWID", VariableKind.Real, true),
            new Entry("PSLTSCALE", VariableKind.Integer, true),
            new Entry("TEXTSIZE", VariableKind.Real, true),
            new Entry("TEXTSTYLE", VariableKind.Text, true),
            new Entry("TILEMODE", VariableKind.Integer, false),
            new Entry("UNITMODE", VariableKind.Integer, true),
        };

        /// <summary>Finds a documented variable by name, either case; null where it is not one.</summary>
        public static Entry Find(string name) =>
            name == null
                ? null
                : Documented.FirstOrDefault(e =>
                    string.Equals(e.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)
                );

        /// <summary>Whether <paramref name="entry"/> may be set through <c>set_variable</c>, honouring the engine's read-only flags.</summary>
        public static bool IsSettable(Entry entry)
        {
            if (entry == null || !entry.Settable)
            {
                return false;
            }

            CadSystemVariable registered = RemoteBackend.Commands.Value.FindVariable(entry.Name);
            return registered == null || !registered.IsReadOnly;
        }

        /// <summary>The names the agent may set, for a message.</summary>
        public static string SettableNames() => string.Join(", ", Documented.Where(IsSettable).Select(e => e.Name));
    }
}
