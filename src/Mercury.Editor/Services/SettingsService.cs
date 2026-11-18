using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Tasks;
using Mercury.Editor.Converters;
using Mercury.Editor.Extensions;
using Mercury.Editor.Localization;
using Mercury.Editor.Models;

namespace Mercury.Editor.Services;

public sealed class SettingsService : BaseService<SettingsService>, IDisposable {
    
    /// <summary>
    /// The directory where the application stores its configuration files
    /// and is the default location for the compiler and stdlib.
    /// </summary>
    public PathObject AppDirectory { get; }
    public PathObject ResourcesDirectory { get; }
    public PathObject ThemesDirectory { get; }
    public PathObject ToolsDirectory {get;}
    
    /// <summary>
    /// The path to the config file. It is a file named 'config.json' that
    /// lives inside <see cref="AppDirectory"/>.
    /// </summary>
    public PathObject PreferencesPath { get; }
    public PathObject StdLibSettingsPath { get; }
    public PathObject GuideSettingsPath { get; }
    public PathObject TemplateSettingsPath { get; }

    /// <summary>
    /// The current user settings
    /// </summary>
    public UserPreferences Preferences { get; set; }

    /// <summary>
    /// The current settings and state of the standard library.
    /// </summary>
    public StandardLibrarySettings StdLibSettings { get; set; } = null!;

    /// <summary>
    /// The current settings for the guides installed.
    /// </summary>
    public GuideSettings GuideSettings { get; set; } = null!;

    /// <summary>
    /// The current information of stored project templates.
    /// </summary>
    public TemplateSettings TemplateSettings { get; set; } = null!;

    public SettingsLoadError LoadError = new();

    public SettingsService() {
        Preferences = null!;
        AppDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData).ToDirectoryPath()
            .Folder(".mercury");
        ResourcesDirectory = AppDirectory.Folder("resources");
        ThemesDirectory = AppDirectory.Folder("themes");
        ToolsDirectory = AppDirectory.Folder("tools");
        PreferencesPath = AppDirectory.File("config.json");
        StdLibSettingsPath = AppDirectory.File("stdlib.json");
        GuideSettingsPath = AppDirectory.File("guide.json");
        TemplateSettingsPath = AppDirectory.File("templates.json");
    }

    public async Task SaveSettings() {
        // parallel serialization
        await using Stream sPref = File.OpenWrite(PreferencesPath.ToString());
        Task prefTask = JsonSerializer.SerializeAsync(sPref, Preferences, SettingsSerializerContext.Default.UserPreferences);
        await using Stream sStd = File.OpenWrite(StdLibSettingsPath.ToString());
        Task stdTask = JsonSerializer.SerializeAsync(sStd, StdLibSettings, SettingsSerializerContext.Default.StandardLibrarySettings);
        await using Stream sGuide = File.OpenWrite(GuideSettingsPath.ToString());
        Task guideTask = JsonSerializer.SerializeAsync(sGuide, GuideSettings, SettingsSerializerContext.Default.GuideSettings);
        await using Stream sTemplate = File.OpenWrite(TemplateSettingsPath.ToString());
        Task templateTask = JsonSerializer.SerializeAsync(sTemplate, TemplateSettings, SettingsSerializerContext.Default.TemplateSettings);

        await Task.WhenAll(prefTask, stdTask, guideTask, templateTask);
        sPref.SetLength(sPref.Position);
        sStd.SetLength(sStd.Position);
        sGuide.SetLength(sGuide.Position);
        sTemplate.SetLength(sTemplate.Position);
    }

    public async Task LoadSettings() {
        LoadError.Reset();
        
        // parallel async loading
        Task<(UserPreferences, bool)> prefTask = Deserialize(PreferencesPath.ToString(), SettingsSerializerContext.Default.UserPreferences,
            GetDefaultPreferences);
        Task<(StandardLibrarySettings, bool)> stdlibTask = Deserialize(StdLibSettingsPath.ToString(),
            SettingsSerializerContext.Default.StandardLibrarySettings, () => new StandardLibrarySettings());
        Task<(GuideSettings, bool)> guideTask = Deserialize(GuideSettingsPath.ToString(), SettingsSerializerContext.Default.GuideSettings,
            () => new GuideSettings());
        Task<(TemplateSettings, bool)> templateTask = Deserialize(TemplateSettingsPath.ToString(),
            SettingsSerializerContext.Default.TemplateSettings, () => new TemplateSettings());

        await Task.WhenAll(prefTask, stdlibTask, guideTask, templateTask);
        (Preferences, LoadError.Preferences) = prefTask.Result;
        (StdLibSettings, LoadError.StdLib)  = stdlibTask.Result;
        (GuideSettings, LoadError.Guide) = guideTask.Result;
        (TemplateSettings, LoadError.Templates)  = templateTask.Result;

        if(UpdatePreferences(Preferences)) {
            await SaveSettings();
        }

        return;

        async Task<(T,bool)> Deserialize<T>(string path, JsonTypeInfo<T> info, Func<T> factory) {
            if (!File.Exists(path)) return (factory(),true);
            await using Stream stream = File.OpenRead(path);
            try {
                T? obj = await JsonSerializer.DeserializeAsync(stream, info);
                return obj is null ? (factory(), true) : (obj, false);
            }
            catch (JsonException) {
                return (factory(), true);
            }
        }
    }

    /// <summary>
    /// Returns the default settings and preferences for a fresh installation.
    /// </summary>
    public UserPreferences GetDefaultPreferences() {
        bool userCultureFound = LocalizationManager.AvailableCultures.Any(x => x.Equals(CultureInfo.CurrentUICulture));
        return new UserPreferences {
            Language = userCultureFound ? CultureInfo.CurrentUICulture : new CultureInfo("en-US"),
            OnlineCheckFrequency = TimeSpan.FromHours(24),
            LastOnlineCheck = DateTime.MinValue,
            Theme = "Dark"
        };
    }

    private bool UpdatePreferences(UserPreferences preferences) {
        if(preferences.ConfigVersion == UserPreferences.LatestConfigVersion) {
            return false;
        }
        // TODO: talvez mudar isso para manipular JSON diretamente?
        // ir adicionando novos updates aqui abaixo
        return true;
    }
    
    public void Dispose() {
        // ATENCAO: nao dah pra usar async aqui por algum motivo obscuro.
        // faz escrita blocking
        File.WriteAllText(PreferencesPath.ToString(), JsonSerializer.Serialize(Preferences, SettingsSerializerContext.Default.UserPreferences));
    }

    public class SettingsLoadError {
        public bool Preferences { get; set; }
        public bool StdLib { get; set; }
        public bool Guide { get; set; }
        public bool Templates { get; set; }

        public void Reset() {
            Preferences = false;
            StdLib = false;
            Guide = false;
            Templates = false;
        }

        public bool Any() {
            return Preferences || StdLib || Guide || Templates;
        }
    }
}

[JsonSerializable(typeof(UserPreferences))]
[JsonSerializable(typeof(StandardLibrarySettings))]
[JsonSerializable(typeof(GuideSettings))]
[JsonSerializable(typeof(TemplateSettings))]
[JsonSourceGenerationOptions(WriteIndented = true, Converters = [typeof(CultureJsonConverter)])]
internal partial class SettingsSerializerContext : JsonSerializerContext;
