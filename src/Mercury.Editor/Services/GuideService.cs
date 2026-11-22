using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.Swift;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Mercury.Editor.Extensions;
using Mercury.Editor.Localization;
using Mercury.Editor.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using Inline = Avalonia.Controls.Documents.Inline;
using MdInline = Markdig.Syntax.Inlines.Inline;

namespace Mercury.Editor.Services;

public sealed partial class GuideService : BaseService<GuideService>, IDisposable {

    private readonly SettingsService settingsService;
    private readonly ProjectService projectService;

    public GuideService(SettingsService settingsService, ProjectService projectService) {
        this.settingsService = settingsService;
        this.projectService = projectService;
        LocalizationManager.CultureChanged += LocalizeGuides;
    }

    public void Dispose() {
        LocalizationManager.CultureChanged -= LocalizeGuides;
        guideImages.ForEach(x => x.Dispose());
        guideImages.Clear();
    }
    
    private readonly List<string> guideNames = [];
    private readonly Dictionary<string, GuideChapter> chapterDictionary = [];
    private readonly Dictionary<(string name, CultureInfo culture), PathObject> pathDictionary = [];
    private readonly Dictionary<(string name, CultureInfo culture), GuideMetadata> localizedMetadata = [];
    private readonly List<Bitmap> guideImages = []; 
    
    /// <summary>
    /// Initializes the service reading guides and storing structures.
    /// </summary>
    public async Task InitializeAsync() {
        Stopwatch sw = new();
        sw.Start();
        ProjectFile? project = projectService.GetCurrentProject();
        if (project is null) {
            Logger.LogWarning("Couldn't load guides. No project loaded.");
            return;
        }

        // manifestos completos referente aos guias
        List<PathObject> guides = [];

        // agrega os guias comuns a todos
        IEnumerable<PathObject> common = Directory.EnumerateFiles(settingsService.GuideSettings.Common.ToString(), "*.md", 
            new EnumerationOptions {
                RecurseSubdirectories = false
            }).Select(x => x.ToFilePath());
        guides.AddRange(common);

        // agrega os guias da arquitetura atual
        GuideArchitecture? guideArch = settingsService.GuideSettings.Architectures.Find(x => x.Architecture == project.Architecture);
        if (guideArch is null) {
            Logger.LogWarning("Couldn't load guides. No match for architecture specific information found.");
            return;
        }
        IEnumerable<PathObject> archSpecifc = Directory.EnumerateFiles(guideArch.Path.ToString(), "*.md", 
            new EnumerationOptions {
                RecurseSubdirectories = false
            }).Select(x => x.ToFilePath());
        guides.AddRange(archSpecifc);

        // agrega os guias do sistema operacional atual
        GuideOs? guideOs = guideArch.Os.Find(x => x.Identifier == project.OperatingSystem.Identifier);
        if (guideOs is null) {
            Logger.LogWarning("Couldn't load guides. No match for operating system specific information found.");
            return;
        }
        IEnumerable<PathObject> osSpecific = Directory.EnumerateFiles(guideOs.Path.ToString(), "*.md",
            new EnumerationOptions {
                RecurseSubdirectories = false
            }).Select(x => x.ToFilePath());
        guides.AddRange(osSpecific);

        foreach (PathObject guide in guides) {
            // format filename.pt-BR   -> without .md already
            string fileName = guide.Filename; // without .md
            Regex cultureRemover = CultureRemoverRegex();
            // line below could be replaced with substring, ignore last 6 characters of string!
            string fileWithoutCulture = cultureRemover.Replace(fileName, "");
            bool repeated = guideNames.Contains(fileWithoutCulture);
            if (!repeated) {
                guideNames.Add(fileWithoutCulture);
            }

            var culture = new CultureInfo(cultureRemover.Match(fileName).Value.Replace(".", ""));
            pathDictionary.Add((fileWithoutCulture, culture), guide);

            if (repeated) {
                continue;
            }
            
            GuideChapter chapter = new() {
                GuideName = fileWithoutCulture,
            };
            chapterDictionary.Add(fileWithoutCulture, chapter);
        }
        
        await ReadMetadataAsync();
        
        // forca atualizacao dos titulos dos guias
        LocalizeGuides(LocalizationManager.CurrentCulture);
        sw.Stop();
        
        Logger.LogInformation("Guides initialized in {Elapsed}ms", sw.ElapsedMilliseconds);
    }

    [SuppressMessage("ReSharper", "InconsistentlySynchronizedField")]
    private void LocalizeGuides(CultureInfo cultureInfo) {
        foreach ((string name, GuideChapter chapter) in chapterDictionary) {
            GuideMetadata metadata = localizedMetadata[(name, cultureInfo)];
            chapter.LocalizedTitle = metadata.Title;
        }
    }

