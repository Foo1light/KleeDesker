using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenDesker.Models;

namespace OpenDesker.Services;

/// <summary>
/// Loads, saves, exports, and imports OpenDesker configuration and layout snapshots.
/// Supports both portable mode (when OpenDesker.config.json or portable.txt sits next to the exe)
/// and standard per-user %LocalAppData%\OpenDesker\config.json storage.
/// </summary>
public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string ConfigPath { get; }

    public ConfigService(string? customConfigPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customConfigPath))
        {
            ConfigPath = customConfigPath;
            return;
        }

        string baseDir = AppContext.BaseDirectory;
        string kleePortable = Path.Combine(baseDir, "KleeDesker.config.json");
        string legacyPortable = Path.Combine(baseDir, "OpenDesker.config.json");
        string portableFlag = Path.Combine(baseDir, "portable.txt");

        if (File.Exists(kleePortable) || File.Exists(legacyPortable) || File.Exists(portableFlag))
        {
            if (!File.Exists(kleePortable) && File.Exists(legacyPortable))
            {
                try { File.Copy(legacyPortable, kleePortable, overwrite: false); } catch { }
            }
            ConfigPath = File.Exists(kleePortable) ? kleePortable : legacyPortable;
        }
        else
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string kleeConfig = Path.Combine(appData, "KleeDesker", "config.json");
            string legacyConfig = Path.Combine(appData, "OpenDesker", "config.json");
            if (!File.Exists(kleeConfig) && File.Exists(legacyConfig))
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(kleeConfig)!);
                    File.Copy(legacyConfig, kleeConfig, overwrite: false);
                }
                catch { }
            }
            ConfigPath = kleeConfig;
        }
    }

    public AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                string json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (cfg != null)
                {
                    if (cfg.Rules.Count == 0)
                        cfg.Rules = RuleEngine.CreateDefaultRules(cfg.Language);
                    if (cfg.TitleCentered && cfg.TitleAlignment == BoxTitleAlignment.Left)
                        cfg.TitleAlignment = BoxTitleAlignment.Center;
                    foreach (var f in cfg.Fences)
                    {
                        if (f.Type == FenceType.Normal)
                            f.SanitizeItems(checkDiskExistence: false);
                    }
                    return cfg;
                }
            }
        }
        catch
        {
            // Fall back to fresh default config if corrupted
        }

        return CreateDefaultConfig();
    }

    public void Save(AppConfig config)
    {
        string? dir = Path.GetDirectoryName(ConfigPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string json = JsonSerializer.Serialize(config, JsonOptions);
        string tmpPath = ConfigPath + ".tmp";
        File.WriteAllText(tmpPath, json);
        File.Move(tmpPath, ConfigPath, overwrite: true);
    }

    public void ExportSnapshot(string destinationPath, AppConfig config)
    {
        string json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(destinationPath, json);
    }

    public AppConfig? ImportSnapshot(string sourcePath)
    {
        string json = File.ReadAllText(sourcePath);
        var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
        if (cfg != null)
        {
            foreach (var f in cfg.Fences)
            {
                if (f.Type == FenceType.Normal)
                    f.SanitizeItems(checkDiskExistence: false);
            }
        }
        return cfg;
    }

    public static AppConfig Clone(AppConfig source)
    {
        string json = JsonSerializer.Serialize(source, JsonOptions);
        return JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? CreateDefaultConfig();
    }

    public static AppConfig CreateDefaultConfig()
    {
        var isZh = System.Globalization.CultureInfo.CurrentUICulture.Name
            .StartsWith("zh", StringComparison.OrdinalIgnoreCase);

        string lang = isZh ? "zh-CN" : "en-US";
        return new AppConfig
        {
            Language = lang,
            InboxFenceTitle = isZh ? "其他文件" : "Other",
            Rules = RuleEngine.CreateDefaultRules(lang)
        };
    }

    public static void ApplyThemePreset(AppConfig config, string preset)
    {
        config.ThemePreset = preset;
        switch (preset)
        {
            case "BorderlessZen":
            case "MinimalDark":
                config.ThemePreset = "BorderlessZen";
                config.DefaultBackgroundColor = "#121620";
                config.DefaultTitleBarColor = "#121620";
                config.TitleBarOpacity = 0.0;
                config.DefaultTextColor = "#FFFFFF";
                config.BorderColor = "#FFFFFF";
                config.BorderOpacity = 0.14;
                config.BorderThickness = 0.0;
                config.IdleBackgroundOpacity = 0.0;
                config.HoverBackgroundOpacity = 0.50;
                config.DefaultBackgroundOpacity = 0.50;
                config.CornerRadius = 14;
                config.EnableBlur = true;
                config.BorderlessWhenIdle = true;
                config.ShowHeaderSeparator = false;
                config.HideControlsUntilHover = true;
                config.UseTextShadow = true;
                break;

            case "ObsidianAcrylic":
            case "OceanBlue":
                config.ThemePreset = "ObsidianAcrylic";
                config.DefaultBackgroundColor = "#0F131C";
                config.DefaultTitleBarColor = "#1A2233";
                config.TitleBarOpacity = 0.42;
                config.DefaultTextColor = "#F1F5F9";
                config.BorderColor = "#FFFFFF";
                config.BorderOpacity = 0.18;
                config.BorderThickness = 1.0;
                config.IdleBackgroundOpacity = 0.46;
                config.HoverBackgroundOpacity = 0.72;
                config.DefaultBackgroundOpacity = 0.72;
                config.CornerRadius = 14;
                config.EnableBlur = true;
                config.BorderlessWhenIdle = false;
                config.ShowHeaderSeparator = true;
                config.HideControlsUntilHover = true;
                config.UseTextShadow = true;
                break;

            case "FrostedMist":
            case "LightGlass":
                config.ThemePreset = "FrostedMist";
                config.DefaultBackgroundColor = "#F1F5F9";
                config.DefaultTitleBarColor = "#FFFFFF";
                config.TitleBarOpacity = 0.28;
                config.DefaultTextColor = "#0F172A";
                config.BorderColor = "#0F172A";
                config.BorderOpacity = 0.18;
                config.BorderThickness = 1.0;
                config.IdleBackgroundOpacity = 0.44;
                config.HoverBackgroundOpacity = 0.74;
                config.DefaultBackgroundOpacity = 0.74;
                config.CornerRadius = 14;
                config.EnableBlur = true;
                config.BorderlessWhenIdle = false;
                config.ShowHeaderSeparator = false;
                config.HideControlsUntilHover = true;
                config.UseTextShadow = false;
                break;

            default: // SeamlessGlass (also handles DarkFrosted)
                config.ThemePreset = "SeamlessGlass";
                config.DefaultBackgroundColor = "#141822";
                config.DefaultTitleBarColor = "#141822";
                config.TitleBarOpacity = 0.0;
                config.DefaultTextColor = "#F8FAFC";
                config.BorderColor = "#FFFFFF";
                config.BorderOpacity = 0.22;
                config.BorderThickness = 1.0;
                config.IdleBackgroundOpacity = 0.24;
                config.HoverBackgroundOpacity = 0.56;
                config.DefaultBackgroundOpacity = 0.56;
                config.CornerRadius = 14;
                config.EnableBlur = true;
                config.BorderlessWhenIdle = false;
                config.ShowHeaderSeparator = false;
                config.HideControlsUntilHover = true;
                config.UseTextShadow = true;
                break;
        }
    }
}
