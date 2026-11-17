using System.Text.Json;
using System.Text.Json.Serialization;
using KnobMixer.Core;
using Microsoft.Win32;

namespace KnobMixer.Windows;

public sealed class SettingsStore
{
    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
    public string DirectoryPath { get; }
    public string FilePath => Path.Combine(DirectoryPath, "settings.json");
    public string? LoadWarning { get; private set; }

    public SettingsStore(string? directory = null)
    {
        DirectoryPath = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KnobMixer");
    }

    public MixerSettings Load()
    {
        if (!File.Exists(FilePath)) return new();
        try
        {
            var loaded = JsonSerializer.Deserialize<MixerSettings>(File.ReadAllText(FilePath), JsonOptions)
                ?? throw new JsonException("Empty settings");
            if (loaded.SchemaVersion > 1) throw new JsonException("Unsupported settings version");
            return loaded.Normalize();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            LoadWarning = "Настройки не удалось прочитать. Сохранена резервная копия; настройте управление заново.";
            try { File.Copy(FilePath, FilePath + ".invalid-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true); }
            catch (Exception backupError) when (backupError is IOException or UnauthorizedAccessException) { }
            return new();
        }
    }

    public void Save(MixerSettings settings)
    {
        Directory.CreateDirectory(DirectoryPath);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings.Normalize(), JsonOptions));
        File.Move(temporary, FilePath, true);
    }

    public static void SetStartup(bool enabled, string executable)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (enabled) key.SetValue("KnobMixer", $"\"{executable}\" --background");
        else key.DeleteValue("KnobMixer", false);
    }
}
