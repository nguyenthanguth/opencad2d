using System.Collections.Generic;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>A tab of the file tabs strip: Start, or an open drawing with its name, its mark of changes and its cross.</summary>
    public sealed class FileTabViewModel : ObservableObject
    {
        private static readonly string StartText = CadTexts.Get("ui.main.start-tab");

        private string _name;
        private bool _isModified;
        private bool _isCurrent;
        private bool _isReadOnly;

        internal FileTabViewModel(object file)
        {
            File = file;
            _name = file == null ? StartText : string.Empty;
        }

        /// <summary>What the window keeps of the drawing; null for Start.</summary>
        internal object File { get; }

        /// <summary>Gets whether it is the Start tab, which is no drawing.</summary>
        public bool IsStart => File == null;

        /// <summary>Gets the path or key of the drawing; null for Start.</summary>
        public string Path { get; internal set; }

        /// <summary>Gets the name, as Plan.dwg.</summary>
        public string Name
        {
            get => _name;
            internal set
            {
                if (Set(ref _name, value))
                {
                    Raise(nameof(Label));
                }
            }
        }

        /// <summary>Gets the words on the tab: the name, with * after it while the drawing has changes not saved.</summary>
        public string Label => _isModified ? _name + "*" : _name;

        /// <summary>Gets whether the drawing has changes not saved.</summary>
        public bool IsModified
        {
            get => _isModified;
            internal set
            {
                if (Set(ref _isModified, value))
                {
                    Raise(nameof(Label));
                }
            }
        }

        /// <summary>Gets whether it is the tab shown.</summary>
        public bool IsCurrent
        {
            get => _isCurrent;
            internal set => Set(ref _isCurrent, value);
        }

        /// <summary>Gets whether the drawing is read-only, shown with a padlock.</summary>
        public bool IsReadOnly
        {
            get => _isReadOnly;
            internal set => Set(ref _isReadOnly, value);
        }

        /// <inheritdoc/>
        public override string ToString() => Label;
    }

    /// <summary>One space of the hover preview of a file tab: Model or a layout, with its picture once it is drawn.</summary>
    public sealed class FileTabSpaceViewModel : ObservableObject
    {
        private ImageSource _picture;

        internal FileTabSpaceViewModel(string name) => Name = name;

        /// <summary>Gets the name of the space.</summary>
        public string Name { get; }

        /// <summary>Gets the picture, 134 by 86; null until drawn, and always with FILETABPREVIEW 0.</summary>
        public ImageSource Picture
        {
            get => _picture;
            internal set => Set(ref _picture, value);
        }
    }

    /// <summary>What hovering a file tab shows: the path of the drawing and its spaces.</summary>
    public sealed class FileTabPreviewViewModel
    {
        internal FileTabPreviewViewModel(string path, bool pictures, IReadOnlyList<FileTabSpaceViewModel> spaces)
        {
            Path = path;
            HasPictures = pictures;
            Spaces = spaces;
        }

        /// <summary>Gets the path of the file, or the name of a drawing never saved.</summary>
        public string Path { get; }

        /// <summary>Gets whether the spaces are shown as pictures (FILETABPREVIEW 1) and not as a list of names.</summary>
        public bool HasPictures { get; }

        /// <summary>Gets Model and each layout, in the order of the space tabs.</summary>
        public IReadOnlyList<FileTabSpaceViewModel> Spaces { get; }
    }
}
