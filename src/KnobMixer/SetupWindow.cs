using System.Windows.Data;
using System.Windows.Media;
using KnobMixer.ViewModels;

namespace KnobMixer;

public sealed class SetupWindow : Window
{
    private readonly MainViewModel model;
    private readonly Grid body;
    private readonly TextBlock stageLabel;
    private readonly Button next;
    private readonly Button back;
    private readonly bool previousEnabled;
    private readonly KnobLearningSession learning = new();
    private readonly Dictionary<int, TextBlock> indicators = [];
    private int stage;
    private bool complete;

    public SetupWindow(MainViewModel model)
    {
        this.model = model; previousEnabled = model.Enabled;
        SetResourceReference(StyleProperty, typeof(Window));
        Title = "Настроить крутилку · KnobMixer"; Width = 640; Height = 650;
        MinWidth = 560; MinHeight = 560; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var layout = new Grid { Margin = new(30) };
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new() { Height = new(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        stageLabel = new TextBlock { FontSize = 12, Margin = new(0, 0, 0, 20) };
        stageLabel.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); layout.Children.Add(stageLabel);
        body = new Grid(); Grid.SetRow(body, 1); layout.Children.Add(body);
        var footer = new DockPanel { Margin = new(0, 22, 0, 0) }; Grid.SetRow(footer, 2);
        next = new Button { Content = "Продолжить", MinWidth = 130, Style = (Style)FindResource("PrimaryButton") };
        next.Click += (_, _) => Advance(); DockPanel.SetDock(next, Dock.Right); footer.Children.Add(next);
        back = new Button { Content = "Назад", HorizontalAlignment = HorizontalAlignment.Left };
        back.Click += (_, _) => { if (stage > 0) { stage--; Render(); } }; footer.Children.Add(back);
        layout.Children.Add(footer); Content = layout;
        model.SetupInput += OnInput;
        Closed += (_, _) =>
        {
            model.SetupInput -= OnInput; model.Keyboard.Learning = false;
            model.Controller.RestoreAll();
            if (!complete) model.Enabled = previousEnabled;
        };
        Render();
    }

    private void Render()
    {
        body.Children.Clear(); indicators.Clear();
        stageLabel.Text = $"НАСТРОЙКА · ШАГ {stage + 1} ИЗ 3";
        next.Content = stage == 2 ? "Начать пользоваться" : "Продолжить";
        back.Visibility = stage == 0 ? Visibility.Hidden : Visibility.Visible;
        model.Keyboard.Learning = stage == 0;
        var panel = new StackPanel();
        var title = stage switch { 0 => "Познакомим крутилку с программой", 1 => "Выберите приложения", _ => "Проверьте управление" };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 25, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 14) });
        if (stage == 0)
        {
            panel.Children.Add(new TextBlock { Text = "По очереди: поверните вправо, затем влево, затем нажмите. Во время проверки общая громкость не меняется.", TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 26) });
            foreach (var (key, label) in new[] { (0xAF, "Поворот вправо · громче"), (0xAE, "Поворот влево · тише"), (0xAD, "Нажатие · выключить звук") })
            {
                var learned = learning.Recorded.ContainsKey(key == 0xAF ? KnobAction.Increase : key == 0xAE ? KnobAction.Decrease : KnobAction.Mute);
                var indicator = new TextBlock { Text = (learned ? "✓  " : "○  ") + label, FontSize = 17, Margin = new(16, 16, 0, 16) };
                indicators[key] = indicator; panel.Children.Add(indicator);
            }
            panel.Children.Add(new TextBlock { Text = "Также подходят обычные кнопки громкости. Если крутилки сейчас нет под рукой, можно продолжить без проверки.", TextWrapping = TextWrapping.Wrap, Margin = new(0, 24, 0, 0), Style = (Style)FindResource("SecondaryText") });
            next.Content = learning.IsComplete ? "Продолжить" : "Пропустить проверку";
        }
        else if (stage == 1)
        {
            panel.Children.Add(new TextBlock { Text = "Крутилка будет менять только их звук. Другие приложения и общая громкость останутся прежними.", TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 18) });
            var list = new ItemsControl { ItemsSource = model.Applications };
            var template = new DataTemplate(typeof(ApplicationItem));
            var check = new FrameworkElementFactory(typeof(CheckBox));
            check.SetBinding(CheckBox.ContentProperty, new Binding(nameof(ApplicationItem.Name)));
            check.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(ApplicationItem.IsSelected)) { Mode = BindingMode.TwoWay });
            check.SetValue(CheckBox.MarginProperty, new Thickness(10, 8, 10, 8));
            template.VisualTree = check; list.ItemTemplate = template;
            panel.Children.Add(new ScrollViewer { Content = list, MaxHeight = 260 });
            var add = new Button { Content = "+ Добавить приложение", HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 14, 0, 0), Command = model.AddApplicationCommand };
            panel.Children.Add(add);
            panel.Children.Add(new TextBlock { Text = "Если приложения нет в списке, включите в нём воспроизведение или добавьте его вручную.", Style = (Style)FindResource("SecondaryText"), Margin = new(0, 16, 0, 0) });
        }
        else
        {
            model.Enabled = true;
            panel.Children.Add(new TextBlock { Text = "Включите звук в выбранных приложениях. Попробуйте крутилку или кнопки ниже.", TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 22) });
            var selected = new TextBlock { Text = model.SelectionSummary, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 20) };
            panel.Children.Add(selected);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(new Button { Content = "− Тише", Command = model.DecreaseCommand, Margin = new(0, 0, 12, 0) });
            buttons.Children.Add(new Button { Content = "+ Громче", Command = model.IncreaseCommand }); panel.Children.Add(buttons);
            panel.Children.Add(new Button { Content = "Выключить / вернуть звук", Command = model.MuteCommand, Margin = new(0, 14, 0, 14) });
            var state = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(0, 10, 0, 18) };
            state.SetBinding(TextBlock.TextProperty, new Binding(nameof(MainViewModel.Status)) { Source = model }); panel.Children.Add(state);
            panel.Children.Add(new CheckBox { Content = "Запускать при входе в Windows" }.BindStartup(model));
        }
        body.Children.Add(new ScrollViewer { Content = panel });
    }

    private void OnInput(ControlInput input)
    {
        var expected = learning.ExpectedAction;
        if (input.Shortcut is not { } shortcut || !learning.TryRecord(shortcut)) return;
        var goal = expected == KnobAction.Increase ? 0xAF : expected == KnobAction.Decrease ? 0xAE : 0xAD;
        if (indicators.TryGetValue(goal, out var indicator))
        { indicator.Text = "✓  " + indicator.Text[3..]; indicator.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush"); }
        if (learning.IsComplete) next.Content = "Продолжить";
    }

    private void Advance()
    {
        if (stage == 0 && learning.Binding is { } binding) model.ConfigureKnob(binding);
        if (stage == 1 && !model.Settings.ActiveGroup.ExcludeSelected && model.Settings.ActiveGroup.Applications.Count == 0)
        {
            MessageBox.Show(this, "Отметьте хотя бы одно приложение для управления.", "Выберите приложение", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (stage < 2) { stage++; Render(); return; }
        complete = true; model.CompleteSetup(); Close();
    }
}

internal static class SetupBindings
{
    internal static CheckBox BindStartup(this CheckBox check, MainViewModel model)
    {
        check.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(MainViewModel.StartWithWindows)) { Source = model, Mode = BindingMode.TwoWay });
        return check;
    }
}
