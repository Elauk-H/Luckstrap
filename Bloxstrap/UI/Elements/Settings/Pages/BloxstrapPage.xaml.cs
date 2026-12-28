using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Bloxstrap.UI.ViewModels.Settings;
using Bloxstrap.Utility;
using System.Windows;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    /// <summary>
    /// Interaction logic for BloxstrapPage.xaml
    /// </summary>
    public partial class BloxstrapPage
    {
        public BloxstrapPage()
        {
            DataContext = new BloxstrapViewModel();
            InitializeComponent();
        }

        private void ImportFromLegacyButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                LegacyImportPrompt.PromptImport(askConfirm: true, markOnClose: true);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("BloxstrapPage::ImportFromLegacy", ex);
                Frontend.ShowMessageBox(ex.Message, MessageBoxImage.Error);
            }
        }
    }
}
