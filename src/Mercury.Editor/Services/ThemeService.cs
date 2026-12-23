using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Xml;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Mercury.Editor.Utils.Extensions;
using Mercury.Engine.Common;
using Microsoft.Extensions.Logging;

namespace Mercury.Editor.Services;

/// <summary>
/// Service responsible for parsing theme files on startup and
/// registering them to the app's ResourceDictionary as theme
/// variants.
/// </summary>
/// <remarks>
/// Automatically includes a XML schema on theme folder. This schema is not
/// used by the parser. Only there to help anyone that wants to extend the app.
/// </remarks>
public class ThemeService : BaseService<ThemeService> {

    private readonly SettingsService settingsService;
    private readonly ILogger<ThemeService> logger;
    private readonly List<ThemeVariant> variants = [];
    private readonly Dictionary<ThemeVariant, IResourceDictionary> resourceDictionaries = [];
    private const string ThemeResourcePrefix = "Mercury.Editor.Assets.Themes.";
    

    public ThemeService(SettingsService settings, ILogger<ThemeService> logger) {
        settingsService = settings;
        this.logger = logger;
    }
    
    /// <summary>
    /// Loads all available themes from the disk and adds them to the
    /// <see cref="ResourceDictionary.ThemeDictionaries"/> of the passed dictionary.
    /// </summary>
    /// <param name="dict">The <see cref="ResourceDictionary"/> that will receive the variants.</param>
    public void LoadThemes(IResourceDictionary dict) {
        PathObject dir = settingsService.ThemesDirectory;

        dir.Create();
        PathObject schemaFile = dir.File("schema.xsd");
        if (!schemaFile.Exists()) {
            Assembly asm = typeof(ThemeService).Assembly;
            string? name = asm.GetManifestResourceNames()
                .FirstOrDefault(x => x.StartsWith(ThemeResourcePrefix) && x.EndsWith(".xsd"));
            if (name is null) {
                Logger.LogError("Couldn't find any resource name for theme .xsd schema.");
            }
            else {
                using Stream schemaStream = typeof(ThemeService).Assembly.GetManifestResourceStream(name)!;
                using StreamReader sr = new(schemaStream);
                string schema = sr.ReadToEnd();
                File.WriteAllText(schemaFile.ToString(), schema);
            }
        }
        
        PopulateDefaultThemes();
        
        List<Theme> themes = [];
        foreach (PathObject file in dir) {
            if (!file.IsFile) {
                continue;
            }
            if (file.Extension != ".xml") {
                continue;
            }
            Theme? theme;
            try {
                theme = ReadTheme(file);
            }
            catch (XmlException ex) {
                logger.LogWarning("Could not parse theme. File: {File}; Error: {Error}", file, ex.Message);
                continue;
            }
            themes.Add(theme);
        }
        
        // all themes read. check for duplicate names
        IEnumerable<string> duplicates = themes.GroupBy(x => x.Name)
            .Where(x => x.Count() > 1)
            .Select(x => x.Key);
        if (duplicates.Any()) {
            logger.LogWarning("Found two or more themes with the same name.");
        }

        IEnumerable<Theme> deduplicated = themes.DistinctBy(x => x.Name);
        foreach (Theme theme in deduplicated) {
            ThemeVariant variant = theme.Name switch {
                "Light" or "light" => ThemeVariant.Light,
                "Dark" or "dark" => ThemeVariant.Dark,
                _ => new ThemeVariant(theme.Name, theme.Inherits == ThemeInheritance.Light ? ThemeVariant.Light : ThemeVariant.Dark)
            };
            variants.Add(variant);
            ResourceDictionary themeDictionary = CreateDictionary(theme);
            resourceDictionaries[variant] = themeDictionary;
            logger.LogInformation("Registered theme: {theme}", variant.Key);
            dict.ThemeDictionaries.Add(variant, themeDictionary);
        }
    }
    
    /// <summary>
    /// Returns a list with all registered theme variants.
    /// </summary>
    public IReadOnlyList<ThemeVariant> GetAvailableThemes() {
        return variants;
    }

    public void SetApplicationTheme(ThemeVariant theme) {
        if (Application.Current is not null) {
            logger.LogInformation("Setting RequestedThemeVariant: {Variant}", theme.Key);
            Application.Current.RequestedThemeVariant = theme;
        }
    }

    public ThemeVariant GetApplicationTheme() {
        return Application.Current!.RequestedThemeVariant!;
    }

    public IResourceDictionary? GetThemeDictionary(ThemeVariant theme) {
        if (resourceDictionaries.TryGetValue(theme, out IResourceDictionary? dict)) {
            return dict;
        }
        Logger.LogError("Couldn't get ResourceDictionary for theme {Key}", theme.Key);
        return null;
    }
    
    #region Private methods
    
