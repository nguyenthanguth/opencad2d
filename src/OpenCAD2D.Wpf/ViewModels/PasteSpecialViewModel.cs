using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// One way Paste Special offers to paste: its name in the list, the paste it runs (PASTECLIP, PASTEBLOCK, PASTEORIG,
    /// TEXT or PICTURE) and what it gives, the Result line.
    /// </summary>
    public sealed class PasteFormatViewModel
    {
        internal PasteFormatViewModel(string name, string answer, string result, bool isEnabled)
        {
            Name = name;
            Answer = answer;
            Result = result;
            IsEnabled = isEnabled;
        }

        /// <summary>Gets the name in the As list: "Drawing entities as a block (PASTEBLOCK)".</summary>
        public string Name { get; }

        /// <summary>Gets the paste it runs: PASTECLIP, PASTEBLOCK, PASTEORIG, TEXT or PICTURE; null for one not offered.</summary>
        public string Answer { get; }

        /// <summary>Gets what it gives, as the Result line says.</summary>
        public string Result { get; }

        /// <summary>Gets whether it can be chosen: the Clipboard holds what it pastes.</summary>
        public bool IsEnabled { get; }
    }

    /// <summary>
    /// The Paste Special dialog (PASTESPEC) as the design draws it: where the Clipboard's contents came from, Paste chosen and
    /// Paste Link not offered, the ways to paste them in the As list, each with what it gives, and Display As Icon greyed, as
    /// OLE is not built. OK answers the PASTESPEC command with the way chosen (<see cref="Answer"/>).
    /// </summary>
    public sealed class PasteSpecialViewModel : ObservableObject
    {
        private PasteFormatViewModel _selected;

        /// <summary>Makes the dialog for what the Clipboard holds.</summary>
        /// <param name="data">What the Clipboard holds; null for nothing.</param>
        public PasteSpecialViewModel(CadClipboardData data)
        {
            bool autoCad = data != null && !data.HasObjects && data.AutoCad != null;
            bool objects = data != null && (data.HasObjects || autoCad);
            bool text = data?.Text != null;
            bool picture = data?.Picture != null;

            if (autoCad)
            {
                Source = CadTexts.Get("ui.paste-special.autocad-entities");
                SourceDetail = CadTexts.Get("ui.paste-special.copied-from-autocad");
            }
            else if (objects)
            {
                Source = CadTexts.Get("ui.paste-special.opencad2d-entities");
                string copied = CadTexts.Plural(
                    "ui.paste-special.objects-copied-from",
                    data.Count,
                    Count(data.Count),
                    data.SourceName ?? CadTexts.Get("ui.paste-special.a-drawing")
                );
                SourceDetail = data.SpaceName == null ? copied : CadTexts.Join(copied, " · ", data.SpaceName);
            }
            else if (text)
            {
                Source = CadTexts.Get("ui.paste-special.unicode-text");
                SourceDetail = CadTexts.Get("ui.paste-special.copied-from-another-application");
            }
            else if (picture)
            {
                Source = CadTexts.Get("ui.paste-special.picture");
                SourceDetail = CadTexts.Get("ui.paste-special.copied-from-another-application");
            }
            else
            {
                Source = CadTexts.Get("ui.paste-special.the-clipboard-is-empty");
                SourceDetail = string.Empty;
            }

            Formats = new List<PasteFormatViewModel>
            {
                new PasteFormatViewModel(
                    CadTexts.Get("ui.paste-special.drawing-entities-pasteclip"),
                    "PASTECLIP",
                    CadTexts.Get("ui.paste-special.inserts-the-clipboard-contents-as-the"),
                    objects
                ),
                new PasteFormatViewModel(
                    CadTexts.Get("ui.paste-special.drawing-entities-as-a-block-pasteblock"),
                    "PASTEBLOCK",
                    CadTexts.Get("ui.paste-special.inserts-the-clipboard-contents-as-one"),
                    objects
                ),
                new PasteFormatViewModel(
                    CadTexts.Get("ui.paste-special.drawing-entities-at-original-coordinates-pasteorig"),
                    "PASTEORIG",
                    CadTexts.Get("ui.paste-special.inserts-the-clipboard-contents-where-they"),
                    objects
                ),
                new PasteFormatViewModel(
                    CadTexts.Get("ui.paste-special.multiline-text-mtext"),
                    "TEXT",
                    CadTexts.Get("ui.paste-special.inserts-the-clipboards-text-as-multiline"),
                    text
                ),
                new PasteFormatViewModel(
                    CadTexts.Get("ui.paste-special.unicode-text"),
                    "TEXT",
                    CadTexts.Get("ui.paste-special.inserts-the-clipboards-text-as-it"),
                    text
                ),
                new PasteFormatViewModel(
                    CadTexts.Get("ui.paste-special.image-png"),
                    "PICTURE",
                    CadTexts.Get("ui.paste-special.inserts-the-clipboards-picture-as-an"),
                    picture
                ),
            };

            _selected = Formats.FirstOrDefault(f => f.IsEnabled);
        }

        /// <summary>Gets what the Clipboard holds, as the Source line names it.</summary>
        public string Source { get; }

        /// <summary>Gets how many objects came from where, the second line of Source.</summary>
        public string SourceDetail { get; }

        /// <summary>Gets the ways to paste, in the order of the As list.</summary>
        public IReadOnlyList<PasteFormatViewModel> Formats { get; }

        /// <summary>Gets or sets the way chosen; one that cannot be chosen is not taken.</summary>
        public PasteFormatViewModel Selected
        {
            get => _selected;
            set
            {
                if (value != null && !value.IsEnabled)
                {
                    return;
                }

                if (Set(ref _selected, value))
                {
                    Raise(nameof(Result));
                    Raise(nameof(CanPaste));
                }
            }
        }

        /// <summary>Gets what the way chosen gives, the Result line.</summary>
        public string Result =>
            _selected?.Result ?? CadTexts.Get("ui.paste-special.the-clipboard-holds-nothing-to-paste");

        /// <summary>Gets whether OK pastes anything.</summary>
        public bool CanPaste => _selected != null;

        /// <summary>Gets the paste OK runs: PASTECLIP, PASTEBLOCK, PASTEORIG, TEXT or PICTURE; null for none.</summary>
        public string Answer => _selected?.Answer;

        private static string Count(int value) => value.ToString("#,0", CultureInfo.InvariantCulture);
    }
}
