using System;
using System.ComponentModel;
using System.Reflection;
using System.Windows.Media;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.UI
{
    /// <summary>
    /// What a ribbon panel holds, AutoCAD's <c>RibbonItem</c>: the base of buttons, boxes, labels, separators and row panels.
    /// A change of a property is drawn at once.
    /// </summary>
    public class RibbonItem : INotifyPropertyChanged
    {
        /// <summary>The name of <see cref="Id"/>.</summary>
        public static readonly string IdPropertyName = "Id";

        /// <summary>The name of <see cref="Name"/>.</summary>
        public static readonly string NamePropertyName = "Name";

        /// <summary>The name of <see cref="Text"/>.</summary>
        public static readonly string TextPropertyName = "Text";

        /// <summary>The name of <see cref="Description"/>.</summary>
        public static readonly string DescriptionPropertyName = "Description";

        /// <summary>The name of <see cref="Tag"/>.</summary>
        public static readonly string TagPropertyName = "Tag";

        /// <summary>The name of <see cref="Image"/>.</summary>
        public static readonly string ImagePropertyName = "Image";

        /// <summary>The name of <see cref="LargeImage"/>.</summary>
        public static readonly string LargeImagePropertyName = "LargeImage";

        /// <summary>The name of <see cref="Size"/>.</summary>
        public static readonly string SizePropertyName = "Size";

        /// <summary>The name of <see cref="ShowText"/>.</summary>
        public static readonly string ShowTextPropertyName = "ShowText";

        /// <summary>The name of <see cref="ShowImage"/>.</summary>
        public static readonly string ShowImagePropertyName = "ShowImage";

        /// <summary>The name of <see cref="IsEnabled"/>.</summary>
        public static readonly string IsEnabledPropertyName = "IsEnabled";

        /// <summary>The name of <see cref="IsVisible"/>.</summary>
        public static readonly string IsVisiblePropertyName = "IsVisible";

        /// <summary>The name of <see cref="ToolTip"/>.</summary>
        public static readonly string ToolTipPropertyName = "ToolTip";

        /// <summary>The name of <see cref="IsToolTipEnabled"/>.</summary>
        public static readonly string IsToolTipEnabledPropertyName = "IsToolTipEnabled";

        /// <summary>The name of <see cref="ShowToolTipOnDisabled"/>.</summary>
        public static readonly string ShowToolTipOnDisabledPropertyName = "ShowToolTipOnDisabled";

        /// <summary>The name of <see cref="Width"/>.</summary>
        public static readonly string WidthPropertyName = "Width";

        /// <summary>The name of <see cref="MinWidth"/>.</summary>
        public static readonly string MinWidthPropertyName = "MinWidth";

        private string _id = string.Empty;
        private string _name;
        private string _text;
        private string _description;
        private string _uid;
        private object _tag;
        private object _toolTip;
        private ImageSource _image;
        private ImageSource _largeImage;
        private RibbonItemSize _size = RibbonItemSize.Standard;
        private bool _showText;
        private bool _showImage = true;
        private bool _isEnabled = true;
        private bool _isVisible = true;
        private bool _isToolTipEnabled = true;
        private bool _showToolTipOnDisabled = true;
        private double _width = double.NaN;
        private double _minWidth;

        /// <summary>Makes an item.</summary>
        public RibbonItem() { }

        /// <summary>Raised after a property changed.</summary>
        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>Gets or sets the item's identity, which <c>FindItem</c> looks for.</summary>
        public string Id
        {
            get => _id;
            set => Set(ref _id, value, IdPropertyName);
        }

        /// <summary>Gets or sets the item's name.</summary>
        public string Name
        {
            get => _name;
            set => Set(ref _name, value, NamePropertyName);
        }

        /// <summary>Gets or sets the item's words, drawn where <see cref="ShowText"/>.</summary>
        public string Text
        {
            get => _text;
            set => Set(ref _text, value, TextPropertyName);
        }

        /// <summary>Gets or sets what the item is for, which its tooltip says where it has none of its own.</summary>
        public string Description
        {
            get => _description;
            set => Set(ref _description, value, DescriptionPropertyName);
        }

        /// <summary>Gets or sets the unique identity, which the tool keeps.</summary>
        public string UID
        {
            get => _uid;
            set => Set(ref _uid, value, "UID");
        }

        /// <summary>Gets or sets what the tool keeps with the item.</summary>
        public object Tag
        {
            get => _tag;
            set => Set(ref _tag, value, TagPropertyName);
        }

        /// <summary>
        /// Gets or sets the tooltip: a <see cref="RibbonToolTip"/>, a string, or anything WPF can show. Null gives
        /// <see cref="Text"/> and <see cref="Description"/>.
        /// </summary>
        public object ToolTip
        {
            get => _toolTip;
            set => Set(ref _toolTip, value, ToolTipPropertyName);
        }

        /// <summary>Gets or sets whether the item shows a tooltip.</summary>
        public bool IsToolTipEnabled
        {
            get => _isToolTipEnabled;
            set => Set(ref _isToolTipEnabled, value, IsToolTipEnabledPropertyName);
        }

        /// <summary>Gets or sets whether the tooltip shows while the item is off.</summary>
        public bool ShowToolTipOnDisabled
        {
            get => _showToolTipOnDisabled;
            set => Set(ref _showToolTipOnDisabled, value, ShowToolTipOnDisabledPropertyName);
        }

        /// <summary>Gets or sets the picture of a standard item, drawn 16 wide.</summary>
        public ImageSource Image
        {
            get => _image;
            set => Set(ref _image, Frozen(value), ImagePropertyName);
        }

        /// <summary>Gets or sets the picture of a large item, drawn 32 wide.</summary>
        public ImageSource LargeImage
        {
            get => _largeImage;
            set => Set(ref _largeImage, Frozen(value), LargeImagePropertyName);
        }

        /// <summary>Gets or sets whether the item is as high as the panel or one row of three.</summary>
        public RibbonItemSize Size
        {
            get => _size;
            set => Set(ref _size, value, SizePropertyName);
        }

        /// <summary>Gets or sets whether <see cref="Text"/> is drawn.</summary>
        public bool ShowText
        {
            get => _showText;
            set => Set(ref _showText, value, ShowTextPropertyName);
        }

        /// <summary>Gets or sets whether the picture is drawn.</summary>
        public bool ShowImage
        {
            get => _showImage;
            set => Set(ref _showImage, value, ShowImagePropertyName);
        }

        /// <summary>Gets or sets whether the item can be used.</summary>
        public bool IsEnabled
        {
            get => _isEnabled;
            set => Set(ref _isEnabled, value, IsEnabledPropertyName);
        }

        /// <summary>Gets or sets whether the item is drawn.</summary>
        public bool IsVisible
        {
            get => _isVisible;
            set => Set(ref _isVisible, value, IsVisiblePropertyName);
        }

        /// <summary>Gets or sets the width of a text box; NaN for the item's own.</summary>
        public double Width
        {
            get => _width;
            set => Set(ref _width, value, WidthPropertyName);
        }

        /// <summary>Gets or sets the least width of the item.</summary>
        public double MinWidth
        {
            get => _minWidth;
            set => Set(ref _minWidth, value, MinWidthPropertyName);
        }

        internal Assembly Owner { get; set; }

        // Whether a window has drawn the item, from when a list takes its first item and tells of a change of it.
        internal bool IsInitialized { get; private set; }

        internal virtual void Initialize() => IsInitialized = true;

        /// <summary>Raises <see cref="PropertyChanged"/> and has the ribbon drawn again.</summary>
        /// <param name="propertyName">The property's name.</param>
        protected void NotifyPropertyChanged(string propertyName) => OnPropertyChanged(propertyName);

        /// <summary>Raises two properties' <see cref="PropertyChanged"/>.</summary>
        /// <param name="propertyName">The first property's name.</param>
        /// <param name="propertyName2">The second property's name.</param>
        protected void NotifyPropertyChanged(string propertyName, string propertyName2)
        {
            OnPropertyChanged(propertyName);
            OnPropertyChanged(propertyName2);
        }

        /// <summary>Raises <see cref="PropertyChanged"/> and has the ribbon drawn again.</summary>
        /// <param name="propertyName">The property's name.</param>
        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            ToolRibbon.Changed();
        }

        // Sets a field and tells of it where the value is another, as AutoCAD 2021 raises nothing for the same one.
        private protected bool Set<T>(ref T field, T value, string name)
        {
            if (Equals(field, value))
            {
                return false;
            }

            field = value;
            NotifyPropertyChanged(name);
            return true;
        }

        // A command may run on a thread of its own, and the window draws on its own: a frozen picture is good on both.
        private static ImageSource Frozen(ImageSource image)
        {
            if (image != null && !image.IsFrozen && image.CanFreeze)
            {
                image.Freeze();
            }

            return image;
        }
    }
}