    private async Task ReadMetadataAsync() {
        MarkdownPipeline pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions()
            .UseYamlFrontMatter()
            .Build();
        IDeserializer deserializer = new StaticDeserializerBuilder(new YamlStaticContext())
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .Build();
        
        // using parallel foreach gave us ~50% increase in speed (200ms total guide to 120ms total)
        // metadata read now ~86ms 
        await Parallel.ForEachAsync(pathDictionary, async (kvp, ct) => {
            string name = kvp.Key.name;
            CultureInfo culture = kvp.Key.culture;
            PathObject path = kvp.Value;
            
            FileStream fs;
            try {
                fs = File.OpenRead(path.ToString());
            }
            catch (Exception ex) {
                Logger.LogError(ex, "Nao consegui ler manifesto '{Name}.{Culture}': {Path}. Erro: {Err}", name, culture.ToString(), path.ToString(), ex.Message);
                return;
            }
            
            using StreamReader sr = new(fs);
            
            MarkdownDocument markdownDocument = Markdown.Parse(await sr.ReadToEndAsync(), pipeline);
            
            YamlFrontMatterBlock? yamlBlock = markdownDocument.Descendants<YamlFrontMatterBlock>().FirstOrDefault();
            if (yamlBlock is null) {
                Logger.LogError("Nao achei Yaml Front Matter no markdown: {Name}/{Lang}", name, culture);
                return;
            }
            string yaml = yamlBlock.Lines.ToString();
            
            GuideMetadata metadata = deserializer.Deserialize<GuideMetadata>(yaml); // 1o deserialize eh lento, resto rapido. jit?

            lock (localizedMetadata) {
                localizedMetadata.Add(kvp.Key, metadata);
            }
            
            fs.Close();
        });
    }

    /// <summary>
    /// Returns a readonly list with all available guides
    /// </summary>
    public ReadOnlyCollection<GuideChapter> GetAvailableGuides() {
        return new ReadOnlyCollection<GuideChapter>(chapterDictionary
            .Select(x => x.Value)
            .ToList());
    }

    private string GetLocalizedGuideContent(string guideName) {
        CultureInfo culture = LocalizationManager.CurrentCulture;
        PathObject path = pathDictionary[(guideName, culture)];
        try {
            using FileStream fs = File.OpenRead(path.ToString());
            using StreamReader sr = new(fs);
            return sr.ReadToEnd();
        }
        catch (Exception ex) {
            Logger.LogError(ex, "Could not read guide file: {File}. Error: {Err}", path.ToString(), ex.Message);
            return "";
        }

    }

    /// <summary>
    /// Returns a list of controls to be put into a stack panel making a guide
    /// </summary>
    /// <param name="guide">The guide to be processed</param>
    /// <returns>An ordered list of controls</returns>
    public List<Control> BuildGuide(GuideChapter guide) {
        guideImages.ForEach(x => x.Dispose());
        guideImages.Clear();
        string guideContent = GetLocalizedGuideContent(guide.GuideName);
        MarkdownPipeline pipeline = new MarkdownPipelineBuilder()
            .UseAdvancedExtensions()
            .UseYamlFrontMatter()
            .Build();
        MarkdownDocument markdownDocument = Markdown.Parse(guideContent, pipeline);

        List<Control> controls = [];
        foreach (Block block in markdownDocument)
        {
            Control? ctrl = ParseBlock(block);
            if (ctrl is not null) {
                controls.Add(ctrl);
            }
        }

        return controls;
    }

