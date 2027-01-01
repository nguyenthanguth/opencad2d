using System;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    public sealed partial class MainViewModel
    {
        private ICommand _aboutCommand;

        /// <summary>Gets or sets how the window shows About OpenCAD2D; null where no window does, when ABOUT says so.</summary>
        public Action<AboutViewModel> ShowAbout { get; set; }

        /// <summary>Gets the command of About OpenCAD2D in the Help menu: ABOUT, which needs no drawing open.</summary>
        public ICommand AboutCommand => _aboutCommand ?? (_aboutCommand = new DelegateCommand(_ => OpenAbout()));

        private void OpenAbout()
        {
            if (ShowAbout == null)
            {
                Say(CadTexts.Get("ui.main.about-is-shown-by-the-window"));
                return;
            }

            ShowAbout(new AboutViewModel(WriteClipboardText) { Tell = Say });
        }

        private void OnAboutRequested(CadUiRequestEventArgs e)
        {
            if (ShowAbout != null)
            {
                OpenAbout();
                e.Handled = true;
            }
        }
    }
}
