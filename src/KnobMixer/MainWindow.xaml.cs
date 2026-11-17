using System.ComponentModel;
using Microsoft.Win32;
using KnobMixer.ViewModels;

namespace KnobMixer;

public partial class MainWindow : Window
{
    private readonly MainViewModel model;
    public bool AllowClose { get; set; }

    public MainWindow(MainViewModel model)
    {
        this.model = model;
        InitializeComponent();
        DataContext = model;
        model.SetupRequested += ShowSetup;
        model.ShortcutRequested += ShowShortcut;
        model.GroupNameRequested += AskGroupName;
        model.GroupRemovalRequested += ConfirmGroupRemoval;
        model.ApplicationFileRequested += AddApplication;
        Closing += OnClosing;
    }

    public void ShowSetup()
    {
        if (OwnedWindows.OfType<SetupWindow>().Any()) return;
        var setup = new SetupWindow(model) { Owner = this };
        setup.ShowDialog();
    }

    private void ShowShortcut(bool duck, ApplicationItem? app)
        => new ShortcutWindow(model, duck, app) { Owner = this }.ShowDialog();

    private string? AskGroupName()
    {
        var dialog = new Window { Title = "Создать группу", Width = 400, Height = 220, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = this };
        var input = new TextBox { Text = "Новая группа", Margin = new(0, 12, 0, 20), MaxLength = 60 };
        var button = new Button { Content = "Создать группу", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right };
        button.Click += (_, _) => { if (!string.IsNullOrWhiteSpace(input.Text)) dialog.DialogResult = true; };
        var panel = new StackPanel { Margin = new(24) };
        panel.Children.Add(new TextBlock { Text = "Название группы", FontWeight = FontWeights.SemiBold });
        panel.Children.Add(input); panel.Children.Add(button); dialog.Content = panel;
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        return dialog.ShowDialog() == true ? input.Text.Trim() : null;
    }

    private bool ConfirmGroupRemoval() => MessageBox.Show(this,
        $"Удалить группу «{model.GroupName}»? Приложения и их настройки Windows останутся на месте.",
        "Удалить группу", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    private void AddApplication()
    {
        var picker = new OpenFileDialog { Title = "Выберите приложение", Filter = "Приложения (*.exe)|*.exe", CheckFileExists = true };
        if (picker.ShowDialog(this) == true) model.AddApplication(picker.FileName);
    }

    private void Navigate(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string value } && int.TryParse(value, out var page)) model.Page = page;
    }

    private void BeginDuckPreview(object sender, MouseButtonEventArgs e)
    {
        if (sender is Button button) { button.CaptureMouse(); model.Controller.BeginDuck("preview"); e.Handled = true; }
    }
    private void EndDuckPreview(object sender, RoutedEventArgs e)
    {
        model.Controller.EndDuck("preview");
        if (sender is Button { IsMouseCaptured: true } button) button.ReleaseMouseCapture();
    }
    private void DuckPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter && !e.IsRepeat) { model.Controller.BeginDuck("preview"); e.Handled = true; }
    }
    private void DuckPreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter) { model.Controller.EndDuck("preview"); e.Handled = true; }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (AllowClose) return;
        e.Cancel = true; Hide();
    }
}
