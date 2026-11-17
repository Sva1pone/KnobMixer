using KnobMixer.Services;
using KnobMixer.ViewModels;

namespace KnobMixer;

public sealed class ShortcutWindow : Window
{
    private readonly MainViewModel model;
    private readonly ApplicationItem? app;
    private readonly ComboBox action;
    private readonly TextBlock captured;
    private readonly TextBlock error;
    private Shortcut shortcut = new();

    public ShortcutWindow(MainViewModel model, bool duck, ApplicationItem? app)
    {
        this.model = model; this.app = app;
        Title = app?.Name ?? model.GroupName; Width = 510; Height = 405;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new(28) };
        panel.Children.Add(new TextBlock { Text = "Горячая клавиша", FontSize = 23, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = app?.Name ?? model.GroupName, Margin = new(0, 6, 0, 20) });
        action = new ComboBox { SelectedIndex = duck ? 1 : 0, IsEnabled = app is not null };
        action.Items.Add("Выключить / вернуть звук"); action.Items.Add("Приглушить при удержании");
        shortcut = app is null ? duck ? model.Settings.ActiveGroup.DuckShortcut : model.Settings.ActiveGroup.MuteShortcut
            : model.Settings.ApplicationShortcuts.FirstOrDefault(s => s.ApplicationKey == app.Key
                && s.Action == (duck ? ShortcutAction.HoldToDuck : ShortcutAction.ToggleMute))?.Shortcut ?? new();
        panel.Children.Add(action);
        captured = new TextBlock { Text = shortcut.IsAssigned ? ShortcutText.Format(shortcut) : "Нажмите «Записать» и нужное сочетание", Margin = new(0, 20, 0, 12), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(captured);
        var record = new Button { Content = "Записать сочетание", HorizontalAlignment = HorizontalAlignment.Left };
        record.Click += (_, _) => { model.Keyboard.CapturingShortcut = true; captured.Text = "Ожидаю сочетание… Esc — отменить запись"; };
        panel.Children.Add(record);
        error = new TextBlock { Margin = new(0, 12, 0, 12), TextWrapping = TextWrapping.Wrap, MinHeight = 35 };
        panel.Children.Add(error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var clear = new Button { Content = "Убрать назначение", Margin = new(0, 0, 12, 0) };
        clear.Click += (_, _) => { shortcut = new(); Save(); };
        var save = new Button { Content = "Сохранить", Style = (Style)FindResource("PrimaryButton") };
        save.Click += (_, _) => Save();
        buttons.Children.Add(clear); buttons.Children.Add(save); panel.Children.Add(buttons);
        Content = panel;
        model.ShortcutCaptured += OnCaptured;
        Closed += (_, _) => { model.Keyboard.CapturingShortcut = false; model.ShortcutCaptured -= OnCaptured; };
    }

    private void OnCaptured(Shortcut value)
    {
        model.Keyboard.CapturingShortcut = false;
        if (value.VirtualKey == 0x1B) { captured.Text = "Запись отменена"; return; }
        shortcut = value; captured.Text = ShortcutText.Format(value);
        error.Text = value.IsSafe ? "" : "Добавьте Ctrl, Alt или Win, чтобы сочетание не мешало печатать.";
    }

    private void Save()
    {
        var problem = model.AssignShortcut(shortcut, action.SelectedIndex == 1, app);
        if (problem is not null) { error.Text = problem; return; }
        DialogResult = true;
    }
}
