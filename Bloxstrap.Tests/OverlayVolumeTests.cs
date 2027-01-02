using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloxstrap.UI.Elements.Dialogs;
using Xunit;

namespace Bloxstrap.Tests;

public class OverlayVolumeTests
{
    [Fact]
    public async Task PreviewFitsWidgetAndRestoresLastAudibleLevelPerInstance()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                using var first = new OverlayVolumeControl(0);
                using var second = new OverlayVolumeControl(0);
                static void Toggle(OverlayVolumeControl control) =>
                    control.MuteButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                var size = new Size(238, 60);
                first.Measure(size);
                first.Arrange(new Rect(size));
                Assert.True(first.Level.ActualWidth > 100);
                Assert.True(first.Level.IsEnabled && first.MuteButton.IsEnabled);
                Assert.Equal("OverlayVolume", AutomationProperties.GetAutomationId(first.Level));
                first.Level.Value = 37;
                Assert.Equal("37%", first.Percent.Text);
                var mute = AutomationProperties.GetName(first.MuteButton);
                Assert.False(string.IsNullOrWhiteSpace(mute));
                Toggle(first);
                Assert.Equal(0d, first.Level.Value);
                Assert.Equal("0%", first.Percent.Text);
                Assert.NotEqual(mute, AutomationProperties.GetName(first.MuteButton));

                second.Level.Value = 92;
                second.Level.Value = 0;
                Toggle(first);
                Toggle(second);
                Assert.Equal(37d, first.Level.Value);
                Assert.Equal("92%", second.Percent.Text);
                done.SetResult();
            }
            catch (Exception ex) { done.SetException(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }
}
