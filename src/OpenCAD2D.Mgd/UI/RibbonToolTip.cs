using System.ComponentModel;
using System.Windows.Media;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.UI
{
    /// <summary>The base of a tooltip of the ribbon, AutoCAD's <c>RibbonToolTipBase</c>.</summary>
    public abstract class RibbonToolTipBase : INotifyPropertyChanged
    {
        /// <summary>The name of <see cref="Title"/>.</summary>
        public static readonly string TitlePropertyName = "Title";

        /// <summary>The name of <see cref="Content"/>.</summary>
        public static readonly string ContentPropertyName = "Content";

        /// <summary>The name of <see cref="Image"/>.</summary>
        public static readonly string ImagePropertyName = "Image";

        private string _title;
        private object _content;
        private ImageSource _image;

        /// <summary>Makes an empty tooltip.</summary>
        protected RibbonToolTipBase() { }

        /// <summary>Raised after a property changed.</summary>
        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>Gets or sets the first line; the item's text where null.</summary>
        public string Title
        {
            get => _title;
            set => Set(ref _title, value, TitlePropertyName);
        }

        /// <summary>Gets or sets what is under the title: a string, or anything WPF can show.</summary>
        public object Content
        {
            get => _content;
            set => Set(ref _content, value, ContentPropertyName);
        }

        /// <summary>Gets or sets a picture under the content.</summary>
        public ImageSource Image
        {
            get => _image;
            set => Set(ref _image, value, ImagePropertyName);
        }

        /// <summary>Raises <see cref="PropertyChanged"/> and has the ribbon drawn again.</summary>
        /// <param name="propertyName">The property's name.</param>
        protected void NotifyPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            ToolRibbon.Changed();
        }

        private protected void Set<T>(ref T field, T value, string name)
        {
            if (!Equals(field, value))
            {
                field = value;
                NotifyPropertyChanged(name);
            }
        }
    }

    /// <summary>
    /// A tooltip of the ribbon, AutoCAD's <c>RibbonToolTip</c>: a title with the command's name, words and a picture, and
    /// more of them under, all shown at once.
    /// </summary>
    public class RibbonToolTip : RibbonToolTipBase
    {
        /// <summary>The name of <see cref="Command"/>.</summary>
        public static readonly string CommandPropertyName = "Command";

        /// <summary>The name of <see cref="Shortcut"/>.</summary>
        public static readonly string ShortcutPropertyName = "Shortcut";

        /// <summary>The name of <see cref="ExpandedContent"/>.</summary>
        public static readonly string ExpandedContentPropertyName = "ExpandedContent";

        /// <summary>The name of <see cref="ExpandedImage"/>.</summary>
        public static readonly string ExpandedImagePropertyName = "ExpandedImage";

        private string _command;
        private string _shortcut;
        private object _expanded;
        private ImageSource _expandedImage;

        /// <summary>Makes an empty tooltip.</summary>
        public RibbonToolTip() { }

        /// <summary>Gets or sets the command's name, written after the title.</summary>
        public string Command
        {
            get => _command;
            set => Set(ref _command, value, CommandPropertyName);
        }

        /// <summary>Gets or sets the keys, written after the title where there is no <see cref="Command"/>.</summary>
        public string Shortcut
        {
            get => _shortcut;
            set => Set(ref _shortcut, value, ShortcutPropertyName);
        }

        /// <summary>Gets or sets what is under the content.</summary>
        public object ExpandedContent
        {
            get => _expanded;
            set => Set(ref _expanded, value, ExpandedContentPropertyName);
        }

        /// <summary>Gets or sets the picture under the expanded content.</summary>
        public ImageSource ExpandedImage
        {
            get => _expandedImage;
            set => Set(ref _expandedImage, value, ExpandedImagePropertyName);
        }
    }
}