    private Theme ReadTheme(PathObject file) {
        using FileStream fs = File.OpenRead(file);
        Theme theme = new();
        
        XmlReader reader = XmlReader.Create(fs, new XmlReaderSettings() {
            IgnoreComments = true,
            IgnoreWhitespace = true
        });
        
        reader.MoveToContent();
        if (reader.NodeType != XmlNodeType.Element || reader.Name != "Theme") {
            throw new XmlException("Root element must be <Theme>");
        }
        
        theme.Name = reader.GetAttribute("name") 
                     ?? throw new XmlException("Theme missing required attribute 'name'");
        
        string? inheritsAttr = reader.GetAttribute("inherits");
        if (inheritsAttr != null)
        {
            theme.Inherits = inheritsAttr switch
            {
                "Light" or "light" => ThemeInheritance.Light,
                "Dark" or "dark" => ThemeInheritance.Dark,
                _ => throw new XmlException($"Invalid inherits value '{inheritsAttr}'")
            };
        }
        else {
            throw new XmlException("Missing inherits value for theme.");
        }
        
        // Entra no elemento
        if (reader.IsEmptyElement) {
            return theme;
        }

        reader.Read(); // entra no conteúdo

        // Loop pelos filhos
        while (reader.ReadState == ReadState.Interactive) {
            if (reader is { NodeType: XmlNodeType.EndElement, Name: "Theme" }) {
                break;
            }

            if (reader is { NodeType: XmlNodeType.Element, Name: "Color" }) {
                var c = new Color {
                    Name  = reader.GetAttribute("name") 
                            ?? throw new XmlException("Color missing 'name' attribute"),
                    Value = reader.GetAttribute("value") 
                            ?? throw new XmlException("Color missing 'value' attribute")
                };

                theme.Colors.Add(c);
            }

            reader.Read();
        }

        return theme;
        
    }

    private ResourceDictionary CreateDictionary(Theme theme) {
        ResourceDictionary dict = new();
        foreach (Color colorElement in theme.Colors) {
            Avalonia.Media.Color color = ParseColor(colorElement.Value);
            
            // add brush
            dict.Add(colorElement.Name, new SolidColorBrush(color));
            
            // add color
            dict.Add(colorElement.Name + "Color", color);
        }

        return dict;
    }

    private Avalonia.Media.Color ParseColor(string str) {
        if (string.IsNullOrWhiteSpace(str) || str[0] != '#') {
            throw new Exception("Invalid color format");
        }

        // #RRGGBB
        if (str.Length == 7) {
            byte r = Convert.ToByte(str.Substring(1, 2), 16);
            byte g = Convert.ToByte(str.Substring(3, 2), 16);
            byte b = Convert.ToByte(str.Substring(5, 2), 16);

            return new Avalonia.Media.Color(255, r, g, b);
        }
        // #AARRGGBB
        if (str.Length == 9) {
            byte a = Convert.ToByte(str.Substring(1, 2), 16);
            byte r = Convert.ToByte(str.Substring(3, 2), 16);
            byte g = Convert.ToByte(str.Substring(5, 2), 16);
            byte b = Convert.ToByte(str.Substring(7, 2), 16);
            return new Avalonia.Media.Color(a, r, g, b);
        }
        logger.LogError("Could not parse input \"{input}\" as a color. Defaulting to magenta to identify errors", str);
        return new Avalonia.Media.Color(255, 255, 0, 255);
    }

    private void PopulateDefaultThemes() {
        // find embedded themes
        Assembly asm = typeof(ThemeService).Assembly;
        List<(string path, string name)> resources = asm.GetManifestResourceNames()
            .Where(x => x.StartsWith(ThemeResourcePrefix))
            .Select(x => (path: x, name: x[ThemeResourcePrefix.Length..]))
            .ToList();
        
        PathObject dir = settingsService.ThemesDirectory;

        foreach ((string path, string name) embedded in resources) {
            PathObject file = dir.File(embedded.name);
            PopulateTheme(embedded.path, file);
        }
        Logger.LogInformation("Overwritten {Count} embedded themes", resources.Count);
    }

    private void PopulateTheme(string resource, PathObject file) {

        using Stream? resourceStream = typeof(ThemeService).Assembly.GetManifestResourceStream(resource);
        if (resourceStream is null) {
            Logger.LogWarning("Could not find resource name for default theme '{Resource}'", resource);
            return;
        }

        using FileStream fs = File.OpenWrite(file);
        resourceStream.CopyTo(fs);
        fs.Truncate();
        
        // hmm, first strategy was to hash existing file and replace if its different
        // i think we can just always write it anyway *shrug*.
        // Also, we dont even need to check if it already exists, we can just always overwrite it.
        // massive simplification
    }
    
    #endregion
    
    
    private sealed class Theme
    {
        public string Name { get; set; } = "";
        public List<Color> Colors { get; } = [];
        public ThemeInheritance Inherits { get; set; } = ThemeInheritance.None;
    }

    private sealed class Color
    {
        public string Name { get; init; } = "";
        public string Value { get; init; } = "";
    }
    
    private enum ThemeInheritance
    {
        None,
        Light,
        Dark
    }
}