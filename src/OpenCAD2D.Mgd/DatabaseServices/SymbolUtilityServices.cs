using System;
using System.Linq;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// The names a drawing keeps and the rules of names, as AutoCAD 2021's <c>SymbolUtilityServices</c>, letters of either
    /// case the same.
    /// </summary>
    public sealed class SymbolUtilityServices
    {
        // AutoCAD 2021's longest name of a record, long names and the names of before them.
        private const int Longest = 255;
        private const int LongestOld = 31;

        // What no name has; a | is taken between other letters only.
        private const string Refused = "<>/\\\":;?*,=`";

        /// <summary>Makes the object; every member is static.</summary>
        public SymbolUtilityServices() { }

        /// <summary>Gets the name of the block of model space.</summary>
        public static string BlockModelSpaceName => "*Model_Space";

        /// <summary>Gets the name of the block of the paper space shown.</summary>
        public static string BlockPaperSpaceName => "*Paper_Space";

        /// <summary>Gets the name of the layer of definition points.</summary>
        public static string LayerDefpointsName => "Defpoints";

        /// <summary>Gets the name of the layer every drawing has.</summary>
        public static string LayerZeroName => "0";

        /// <summary>Gets the name of the linetype ByBlock.</summary>
        public static string LinetypeByBlockName => "ByBlock";

        /// <summary>Gets the name of the linetype ByLayer.</summary>
        public static string LinetypeByLayerName => "ByLayer";

        /// <summary>Gets the name of the linetype Continuous.</summary>
        public static string LinetypeContinuousName => "Continuous";

        /// <summary>Gets the name of the application every drawing has.</summary>
        public static string RegAppAcadName => "ACAD";

        /// <summary>Gets the name of the text style every drawing has.</summary>
        public static string TextStyleStandardName => "Standard";

        /// <summary>Gets the name of the records of the viewports shown.</summary>
        public static string ViewportActiveName => "*Active";

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>Gets whether a name is that of a block of paper space, of any layout.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where it is.</returns>
        public static bool IsBlockLayoutName(string name) =>
            name?.StartsWith(BlockPaperSpaceName, StringComparison.OrdinalIgnoreCase) == true;

        /// <summary>Gets whether a name is <see cref="BlockModelSpaceName"/>.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where it is.</returns>
        public static bool IsBlockModelSpaceName(string name) => Same(name, BlockModelSpaceName);

        /// <summary>Gets whether a name is <see cref="BlockPaperSpaceName"/>.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where it is.</returns>
        public static bool IsBlockPaperSpaceName(string name) => Same(name, BlockPaperSpaceName);

        /// <summary>Gets whether a name is <see cref="LayerDefpointsName"/>.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where it is.</returns>
        public static bool IsLayerDefpointsName(string name) => Same(name, LayerDefpointsName);

        /// <summary>Gets whether a name is <see cref="LayerZeroName"/>.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where it is.</returns>
        public static bool IsLayerZeroName(string name) => Same(name, LayerZeroName);

        /// <summary>Gets whether a name is <see cref="LinetypeByBlockName"/>.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where it is.</returns>
        public static bool IsLinetypeByBlockName(string name) => Same(name, LinetypeByBlockName);

        /// <summary>Gets whether a name is <see cref="LinetypeByLayerName"/>.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where it is.</returns>
        public static bool IsLinetypeByLayerName(string name) => Same(name, LinetypeByLayerName);

        /// <summary>Gets whether a name is <see cref="LinetypeContinuousName"/>.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where it is.</returns>
        public static bool IsLinetypeContinuousName(string name) => Same(name, LinetypeContinuousName);

        /// <summary>Gets whether a name is <see cref="RegAppAcadName"/>.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where it is.</returns>
        public static bool IsRegAppAcadName(string name) => Same(name, RegAppAcadName);

        /// <summary>Gets whether a name is <see cref="TextStyleStandardName"/>.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where it is.</returns>
        public static bool IsTextStyleStandardName(string name) => Same(name, TextStyleStandardName);

        /// <summary>Gets whether a name is <see cref="ViewportActiveName"/>.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where it is.</returns>
        public static bool IsViewportActiveName(string name) => Same(name, ViewportActiveName);

        private static ObjectId Named(Database database, ObjectId table, string name)
        {
            if (table.IsNull)
            {
                return ObjectId.Null;
            }

            var records = (SymbolTable)database.Wrap(table.Number, database.Find(table.Number));
            return records.Has(name) ? records[name] : ObjectId.Null;
        }

        /// <summary>Gets the block of model space.</summary>
        /// <param name="databasePointer">The drawing.</param>
        /// <returns>The id.</returns>
        public static ObjectId GetBlockModelSpaceId(Database databasePointer) => databasePointer.BlockNamed(true);

        /// <summary>Gets the block of the paper space shown.</summary>
        /// <param name="databasePointer">The drawing.</param>
        /// <returns>The id.</returns>
        public static ObjectId GetBlockPaperSpaceId(Database databasePointer) => databasePointer.BlockNamed(false);

        /// <summary>Gets the layer 0.</summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The id.</returns>
        public static ObjectId GetLayerZeroId(Database database) => database.LayerZero;

        /// <summary>Gets the layer Defpoints; null where the drawing has none.</summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The id.</returns>
        public static ObjectId GetLayerDefpointsId(Database database) => database.LayerId(LayerDefpointsName);

        /// <summary>Gets the linetype ByBlock.</summary>
        /// <param name="databasePointer">The drawing.</param>
        /// <returns>The id.</returns>
        public static ObjectId GetLinetypeByBlockId(Database databasePointer) => databasePointer.ByBlockLinetype;

        /// <summary>Gets the linetype ByLayer.</summary>
        /// <param name="databasePointer">The drawing.</param>
        /// <returns>The id.</returns>
        public static ObjectId GetLinetypeByLayerId(Database databasePointer) => databasePointer.ByLayerLinetype;

        /// <summary>Gets the linetype Continuous.</summary>
        /// <param name="databasePointer">The drawing.</param>
        /// <returns>The id.</returns>
        public static ObjectId GetLinetypeContinuousId(Database databasePointer) => databasePointer.ContinuousLinetype;

        /// <summary>Gets the application ACAD.</summary>
        /// <param name="databasePointer">The drawing.</param>
        /// <returns>The id; null where the drawing has none.</returns>
        public static ObjectId GetRegAppAcadId(Database databasePointer) =>
            Named(databasePointer, databasePointer.RegAppTableId, RegAppAcadName);

        /// <summary>Gets the text style Standard.</summary>
        /// <param name="databasePointer">The drawing.</param>
        /// <returns>The id; null where the drawing has none.</returns>
        public static ObjectId GetTextStyleStandardId(Database databasePointer) =>
            databasePointer.TextStyleNamed(TextStyleStandardName);

        /// <summary>Gets whether the drawing takes long names (EXTNAMES).</summary>
        /// <param name="database">The drawing.</param>
        /// <returns>True where it does.</returns>
        public static bool IsCompatibilityMode(Database database) =>
            (database ?? throw new ArgumentNullException(nameof(database))).AllowExtendedNames;

        /// <summary>
        /// Gets how long a name may be; InvalidOperationException for an old long name, as AutoCAD 2021 throws.
        /// </summary>
        /// <param name="isNewName">True for a name about to be given.</param>
        /// <param name="compatibilityMode">True for long names.</param>
        /// <returns>31, or 255 for a new long name.</returns>
        public static int GetMaxSymbolNameLength(bool isNewName, bool compatibilityMode) =>
            !compatibilityMode ? LongestOld
            : isNewName ? Longest
            : throw new InvalidOperationException();

        // Whether a name is one the drawing takes.
        internal static bool IsName(string name, bool allowVerticalBar) =>
            !string.IsNullOrEmpty(name)
            && name.Trim().Length == name.Length
            && !name.Where((c, i) => IsRefused(name, i, allowVerticalBar)).Any();

        // A | stands between other letters where it may stand at all.
        private static bool IsRefused(string name, int at, bool allowVerticalBar)
        {
            char c = name[at];
            return c < ' '
                || Refused.Contains(c)
                || (c == '|' && (!allowVerticalBar || at == 0 || at == name.Length - 1));
        }

        private static bool IsOld(string name, int at, bool allowVerticalBar)
        {
            char c = name[at];
            return char.IsLetterOrDigit(c)
                || c is '$' or '_' or '-'
                || (c == '|' && !IsRefused(name, at, allowVerticalBar));
        }

        /// <summary>Refuses a name the drawing does not take (eInvalidInput).</summary>
        /// <param name="name">The name.</param>
        /// <param name="allowVerticalBar">Whether a | between other letters is taken, as in a name of an attached drawing.</param>
        public static void ValidateSymbolName(string name, bool allowVerticalBar)
        {
            if (!IsName(name, allowVerticalBar))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        private static ErrorStatus Old(string name, bool allowVerticalBar) =>
            string.IsNullOrEmpty(name) ? ErrorStatus.InvalidInput
            : name.Length > LongestOld ? ErrorStatus.StringTooLong
            : name.Where((c, i) => !IsOld(name, i, allowVerticalBar)).Any() ? ErrorStatus.InvalidInput
            : ErrorStatus.OK;

        /// <summary>Refuses a name the drawings of before long names do not take: 31 letters, digits, $, _ and - at most.</summary>
        /// <param name="name">The name.</param>
        /// <param name="allowVerticalBar">Whether a | between other letters is taken.</param>
        public static void ValidatePreExtendedSymbolName(string name, bool allowVerticalBar)
        {
            ErrorStatus status = Old(name, allowVerticalBar);

            if (status != ErrorStatus.OK)
            {
                throw new Exception(status);
            }
        }

        /// <summary>Says whether a name is taken.</summary>
        /// <param name="name">The name.</param>
        /// <param name="isNewName">Makes no difference, as in AutoCAD 2021 for these rules.</param>
        /// <param name="allowVerticalBar">Whether a | between other letters is taken.</param>
        /// <param name="compatibilityMode">True for long names, false for the names of before them.</param>
        /// <returns>OK, InvalidInput or StringTooLong.</returns>
        public static ErrorStatus ValidateCompatibleSymbolName(
            string name,
            bool isNewName,
            bool allowVerticalBar,
            bool compatibilityMode
        ) =>
            !compatibilityMode ? Old(name, allowVerticalBar)
            : !IsName(name, allowVerticalBar) ? ErrorStatus.InvalidInput
            : name.Length > Longest ? ErrorStatus.StringTooLong
            : ErrorStatus.OK;

        /// <summary>Puts <c>_</c> where a name has what is not taken; eInvalidInput for no name.</summary>
        /// <param name="oldName">The name.</param>
        /// <param name="allowVerticalBar">Whether a | between other letters stays.</param>
        /// <returns>The name.</returns>
        public static string RepairSymbolName(string oldName, bool allowVerticalBar)
        {
            if (string.IsNullOrEmpty(oldName))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            // The spaces at either end.
            int first = oldName.Length - oldName.TrimStart().Length;
            int past = oldName.TrimEnd().Length;
            return string.Concat(
                oldName.Select((c, i) => i < first || i >= past || IsRefused(oldName, i, allowVerticalBar) ? '_' : c)
            );
        }

        /// <summary>Makes a name one of before long names: capitals, <c>_</c> where it has another character.</summary>
        /// <param name="oldName">The name, 31 characters at most.</param>
        /// <param name="allowVerticalBar">Whether a | between other letters stays.</param>
        /// <returns>The name.</returns>
        public static string RepairPreExtendedSymbolName(string oldName, bool allowVerticalBar)
        {
            if (string.IsNullOrEmpty(oldName))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            if (oldName.Length > LongestOld)
            {
                throw new Exception(ErrorStatus.StringTooLong);
            }

            return string.Concat(
                oldName.Select((c, i) => IsOld(oldName, i, allowVerticalBar) ? char.ToUpperInvariant(c) : '_')
            );
        }

        /// <summary>Makes the name a record of an attached drawing takes: the drawing's name, a | and the record's.</summary>
        /// <param name="dwgName">The drawing's name.</param>
        /// <param name="symbolName">The record's name.</param>
        /// <returns>The name.</returns>
        public static string MakeDependentName(string dwgName, string symbolName) => dwgName + "|" + symbolName;

        /// <summary>Gets the name a block inserted from a file takes.</summary>
        /// <param name="pathName">The file.</param>
        /// <returns>The file's name with no extension.</returns>
        public static string GetBlockNameFromInsertPathName(string pathName) =>
            Path.GetFileNameWithoutExtension(pathName) ?? string.Empty;

        /// <summary>Gets the file a block's name stands for: a .dwg where it names no extension.</summary>
        /// <param name="blockName">The name.</param>
        /// <returns>The file.</returns>
        public static string GetInsertPathNameFromBlockName(string blockName) =>
            Path.HasExtension(blockName) ? blockName : blockName + ".dwg";

        /// <summary>Gets the name of a file, one extension taken off.</summary>
        /// <param name="pathName">The file.</param>
        /// <param name="extensions">The extension taken off, without its point.</param>
        /// <returns>The name.</returns>
        public static string GetSymbolNameFromPathName(string pathName, string extensions) =>
            Same(Path.GetExtension(pathName), "." + extensions)
                ? Path.GetFileNameWithoutExtension(pathName)
                : Path.GetFileName(pathName) ?? string.Empty;

        /// <summary>Gets the file a name stands for, the extension added where it names none.</summary>
        /// <param name="symbolName">The name.</param>
        /// <param name="extensions">The extension, without its point.</param>
        /// <returns>The file.</returns>
        public static string GetPathNameFromSymbolName(string symbolName, string extensions) =>
            Path.HasExtension(symbolName) || string.IsNullOrEmpty(extensions)
                ? symbolName
                : symbolName + "." + extensions;
    }
}
