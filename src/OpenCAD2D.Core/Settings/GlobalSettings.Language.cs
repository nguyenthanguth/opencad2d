using System.Globalization;

namespace OpenCAD2D
{
    public sealed partial class GlobalSettings
    {
        /// <summary>
        /// The tag of the language the window is shown in (<c>vi</c>), as the file keeps it, or null where none was chosen:
        /// a tag this version does not know is kept as it is and shows English.
        /// </summary>
        internal string Language { get; set; }

        /// <summary>Whether <see cref="Load"/> found no file at all: the app was never closed on this machine.</summary>
        internal bool IsFirstStart { get; private set; }

        /// <summary>The language the window is shown in: English where none was chosen or the tag is not known.</summary>
        internal CadLanguage ShownLanguage => CadLanguage.Find(Language) ?? CadLanguage.English;

        /// <summary>
        /// At a first start takes the language Windows speaks (app-languages.md); a machine with a file from an earlier
        /// version stays English until its user chooses. Written with the file when it is first written.
        /// </summary>
        /// <param name="windows">The language of Windows, <see cref="CultureInfo.CurrentUICulture"/>.</param>
        internal void ChooseFirstLanguage(CultureInfo windows)
        {
            if (IsFirstStart && Language == null)
            {
                Language = CadLanguage.ForWindows(windows).Tag;
            }
        }
    }
}
