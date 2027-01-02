using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;

namespace Bloxstrap.UI.Elements.Dialogs;

public partial class OverlayWidgetWindow
{
    private bool _ending;
    private readonly Action _remove;
    internal OverlayWidgetWindow(string name, string key, Action remove)
    {
        InitializeComponent();
        _remove = remove;
        Heading.Text = name;
        Title = $"Luckstrap · {name}";
        Keep.Content = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? "常驻" : "Pin";
        AutomationProperties.SetAutomationId(Keep, "Keep" + key);
        AutomationProperties.SetAutomationId(Remove, "Remove" + key);
        AutomationProperties.SetName(Remove, Strings.Common_Close + " · " + name);
        Remove.ToolTip = Strings.Common_Close;
    }
    internal Rect Area { get; set; } = SystemParameters.WorkArea;
    internal void Place(Rect bounds, Point desired, Size size)
    {
        Area = bounds;
        Width = Math.Min(bounds.Width, size.Width);
        Height = Math.Min(bounds.Height, size.Height);
        var pt = GameOverlayWindow.Fit(bounds, desired.X, desired.Y, Width, Height);
        Left = pt.X;
        Top = pt.Y;
    }
    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        DragMove();
        Place(Area, new Point(Left, Top), new Size(Width, Height));
    }
    private void Remove_Click(object sender, RoutedEventArgs e) => _remove();
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_ending) { e.Cancel = true; _remove(); }
        base.OnClosing(e);
    }
    internal void EndSession()
    {
        _ending = true;
        Body.Content = null;
        Close();
    }
}
