using KnobMixer.ViewModels;

namespace KnobMixer.Views;

public partial class ControlView : UserControl
{
    public ControlView() => InitializeComponent();
    private MainViewModel Model => (MainViewModel)DataContext;

    private void BeginDuckPreview(object sender, MouseButtonEventArgs e)
    {
        if (sender is Button button) { button.CaptureMouse(); Model.Controller.BeginDuck("preview"); e.Handled = true; }
    }
    private void EndDuckPreview(object sender, RoutedEventArgs e)
    {
        Model.Controller.EndDuck("preview");
        if (sender is Button { IsMouseCaptured: true } button) button.ReleaseMouseCapture();
    }
    private void DuckPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter && !e.IsRepeat) { Model.Controller.BeginDuck("preview"); e.Handled = true; }
    }
    private void DuckPreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter) { Model.Controller.EndDuck("preview"); e.Handled = true; }
    }
}
