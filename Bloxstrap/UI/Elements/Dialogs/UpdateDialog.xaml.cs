using System.Windows;

namespace Bloxstrap.UI.Elements.Dialogs
{
    public partial class UpdateDialog
    {
        public UpdateDialog(string current, string next, string? notes, bool hasChecksum)
        {
            InitializeComponent();
            Versions.Text = $"{current}  \u2192  {next}";
            NotesText.Text = String.IsNullOrWhiteSpace(notes) ? Strings.Update_NoNotes : notes;
            CheckText.Text = hasChecksum ? Strings.Update_Checksum : Strings.Update_NoChecksum;
        }

        private void Accept_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