    private Control? ParseBlock(Block block)
    {
        if (block is YamlFrontMatterBlock) {
            return null;
        }
        switch (block) {
            case ParagraphBlock paragraphBlock: {
                TextBlock textblock = new();
                textblock.Classes.Add("paragraph");
                
                if (paragraphBlock.Inline is null) {
                    Logger.LogWarning("Achei paragrafo sem inline");
                    break;
                }

                List<Inline> inlines = ParseInlines(paragraphBlock.Inline!);
                textblock.Inlines ??= new InlineCollection();
                foreach (Inline inline in inlines) {
                    textblock.Inlines.Add(inline);
                }
                return textblock;
            }
            case HeadingBlock headingBlock: {
                TextBlock header = new();
                int level = headingBlock.Level;
                if (level > 3) {
                    Logger.LogInformation("Nao sei processar titulo maior que 3. Defaultando p/ 3");
                    level = 3;
                }
                header.Classes.Add("headerh"+level);
                
                header.Inlines ??= new InlineCollection();
                header.Inlines.AddRange(ParseInlines(headingBlock.Inline!));
                return header;
            }
            case CodeBlock codeBlock: {
                Border border = new();
                border.Classes.Add("codeblock");
                SelectableTextBlock textblock = new() {
                    Text = codeBlock.Lines.ToString()
                };
                textblock.Classes.Add("mono");
                border.Child = textblock;
                return border;
            }
            case QuoteBlock quoteBlock: {
                TextBlock textblock = new();
                textblock.Classes.Add("quote");
                foreach (Block quoteContent in quoteBlock) {
                    if (quoteContent is not ParagraphBlock paragraph) {
                        Logger.LogWarning("Nao sei processar bloco dentro de quote: {Type}", quoteContent.GetType().FullName);
                        continue;
                    }
                    List<Inline> inlines = ParseInlines(paragraph.Inline!);
                    textblock.Inlines ??= new InlineCollection();
                    foreach (Inline inline in inlines) {
                        textblock.Inlines.Add(inline);
                    }
                }

                return textblock;
            }
            case LinkReferenceDefinitionGroup:
                // Ignora, nao nos interessa. Queremos avisos importantes apenas
                break;
            case Table table: {
                Grid grid = new();
                grid.Classes.Add("table");
                int columnCount = table.ColumnDefinitions.Count - 1;
                for (int i = 0; i < columnCount; i++)
                {
                    grid.ColumnDefinitions.Add(table.ColumnDefinitions[i].Width is 0 ? new ColumnDefinition(GridLength.Star) : new ColumnDefinition(table.ColumnDefinitions[i].Width, GridUnitType.Star));
                }

                for (int row = 0; row < table.Count; row++)
                {
                    TableRow tableRow = (TableRow)table[row];
                    grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

                    for (int col = 0; col < columnCount; col++)
                    {
                        TableCell cell = (TableCell)tableRow[col];
                        Border border = new();
                        border.Classes.Add("tablecell");
                        if (row == 0)
                        {
                            border.Classes.Add("tableheader");
                        }
                        grid.Children.Add(border);
                        Grid.SetRow(border, row);
                        Grid.SetColumn(border, col);
                        if (cell.Count > 1)
                        {
                            StackPanel stackPanel = new()
                            {
                                Orientation = Orientation.Vertical
                            };
                            border.Child = stackPanel;
                            foreach (Block child in cell)
                            {
                                Control? ctrl = ParseBlock(child);
                                if (ctrl is not null)
                                {
                                    stackPanel.Children.Add(ctrl);
                                }
                            }
                        }
                        else if(cell.Count == 1)
                        {
                            Control? ctrl = ParseBlock(cell[0]);
                            if (ctrl is not null)
                            {
                                border.Child = ctrl;
                            }
                        }
                    }
                }

                return grid;
            }
            default:
                Logger.LogWarning("Nao sei processar bloco do tipo: {Type}", block.GetType().FullName);
                break;
        }
        return null;
    }

    private List<Inline> ParseInlines(ContainerInline container) {
        List<Inline> result = [];
        foreach (MdInline inline in container) {
            switch (inline) {
                case LiteralInline literal: {
                    result.Add(new Run(literal.Content.ToString()));
                    break;
                }
                case EmphasisInline emphasis: {
                    int delimiter = emphasis.DelimiterCount;
                    Span span = new();
                    if (delimiter is 1 or 3) {
                        span.Classes.Add("italic");
                    }
                    if (delimiter is 2 or 3) {
                        span.Classes.Add("bold");
                    }
                    foreach (Inline subInline in ParseInlines(emphasis)) {
                        span.Inlines.Add(subInline);
                    }
                    result.Add(span);
                    break;   
                }
                case CodeInline code: {
                    InlineUIContainer inlineContainer = new();
                    inlineContainer.Classes.Add("code");
                    Border border = new();
                    inlineContainer.Child = border;
                    TextBlock textBlock = new();
                    textBlock.Classes.Add("mono");
                    textBlock.Text = code.Content;
                    border.Child = textBlock;
                    result.Add(inlineContainer);
                    break;
                }
                case LineBreakInline:
                    result.Add(new Run(" "));
                    // isso se refere a um \n no markdown
                    // nao fica bonito, entao ignoramos
                    break;
                case LinkInline link:
                    if (!link.IsImage || link.Url is null)
                    {
                        break;
                    }
                    InlineUIContainer uicontainer = new();
                    Image img = new();
                    img.Classes.Add("image");
                    // carrega bitmap
                    string url = link.Url;
                    if(url.StartsWith('/') || url.StartsWith('\\')) {
                        // remove leading slash
                        url = url[1..];
                    }
                    Bitmap bmp = new((settingsService.ResourcesDirectory + url.ToFilePath()).ToString());
                    guideImages.Add(bmp);
                    img.Source = bmp; 
                    uicontainer.Child = img;
                    result.Add(uicontainer);
                    break;
                default:
                    Logger.LogWarning("Nao sei processar Inline do tipo: {Type}", inline.GetType().FullName);
                    break;
            }
        }
        return result;
    }
    
    [GeneratedRegex(@"\.\w\w-\w\w")]
    private static partial Regex CultureRemoverRegex();

}
public class GuideMetadata {
    public string Title { get; set; } = "";
}

[YamlStaticContext]
[YamlSerializable(typeof(GuideMetadata))]
public partial class YamlStaticContext;

