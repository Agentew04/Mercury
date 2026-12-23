using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using Mercury.Editor.Models;
using Mercury.Engine.Common;
using Microsoft.Extensions.Logging;

namespace Mercury.Editor.Services;

public class GrammarService : BaseService<GrammarService> {

    private readonly ProjectService projectService;
    private readonly Assembly assembly;
    private readonly ThemeService themeService;

    private const string GrammarResourcePrefix = "Mercury.Editor.Assets.Grammars.";

    public GrammarService(ProjectService projectService, ThemeService themeService) {
        this.projectService = projectService;
        this.themeService = themeService;
        assembly = Assembly.GetExecutingAssembly();
    }

    private readonly Dictionary<(Architecture,ThemeVariant), IHighlightingDefinition> cache = [];

    private IHighlightingDefinition? GetHighlight(Architecture architecture, ThemeVariant theme) {
        if (cache.TryGetValue((architecture, theme), out IHighlightingDefinition? highlight)) {
            return highlight;
        }
        
        // isn't loaded. load theme
        List<(string path, string name)> grammarsNames = assembly.GetManifestResourceNames()
            .Where(x => x.StartsWith(GrammarResourcePrefix) && x.EndsWith(".xshd"))
            .Select(x => (path: x, name: x[GrammarResourcePrefix.Length..]))
            .ToList();

        string archId = architecture.ToString().ToLowerInvariant();
        (string path, string name) candidate = grammarsNames.FirstOrDefault(x => x.name.Contains(archId));

        if (candidate == default) {
            Logger.LogError("No resource in manifest compatible with architecture {Arch} ({Id}).", architecture, archId);
            return null;
        }

        using Stream? s = assembly.GetManifestResourceStream(candidate.path);
        if(s is null) {
            return null;
        }

        IResourceDictionary dict = themeService.GetThemeDictionary(theme)!;
        XDocument doc = XDocument.Load(s);
        InjectColors(doc, dict);
        using XmlReader reader = doc.CreateReader();
        highlight = HighlightingLoader.Load(reader, HighlightingManager.Instance);
        cache[(architecture,theme)] = highlight;
        Logger.LogInformation("Loaded syntax highlight for architecture {Arch} and theme {Theme}", architecture, theme.Key);
        return highlight;
    }

    private void InjectColors(XDocument document, IResourceDictionary dict) {
        XElement syntaxDefinition = document.Root!;
        XNamespace ns = "http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008";

        foreach (XNode node in syntaxDefinition.DescendantNodes()) {
            if (node is not XElement elem) {
                continue;
            }
            if (elem.Name != ns + "Color") {
                continue;
            }
            XAttribute nameAttribute = elem.Attribute("name")!;
            Color color = (Color)dict[nameAttribute.Value + "Color"]!;
            elem.SetAttributeValue("value", color.ToString());
        }
    }
    
    public IHighlightingDefinition? GetCurrentAssemblyHighlighting() {
        ProjectFile? project = projectService.GetCurrentProject();
        if (project is null) {
            Logger.LogWarning("Could not find project loaded to get assembly highlighting");
            return null;
        }

        IHighlightingDefinition? highlight = GetHighlight(project.Architecture, themeService.GetApplicationTheme());
        return highlight;
    }
    
}