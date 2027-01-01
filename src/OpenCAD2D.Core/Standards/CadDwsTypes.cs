using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>A kind of named object CHECKSTANDARDS compares, as AutoCAD's five plug-ins of the same names.</summary>
    public enum CadDwsKind
    {
        /// <summary>Dimension styles.</summary>
        DimensionStyle,

        /// <summary>Layers.</summary>
        Layer,

        /// <summary>Linetypes.</summary>
        Linetype,

        /// <summary>Text styles.</summary>
        TextStyle,

        /// <summary>Multileader styles.</summary>
        MultileaderStyle,
    }

    /// <summary>A standards file (.dws) associated with a drawing, as the drawing keeps it.</summary>
    public sealed class CadDwsFile
    {
        internal CadDwsFile(string path, string fullPath, bool found)
        {
            Path = path;
            FullPath = fullPath;
            Found = found;
        }

        /// <summary>Gets the path as the drawing keeps it: absolute, or relative to the drawing's folder.</summary>
        public string Path { get; }

        /// <summary>Gets the path the file is read from; the kept path where it was not found.</summary>
        public string FullPath { get; }

        /// <summary>Gets whether the file is there.</summary>
        public bool Found { get; }

        /// <summary>Gets the name of the file without its folder and extension, as the STANDARDS list shows it.</summary>
        public string Title => System.IO.Path.GetFileNameWithoutExtension(Path);
    }

    /// <summary>A property of a problem's object and of the standard it is compared with.</summary>
    public sealed class CadDwsDifference
    {
        internal CadDwsDifference(string property, string current, string standard, bool differs)
        {
            Property = property;
            Current = current;
            Standard = standard;
            Differs = differs;
        }

        /// <summary>Gets the property's name, as AutoCAD words it: Color, Linetype, Width Factor, Text height (DIMTXT).</summary>
        public string Property { get; }

        /// <summary>Gets the value in the drawing.</summary>
        public string Current { get; }

        /// <summary>Gets the value in the standards file.</summary>
        public string Standard { get; }

        /// <summary>Gets whether the two differ.</summary>
        public bool Differs { get; }

        /// <summary>Gives the row in words: <c>Color: current 30, standard white</c>.</summary>
        /// <returns>The words.</returns>
        public override string ToString() =>
            CadTexts.Format("cmd.dws-types.current-standard", Property, Current, Standard);
    }

    /// <summary>A named object of a standards file that a problem's object can be replaced with.</summary>
    public sealed class CadDwsReplacement
    {
        internal CadDwsReplacement(string name, string file, object record, GeometryHelper.Dxf.DxfDatabase source)
        {
            Name = name;
            File = file;
            Record = record;
            Source = source;
        }

        /// <summary>Gets the name, as the standards file spells it.</summary>
        public string Name { get; }

        /// <summary>Gets the standards file it is of.</summary>
        public string File { get; }

        /// <summary>Gets the name of the standards file without its folder and extension.</summary>
        public string FileTitle => System.IO.Path.GetFileNameWithoutExtension(File);

        internal object Record { get; }

        internal GeometryHelper.Dxf.DxfDatabase Source { get; }

        // Every standards file read, in order: a dimension style's child may be in another file than its parent.
        internal IReadOnlyList<GeometryHelper.Dxf.DxfDatabase> Standards { get; set; } =
            Array.Empty<GeometryHelper.Dxf.DxfDatabase>();

        // The child dimension styles of each of those, by name; null for the other kinds.
        internal IReadOnlyList<System.Collections.Generic.Dictionary<
            string,
            GeometryHelper.Dxf.DxfDimStyleTableRecord
        >> Children { get; set; }
    }

    /// <summary>
    /// One thing of a drawing that is not as its standards files have it: a layer, linetype, text style or dimension style whose
    /// name is not in them, or whose properties differ from those of the same name.
    /// </summary>
    public sealed class CadDwsProblem
    {
        internal CadDwsProblem(
            CadDwsKind kind,
            string name,
            IReadOnlyList<CadDwsReplacement> replacements,
            int recommendedIndex
        )
        {
            Kind = kind;
            Name = name;
            Replacements = replacements;
            RecommendedIndex = recommendedIndex;
        }

        /// <summary>Gets the problem's number in its report, from 1.</summary>
        public int Number { get; internal set; }

        /// <summary>Gets the kind of object.</summary>
        public CadDwsKind Kind { get; }

        /// <summary>Gets the object's name in the drawing.</summary>
        public string Name { get; }

        /// <summary>Gets whether the name is in no standards file; false where only the properties differ.</summary>
        public bool IsNameProblem => RecommendedIndex < 0;

        /// <summary>Gets the objects of the standards files the object can be replaced with, file by file, a name listed once.</summary>
        public IReadOnlyList<CadDwsReplacement> Replacements { get; }

        /// <summary>Gets the position of the recommended replacement, the one of the same name; -1 where there is none.</summary>
        public int RecommendedIndex { get; }

        /// <summary>Gets the recommended replacement; null where there is none.</summary>
        public CadDwsReplacement Recommended => RecommendedIndex < 0 ? null : Replacements[RecommendedIndex];

        /// <summary>Gets whether a user marked this problem to be ignored.</summary>
        public bool IsIgnored { get; internal set; }

        /// <summary>Gets who marked it; empty where it is not ignored.</summary>
        public string IgnoredBy { get; internal set; } = string.Empty;

        /// <summary>Gets the problem in AutoCAD's words: <c>Layer 'WALLS1' Name is non-standard</c>.</summary>
        public string Message =>
            IsNameProblem
                ? CadTexts.Format("cmd.dws-types.name-is-non-standard", CadDwsCheck.KindName(Kind), Name)
                : CadTexts.Format("cmd.dws-types.properties-are-non-standard", CadDwsCheck.KindName(Kind), Name);

        // What the object holds of the compared properties, worked out only where asked: the watch asks, a check does not.
        internal Func<string> Signature { get; set; }

        internal Func<CadDwsReplacement, IReadOnlyList<CadDwsDifference>> Compare { get; set; }

        /// <summary>
        /// Gets the properties of the object beside those of a replacement: the compared properties of a layer, linetype or text
        /// style, the same or not; only those that differ for a dimension style; and the two names where they are not the same.
        /// </summary>
        /// <param name="replacement">A replacement of <see cref="Replacements"/>.</param>
        /// <returns>The rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the replacement is null.</exception>
        public IReadOnlyList<CadDwsDifference> Differences(CadDwsReplacement replacement) =>
            Compare(replacement ?? throw new ArgumentNullException(nameof(replacement)));
    }

    /// <summary>What a check of a drawing against its standards files is asked for.</summary>
    public sealed class CadDwsOptions
    {
        /// <summary>Gets or sets whether problems marked as ignored are listed; off until set.</summary>
        public bool ShowIgnored { get; set; }

        /// <summary>Gets or sets the kinds to check; all four where null.</summary>
        public IReadOnlyCollection<CadDwsKind> Kinds { get; set; }
    }
}
