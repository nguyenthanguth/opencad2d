using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's Blocks palette, which INSERT (I) and BLOCKSPALETTE show beside the window and leave open until
    /// BLOCKSPALETTECLOSE: the tabs Current drawing, Recent and Other drawing, the tiles of the blocks filtered, and the
    /// insertion options. A tile clicked starts an INSERT of its block on the drawing shown, and the palette stays. It follows
    /// the drawing shown and its blocks, and closes with the last drawing. Its logic is <see cref="BlocksPaletteViewModel"/>.
    /// </summary>
    public partial class BlocksPaletteWindow : Window
    {
        private static BlocksPaletteWindow _open;
        private MainViewModel _main;
        private CadDocument _document;

        // What the drawing changed since the tiles were listed, which the queued Refresh takes up.
        private bool _behind;
        private bool _redefined;

        /// <summary>Makes the palette over its view model, opened on the model's tab: Recent where Insert's gallery asks for it.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public BlocksPaletteWindow(BlocksPaletteViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            string tab = model.Tab;
            InitializeComponent();
            DataContext = model;
            ShowTab(tab);
            // A drawing saved since the tiles were listed has a file now: its blocks can be favorites.
            Root.MouseEnter += (sender, e) => Model.Restar();
        }

        /// <summary>Gets the view model.</summary>
        public BlocksPaletteViewModel Model { get; private set; }

        /// <summary>Gets the palette's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        // The window a dialog of the palette is shown over: its own while it floats, the main one while it is docked.
        private Window Host => CadPaletteFrame.HostOf(Root, this);

        /// <summary>
        /// Shows the palette over a window, left open beside it: the one open already is brought to the front and given the
        /// view model, keeping its filter and insertion options.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="mainModel">The window's view model, whose drawing shown it inserts into.</param>
        /// <param name="model">The view model.</param>
        public static void ShowPalette(Window owner, MainViewModel mainModel, BlocksPaletteViewModel model) =>
            Open(owner, mainModel, model, w => w.Show());

        /// <summary>The palette of <see cref="ShowPalette"/>, with the showing of a new window left to <paramref name="show"/>.</summary>
        internal static BlocksPaletteWindow Open(
            Window owner,
            MainViewModel mainModel,
            BlocksPaletteViewModel model,
            Action<BlocksPaletteWindow> show
        )
        {
            if (_open != null)
            {
                _open.Adopt(model);
                // A docked palette's window is hidden, or was never shown: there is nothing to bring to the front.
                if (_open.IsVisible)
                {
                    _open.Activate();
                }

                return _open;
            }

            var window = new BlocksPaletteWindow(model) { Owner = owner };
            CadWindowPlacer.Remember(
                window,
                mainModel,
                s => s.BlocksPaletteWindow,
                (s, placement) => s.BlocksPaletteWindow = placement
            );
            window._main = mainModel;
            window.Watch(mainModel.Document);
            mainModel.PropertyChanged += window.OnMainChanged;
            window.Closed += (s, e) =>
            {
                mainModel.PropertyChanged -= window.OnMainChanged;
                window.Watch(null);
                _open = null;
            };
            _open = window;
            show(window);
            return window;
        }

        /// <summary>Closes the palette that is open, as BLOCKSPALETTECLOSE does; nothing where none is.</summary>
        public static void ClosePalette() => _open?.Close();

        /// <summary>Stops the pictures of the tiles not yet drawn.</summary>
        /// <param name="e">The event data.</param>
        protected override void OnClosed(EventArgs e)
        {
            Model.StopDrawing();
            base.OnClosed(e);
        }

        private void Adopt(BlocksPaletteViewModel model)
        {
            ForgetChanges();
            model.TakeOver(Model);
            Model.StopDrawing();
            Model = model;
            string tab = model.Tab;
            DataContext = model;
            ShowTab(tab);
        }

        // Checking a tab's button sets the model's tab; the first is checked as the window is made, so the one asked for is
        // checked after it.
        private void ShowTab(string tab)
        {
            CurrentTab.IsChecked = tab == "Current drawing";
            RecentTab.IsChecked = tab == "Recent";
            FavoritesTab.IsChecked = tab == "Favorites";
            OtherTab.IsChecked = tab == "Other drawing";
            Model.Tab = tab;
        }

        private void Watch(CadDocument document)
        {
            if (_document != null)
            {
                _document.Changed -= OnDocumentChanged;
            }

            _document = document;

            if (_document != null)
            {
                _document.Changed += OnDocumentChanged;
            }
        }

        private void OnMainChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(MainViewModel.Document) || ReferenceEquals(_document, _main.Document))
            {
                return;
            }

            if (_main.Document == null)
            {
                Close();
                return;
            }

            Watch(_main.Document);
            Adopt(_main.NewBlocksPalette());
        }

        // The tiles are listed again once the changes of a command or a script are done, not after each of them.
        private void OnDocumentChanged(object sender, CadDocumentChangedEventArgs e)
        {
            if (!ReferenceEquals(_document, _main.Document) || !BlocksPaletteViewModel.Touches(e))
            {
                return;
            }

            if (e.Records != null)
            {
                foreach (CadEditRecord record in e.Records)
                {
                    _redefined |= BlocksPaletteViewModel.Redraws(record);
                }
            }

            if (!_behind)
            {
                _behind = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Refresh));
            }
        }

        private void Refresh()
        {
            if (_behind && _document != null)
            {
                Model.Refresh(_redefined);
                ForgetChanges();
            }
        }

        private void ForgetChanges()
        {
            _behind = false;
            _redefined = false;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnTab(object sender, RoutedEventArgs e)
        {
            if (Model != null)
            {
                // The tab by its English, which the button keeps beside the words it shows.
                Model.Tab = (string)((RadioButton)sender).Tag;
            }
        }

        private void OnBrowse(object sender, RoutedEventArgs e)
        {
            // FILEDIA 0: INSERT asks the drawing on the command line and shows the palette with it.
            if (_main?.Session?.FileDialogsOn == false)
            {
                _main.BrowseForPalette();
                Owner?.Activate();
                CadPaletteFrame.Of(Root)?.ReturnKeyboard?.Invoke();
                return;
            }

            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = CadDrawingFile.OpenFilter,
                Title = CadUiLanguage.Show(CadTexts.Get("ui.blocks-palette.title.select-drawing-file")),
            };

            if (dialog.ShowDialog(Host) == true && !Model.OpenOther(dialog.FileName))
            {
                MessageBox.Show(
                    Host,
                    CadUiLanguage.Show(
                        CadTexts.Format("ui.blocks-palette.the-drawing-cannot-be-read", dialog.FileName)
                    ),
                    CadUiLanguage.Show(CadTexts.Get("ui.blocks-palette.blocks")),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning
                );
            }

            OtherTab.IsChecked = Model.IsOtherDrawing;
        }

        private void OnTile(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is BlockTileViewModel tile)
            {
                Take(tile);
            }
        }

        // A tile clicked, or Insert of its menu: a block is inserted; a folder or a drawing is shown.
        private void Take(BlockTileViewModel tile)
        {
            bool chosen = Model.Choose(tile);
            OtherTab.IsChecked = Model.Tab == "Other drawing";

            if (chosen)
            {
                _main?.InsertFromPalette(Model.Request);
                Model.RefreshRecent();

                // The command goes on at the drawing: the window's command line and the canvas take what is typed next.
                Owner?.Activate();
                CadPaletteFrame.Of(Root)?.ReturnKeyboard?.Invoke();
            }
        }

        private void OnStar(object sender, RoutedEventArgs e) =>
            Model.ToggleFavorite(((FrameworkElement)sender).DataContext as BlockTileViewModel);

        private void OnFolderStar(object sender, RoutedEventArgs e) => Model.ToggleFolderFavorite();

        private void OnFavoritesLink(object sender, RoutedEventArgs e) => Model.ShowFavorites();

        // S is the tile's star; Del takes a favorite off the Favorites tab. The menu key opens the menu by itself.
        private void OnTileKey(object sender, KeyEventArgs e)
        {
            if (!(((FrameworkElement)sender).DataContext is BlockTileViewModel tile))
            {
                return;
            }

            if (
                Keyboard.Modifiers == ModifierKeys.None
                && (e.Key == Key.S || (e.Key == Key.Delete && Model.IsFavorites && tile.IsFavorite))
            )
            {
                Model.ToggleFavorite(tile);
                e.Handled = true;
            }
        }

        private void OnTileMenu(object sender, ContextMenuEventArgs e)
        {
            var button = (Button)sender;

            if (button.DataContext is BlockTileViewModel tile)
            {
                Fill(button.ContextMenu, tile);
                e.Handled = button.ContextMenu.Items.Count == 0;
            }
        }

        /// <summary>Fills a tile's right-click menu for the tab shown.</summary>
        internal void Fill(ContextMenu menu, BlockTileViewModel tile)
        {
            menu.Items.Clear();

            void Add(string header, Action click, bool enabled = true)
            {
                var item = new MenuItem { Header = CadUiLanguage.Show(header), IsEnabled = enabled };
                item.Click += (s, e) => click();
                menu.Items.Add(item);
            }

            if (tile.Kind == BlockTileKind.Drawing)
            {
                Add(CadTexts.Get("ui.blocks-palette.open"), () => Take(tile));
                return;
            }

            Add(
                tile.Kind == BlockTileKind.Folder
                    ? CadTexts.Get("ui.blocks-palette.open")
                    : CadTexts.Get("ui.blocks-palette.insert"),
                () => Take(tile),
                !tile.IsMissing
            );

            if (Model.IsFavorites && tile.Kind == BlockTileKind.Block)
            {
                Add(
                    CadTexts.Get("ui.blocks-palette.redefine"),
                    () => _main?.RedefineFromFavorite(tile.Path, tile.Name),
                    Model.CanRedefine(tile)
                );
            }

            if (tile.HasStar)
            {
                Add(
                    tile.IsFavorite
                        ? CadTexts.Get("ui.blocks-palette.remove-from-favorites")
                        : CadTexts.Get("ui.blocks-palette.add-to-favorites"),
                    () => Model.ToggleFavorite(tile),
                    tile.CanStar
                );
            }
        }

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
