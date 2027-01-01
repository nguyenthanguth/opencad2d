using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>An element of the drawing window whose colour Drawing Window Colors changes, as the crosshairs or the background.</summary>
    public sealed class WindowColorElement
    {
        internal WindowColorElement(
            string name,
            bool isAvailable,
            Func<GlobalSettings, int> get,
            Action<GlobalSettings, int> set,
            Action<GlobalSettings> restore
        )
        {
            Name = name;
            IsAvailable = isAvailable;
            Get = get;
            Set = set;
            Restore = restore;
        }

        /// <summary>Gets the name AutoCAD's list gives it: Uniform background, Crosshairs, Autotrack vector, 2d Autosnap marker.</summary>
        public string Name { get; }

        /// <summary>Gets whether the colour can be changed; false for an element OpenCAD2D has no colour for, drawn grey in the list.</summary>
        public bool IsAvailable { get; }

        internal Func<GlobalSettings, int> Get { get; }

        internal Action<GlobalSettings, int> Set { get; }

        internal Action<GlobalSettings> Restore { get; }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>A context of Drawing Window Colors: 2D model space, Sheet / layout, Block editor, Command line or Plot preview.</summary>
    public sealed class WindowColorContext
    {
        internal WindowColorContext(string name, bool isAvailable, IReadOnlyList<WindowColorElement> elements)
        {
            Name = name;
            IsAvailable = isAvailable;
            Elements = elements;
        }

        /// <summary>Gets the name AutoCAD's list gives it.</summary>
        public string Name { get; }

        /// <summary>Gets whether the context can be chosen; false for the 3D ones, drawn grey in the list. The Command line can: its elements are all grey, as the command line follows the app's theme.</summary>
        public bool IsAvailable { get; }

        /// <summary>Gets the interface elements of the context, in AutoCAD's order.</summary>
        public IReadOnlyList<WindowColorElement> Elements { get; }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>
    /// Drawing Window Colors, as AutoCAD 2021's dialog of Options' Display and Drafting tabs: a context (2D model space, Sheet /
    /// layout, Block editor, Command line, Plot preview), an interface element of it, and its colour, with Restore current element,
    /// Restore current context, Restore all contexts and Restore classic colors, and a preview of 2D model space in the colours
    /// chosen. It edits the settings it is given, which Options keeps until Apply or OK, and gives back on Cancel.
    /// </summary>
    public sealed class DrawingWindowColorsViewModel : ObservableObject
    {
        /// <summary>The name of the first context, whose elements Drafting's Colors... opens on.</summary>
        public static readonly string ModelSpace = CadTexts.Get("ui.drawing-window-colors.2d-model-space");

        /// <summary>The name of the element of the 2D autosnap marker, which Drafting's Colors... opens on.</summary>
        public static readonly string AutosnapMarker = CadTexts.Get("ui.drawing-window-colors.2d-autosnap-marker");

        /// <summary>The words of the last choice of the colour list: it opens Select Color.</summary>
        public static readonly string SelectColor = CadTexts.Get("ui.drawing-window-colors.select-color");

        /// <summary>The colours of the list, by AutoCAD's names.</summary>
        public static readonly IReadOnlyList<KeyValuePair<string, int>> NamedColors = new[]
        {
            new KeyValuePair<string, int>(CadTexts.Get("ui.drawing-window-colors.black"), 0x000000),
            new KeyValuePair<string, int>(CadTexts.Get("ui.drawing-window-colors.red"), 0xFF0000),
            new KeyValuePair<string, int>(CadTexts.Get("ui.drawing-window-colors.yellow"), 0xFFFF00),
            new KeyValuePair<string, int>(CadTexts.Get("ui.drawing-window-colors.green"), 0x00FF00),
            new KeyValuePair<string, int>(CadTexts.Get("ui.drawing-window-colors.cyan"), 0x00FFFF),
            new KeyValuePair<string, int>(CadTexts.Get("ui.drawing-window-colors.blue"), 0x0000FF),
            new KeyValuePair<string, int>(CadTexts.Get("ui.drawing-window-colors.magenta"), 0xFF00FF),
            new KeyValuePair<string, int>(CadTexts.Get("ui.drawing-window-colors.white"), 0xFFFFFF),
        };

        private const int DefaultPreviewGround = 0x5B6573;
        private readonly GlobalSettings _settings;
        private WindowColorContext _context;
        private WindowColorElement _element;

        /// <summary>Makes the dialog's logic over the settings Options is editing.</summary>
        /// <param name="settings">The settings; the colours chosen are written into them.</param>
        /// <param name="context">The name of the context shown first; null for 2D model space.</param>
        /// <param name="element">The name of the element selected first; null for the first of the context.</param>
        /// <exception cref="ArgumentNullException">Thrown when the settings are null.</exception>
        public DrawingWindowColorsViewModel(GlobalSettings settings, string context = null, string element = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            Contexts = MakeContexts();
            _context = Contexts.FirstOrDefault(c =>
                c.IsAvailable && string.Equals(c.Name, context, StringComparison.OrdinalIgnoreCase)
            ) ?? Contexts[0];
            _element = _context.Elements.FirstOrDefault(e =>
                e.IsAvailable && string.Equals(e.Name, element, StringComparison.OrdinalIgnoreCase)
            ) ?? _context.Elements[0];
            RestoreElementCommand = new DelegateCommand(_ => RestoreElement(), _ => _element.IsAvailable);
            RestoreContextCommand = new DelegateCommand(_ => RestoreContext());
            RestoreAllCommand = new DelegateCommand(_ => RestoreAll());
            RestoreClassicCommand = new DelegateCommand(_ => RestoreClassic());
        }

        /// <summary>Gets the contexts, in AutoCAD's order: 2D model space, Sheet / layout, the two 3D projections (grey), Block editor, Command line (grey) and Plot preview.</summary>
        public IReadOnlyList<WindowColorContext> Contexts { get; }

        /// <summary>Gets or sets the context shown; one drawn grey cannot be chosen.</summary>
        public WindowColorContext SelectedContext
        {
            get => _context;
            set
            {
                if (value != null && value.IsAvailable && Contexts.Contains(value) && Set(ref _context, value))
                {
                    _element = _context.Elements.FirstOrDefault(e => e.IsAvailable) ?? _context.Elements[0];
                    RaiseAll();
                }
            }
        }

        /// <summary>Gets the interface elements of the context shown.</summary>
        public IReadOnlyList<WindowColorElement> Elements => _context.Elements;

        /// <summary>Gets or sets the interface element chosen; one OpenCAD2D has no colour for is drawn grey, and its colour cannot be changed.</summary>
        public WindowColorElement SelectedElement
        {
            get => _element;
            set
            {
                if (value != null && _context.Elements.Contains(value) && Set(ref _element, value))
                {
                    RaiseAll();
                }
            }
        }

        /// <summary>Gets whether the element chosen has a colour that can be changed.</summary>
        public bool IsColorEnabled => _element.IsAvailable;

        /// <summary>Gets or sets the colour of the element chosen as 0xRRGGBB; where it cannot be changed the colour is black and a value set is not taken.</summary>
        public int Rgb
        {
            get => _element.IsAvailable ? _element.Get(_settings) : 0;
            set
            {
                if (_element.IsAvailable && (value & 0xFFFFFF) != Rgb)
                {
                    _element.Set(_settings, value & 0xFFFFFF);
                    RaiseAll();
                }
            }
        }

        /// <summary>Gets the colours the list offers: the colour chosen where it is none of AutoCAD's named ones, then Black to White, then Select Color....</summary>
        public IReadOnlyList<string> ColorOptions =>
            NamedColors.Any(c => c.Value == Rgb)
                ? NamedColors.Select(c => c.Key).Concat(new[] { SelectColor }).ToList()
                : new[] { GlobalSettings.Hex(Rgb) }
                    .Concat(NamedColors.Select(c => c.Key))
                    .Concat(new[] { SelectColor })
                    .ToList();

        /// <summary>
        /// Gets or sets the colour of the element chosen by the name in the list: Black, Red, Yellow, Green, Cyan, Blue, Magenta
        /// or White, or the #RRGGBB of another colour; Select Color... asks <see cref="PickColor"/> for a colour and leaves the
        /// colour as it was where none is given.
        /// </summary>
        public string ColorName
        {
            get
            {
                KeyValuePair<string, int> named = NamedColors.FirstOrDefault(c => c.Value == Rgb);
                return named.Key ?? GlobalSettings.Hex(Rgb);
            }
            set
            {
                if (!_element.IsAvailable || value == null)
                {
                    return;
                }

                if (string.Equals(value, SelectColor, StringComparison.Ordinal))
                {
                    int? picked = PickColor?.Invoke(Rgb);

                    if (picked.HasValue)
                    {
                        Rgb = picked.Value;
                    }
                    else
                    {
                        Raise(nameof(ColorName));
                    }

                    return;
                }

                KeyValuePair<string, int> named = NamedColors.FirstOrDefault(c => c.Key == value);

                if (named.Key != null)
                {
                    Rgb = named.Value;
                }
                else if (GlobalSettings.TryParseHex(value, out int typed))
                {
                    Rgb = typed;
                }
            }
        }

        /// <summary>Gets or sets how the window asks for a colour of Select Color: given the colour as 0xRRGGBB, the colour chosen, or null where it was cancelled.</summary>
        public Func<int, int?> PickColor { get; set; }

        /// <summary>Gets whether Tint for X, Y, Z is ticked: it is, and greyed, as AutoCAD leaves it for the colours of a drawing in 2D.</summary>
        public bool TintForXyz => true;

        /// <summary>Gets the command of Restore current element: the colour of the element chosen as it was drawn before any was chosen.</summary>
        public ICommand RestoreElementCommand { get; }

        /// <summary>Gets the command of Restore current context: the colours of every element of the context shown.</summary>
        public ICommand RestoreContextCommand { get; }

        /// <summary>Gets the command of Restore all contexts: the colours of every element of every context.</summary>
        public ICommand RestoreAllCommand { get; }

        /// <summary>Gets the command of Restore classic colors: AutoCAD's classic set, a black 2D model space, a white sheet of paper and the other elements drawn as they always were; the Block Editor's and the plot preview's grounds are kept.</summary>
        public ICommand RestoreClassicCommand { get; }

        /// <summary>Gets the colour behind the preview, that of the context shown: the canvas of model space, the area round the paper of a layout, the Block Editor's, the ground of the plot preview.</summary>
        public int PreviewBackground => BackgroundOf(_context);

        /// <summary>Gets the colour of the sketch's lines in the preview: the one that shows on its background.</summary>
        public int PreviewInk => CanvasOptions.AutomaticCrosshair(PaperOrBackground);

        /// <summary>Gets whether the preview shows a sheet of paper over its background, as the Sheet / layout context does.</summary>
        public bool ShowsPaper => _context.Name == "Sheet / layout";

        /// <summary>Gets the colour of the sheet of paper in the preview of the layout.</summary>
        public int PreviewPaper => _settings.Paper;

        /// <summary>Gets the colour of the crosshairs in the preview: the one chosen, else the one that shows on the background.</summary>
        public int PreviewCrosshair => Chosen(CrosshairKey) ?? CanvasOptions.AutomaticCrosshair(PaperOrBackground);

        /// <summary>Gets the colour of the tracking vector in the preview.</summary>
        public int PreviewAutotrack => Chosen(AutotrackKey) ?? CadSnapMarker.ColorOn(MarkerGround(_settings, Prefix));

        /// <summary>Gets the colour of the autosnap marker in the preview.</summary>
        public int PreviewAutosnap => Chosen(AutosnapKey) ?? CadSnapMarker.ColorOn(MarkerGround(_settings, Prefix));

        private string Prefix =>
            _context.Name == "Sheet / layout" ? CadTexts.Get("ui.drawing-window-colors.layout")
            : _context.Name == "Block editor" ? CadTexts.Get("ui.drawing-window-colors.block")
            : CadTexts.Get("ui.drawing-window-colors.model");

        private string CrosshairKey => Prefix + ".crosshairs";

        private string AutotrackKey => Prefix + ".autotrack";

        private string AutosnapKey => Prefix + ".autosnap";

        // The crosshairs show over the paper in a layout, over the canvas in the other contexts.
        private int PaperOrBackground => _context.Name == "Sheet / layout" ? _settings.Paper : PreviewBackground;

        private int? Chosen(string key) => _settings.TryGetWindowColor(key, out int rgb) ? rgb : (int?)null;

        private int BackgroundOf(WindowColorContext context) =>
            context.Name == "Sheet / layout" ? Chosen(GlobalSettings.LayoutUniform) ?? _settings.CanvasBackground
            : context.Name == "Block editor" ? _settings.BlockEditorBackground
            : context.Name == "Plot preview" ? Chosen(GlobalSettings.PreviewUniform) ?? DefaultPreviewGround
            : _settings.CanvasBackground;

        private void RaiseAll()
        {
            Raise(nameof(SelectedContext));
            Raise(nameof(Elements));
            Raise(nameof(SelectedElement));
            Raise(nameof(IsColorEnabled));
            Raise(nameof(Rgb));
            Raise(nameof(ColorName));
            Raise(nameof(ColorOptions));
            Raise(nameof(PreviewBackground));
            Raise(nameof(PreviewInk));
            Raise(nameof(ShowsPaper));
            Raise(nameof(PreviewPaper));
            Raise(nameof(PreviewCrosshair));
            Raise(nameof(PreviewAutotrack));
            Raise(nameof(PreviewAutosnap));
            ((DelegateCommand)RestoreElementCommand).RaiseCanExecuteChanged();
        }

        private void RestoreElement()
        {
            _element.Restore(_settings);
            RaiseAll();
        }

        private void RestoreContext()
        {
            foreach (WindowColorElement element in _context.Elements.Where(e => e.IsAvailable))
            {
                element.Restore(_settings);
            }

            RaiseAll();
        }

        private void RestoreAll()
        {
            foreach (WindowColorElement element in Contexts.SelectMany(c => c.Elements).Where(e => e.IsAvailable))
            {
                element.Restore(_settings);
            }

            RaiseAll();
        }

        private void RestoreClassic()
        {
            // The Block Editor's ground and the plot preview's are OpenCAD2D's own, and not part of AutoCAD's classic set.
            int block = _settings.BlockEditorBackground;
            bool hasPreview = _settings.TryGetWindowColor(GlobalSettings.PreviewUniform, out int preview);
            RestoreAll();
            _settings.BlockEditorBackground = block;
            _settings.SetWindowColor(GlobalSettings.PreviewUniform, hasPreview ? preview : (int?)null);
            RaiseAll();
        }

        private static WindowColorElement Background(
            string name,
            Func<GlobalSettings, int> get,
            Action<GlobalSettings, int> set,
            int fallback
        ) => new WindowColorElement(name, true, get, set, s => set(s, fallback));

        // An element kept in the settings' window colours: it is drawn as it always was until the drawer chooses a colour.
        private static WindowColorElement Kept(string name, string key, Func<GlobalSettings, int> automatic) =>
            new WindowColorElement(
                name,
                true,
                s => s.TryGetWindowColor(key, out int rgb) ? rgb : automatic(s),
                (s, rgb) => s.SetWindowColor(key, rgb),
                s => s.SetWindowColor(key, null)
            );

        private static WindowColorElement Grey(string name) =>
            new WindowColorElement(name, false, s => 0, (s, rgb) => { }, s => { });

        // The ground the canvas picks the colour of its markers by: the canvas's, or in a layout the area round the paper.
        private static int MarkerGround(GlobalSettings settings, string prefix) =>
            prefix == "layout" && settings.TryGetWindowColor(GlobalSettings.LayoutUniform, out int ground)
                ? ground
                : settings.CanvasBackground;

        private static IReadOnlyList<WindowColorElement> Interface(
            WindowColorElement uniform,
            string prefix,
            Func<GlobalSettings, int> crosshair,
            params WindowColorElement[] more
        )
        {
            var list = new List<WindowColorElement> { uniform };
            list.AddRange(more);
            list.Add(Kept(CadTexts.Get("ui.drawing-window-colors.crosshairs"), prefix + ".crosshairs", crosshair));
            list.Add(Grey(CadTexts.Get("ui.drawing-window-colors.grid-major-lines")));
            list.Add(Grey(CadTexts.Get("ui.drawing-window-colors.grid-minor-lines")));
            list.Add(Grey(CadTexts.Get("ui.drawing-window-colors.grid-axis-lines")));
            list.Add(
                Kept(CadTexts.Get("ui.drawing-window-colors.autotrack-vector"), prefix + ".autotrack", s =>
                    CadSnapMarker.ColorOn(MarkerGround(s, prefix))
                )
            );
            list.Add(Kept(AutosnapMarker, prefix + ".autosnap", s => CadSnapMarker.ColorOn(MarkerGround(s, prefix))));
            list.Add(Grey(CadTexts.Get("ui.drawing-window-colors.dynamic-dimension-lines")));
            list.Add(Grey(CadTexts.Get("ui.drawing-window-colors.drafting-tool-tip")));
            list.Add(Grey(CadTexts.Get("ui.drawing-window-colors.drafting-tool-tip-contour")));
            list.Add(Grey(CadTexts.Get("ui.drawing-window-colors.drafting-tool-tip-background")));
            list.Add(Grey(CadTexts.Get("ui.drawing-window-colors.control-vertices-hull")));
            list.Add(Grey(CadTexts.Get("ui.drawing-window-colors.light-glyphs")));
            list.Add(Grey(CadTexts.Get("ui.drawing-window-colors.camera-glyphs-color")));
            return list;
        }

        private static IReadOnlyList<WindowColorContext> MakeContexts() =>
            new[]
            {
                new WindowColorContext(
                    ModelSpace,
                    true,
                    Interface(
                        Background(
                            CadTexts.Get("ui.drawing-window-colors.uniform-background"),
                            s => s.CanvasBackground,
                            (s, rgb) => s.CanvasBackground = rgb,
                            0x000000
                        ),
                        CadTexts.Get("ui.drawing-window-colors.model"),
                        s => CanvasOptions.AutomaticCrosshair(s.CanvasBackground)
                    )
                ),
                new WindowColorContext(
                    CadTexts.Get("ui.drawing-window-colors.sheet-layout"),
                    true,
                    Interface(
                        Kept(
                            CadTexts.Get("ui.drawing-window-colors.uniform-background"),
                            GlobalSettings.LayoutUniform,
                            s => s.CanvasBackground
                        ),
                        CadTexts.Get("ui.drawing-window-colors.layout"),
                        s => CanvasOptions.AutomaticCrosshair(s.Paper),
                        Background(
                            CadTexts.Get("ui.drawing-window-colors.paper-background"),
                            s => s.Paper,
                            (s, rgb) => s.Paper = rgb,
                            0xFFFFFF
                        )
                    )
                ),
                new WindowColorContext(
                    CadTexts.Get("ui.drawing-window-colors.3d-parallel-projection"),
                    false,
                    new[] { Grey(CadTexts.Get("ui.drawing-window-colors.uniform-background")) }
                ),
                new WindowColorContext(
                    CadTexts.Get("ui.drawing-window-colors.3d-perspective-projection"),
                    false,
                    new[] { Grey(CadTexts.Get("ui.drawing-window-colors.uniform-background")) }
                ),
                new WindowColorContext(
                    CadTexts.Get("ui.drawing-window-colors.block-editor"),
                    true,
                    Interface(
                        Background(
                            CadTexts.Get("ui.drawing-window-colors.uniform-background"),
                            s => s.BlockEditorBackground,
                            (s, rgb) => s.BlockEditorBackground = rgb,
                            0x3B4049
                        ),
                        CadTexts.Get("ui.drawing-window-colors.block"),
                        s => CanvasOptions.AutomaticCrosshair(s.BlockEditorBackground)
                    )
                ),
                new WindowColorContext(
                    CadTexts.Get("ui.drawing-window-colors.command-line"),
                    true,
                    new[]
                    {
                        Grey(CadTexts.Get("ui.drawing-window-colors.command-history-background")),
                        Grey(CadTexts.Get("ui.drawing-window-colors.command-history-text")),
                        Grey(CadTexts.Get("ui.drawing-window-colors.active-prompt-background")),
                        Grey(CadTexts.Get("ui.drawing-window-colors.active-prompt-text")),
                        Grey(CadTexts.Get("ui.drawing-window-colors.temporary-prompt-background")),
                        Grey(CadTexts.Get("ui.drawing-window-colors.temporary-prompt-text")),
                        Grey(CadTexts.Get("ui.drawing-window-colors.command-option-keyword")),
                        Grey(CadTexts.Get("ui.drawing-window-colors.command-option-background")),
                        Grey(CadTexts.Get("ui.drawing-window-colors.command-option-highlighted")),
                    }
                ),
                new WindowColorContext(
                    CadTexts.Get("ui.drawing-window-colors.plot-preview"),
                    true,
                    new[]
                    {
                        Kept(
                            CadTexts.Get("ui.drawing-window-colors.uniform-background"),
                            GlobalSettings.PreviewUniform,
                            s => DefaultPreviewGround
                        ),
                    }
                ),
            };

        /// <inheritdoc/>
        public override string ToString() => _context.Name + ": " + _element.Name + " " + GlobalSettings.Hex(Rgb);
    }
}
