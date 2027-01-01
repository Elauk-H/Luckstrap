using System.Windows;

namespace Bloxstrap.UI.Elements.Dialogs
{
    public partial class UpdateDialog
    {
        public UpdateDialog(string current, string next, string? notes, bool hasChecksum)
        {
            InitializeComponent();
            Versions.Text = String.Format(Strings.Update_AvailableTitle, next);
            CurrentVerText.Text = current;
            NextVerText.Text = next;
            NotesText.Text = String.IsNullOrWhiteSpace(notes) ? Strings.Update_NoNotes : notes;
            CheckText.Text = hasChecksum ? Strings.Update_Checksum : Strings.Update_NoChecksum;
        }

        private void Accept_Click(object sender, RoutedEventArgs e) => DialogResult = true;

        private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                }
                catch (System.InvalidOperationException)
                {
                    // 鼠标松开时 DragMove 抛异常，忽略
                }
            }
        }
    }
}
