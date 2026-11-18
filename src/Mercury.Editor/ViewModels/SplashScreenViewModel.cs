using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using Mercury.Editor.Extensions;
using Mercury.Editor.Localization;
using Mercury.Editor.Models;
using Mercury.Editor.Services;
using Mercury.Editor.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsBox.Avalonia;
using MsBox.Avalonia.Base;
using MsBox.Avalonia.Dto;
using MsBox.Avalonia.Enums;
using static Mercury.Editor.App;
using Version = System.Version;

namespace Mercury.Editor.ViewModels;

public sealed partial class SplashScreenViewModel : BaseViewModel<SplashScreenViewModel, SplashScreen>, IDisposable {

    private const string CompilerGithubUrl = "https://github.com/Agentew04/Mercury/raw/refs/heads/clang-bin/";
    private const string ResourcesStructureUrl =
        "https://github.com/Agentew04/Mercury/raw/refs/heads/stdlib/structure.json";
    private const string ResourcesDownloadUrl = "https://api.github.com/repos/Agentew04/Mercury/zipball/stdlib";
    
    private readonly SettingsService settings;
    private readonly HttpClient http;
    private readonly UpdaterService updater;
    private readonly ThemeService theme;

    [ObservableProperty]
    private string statusText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VersionText))]
    private Version? version;
    public string VersionText => $"{Version?.Major ?? 0}.{Version?.Minor ?? 0}";

    private TaskCompletionSource? downloadResourcesTask;

    public SplashScreenViewModel(SettingsService settings, HttpClient http, UpdaterService updater, ThemeService theme) {
        this.settings = settings;
        this.http = http;
        this.updater = updater;
        this.theme = theme;
    }
    
    public async Task InitializeAsync() {
        Stopwatch sw = new();
        Version = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0,0);
        LocalizationManager.CultureChanged += Localize;
        // sw.Start();
        GuessCulture();
        // sw.Stop();
        // Logger.LogDebug("guessculture: {e}", sw.ElapsedMilliseconds);
        

        Directory.CreateDirectory(settings.AppDirectory.ToString());
        
        // sw.Restart();
        await settings.LoadSettings();
        // sw.Stop();
        // Logger.LogDebug("loadsettings: {e}", sw.ElapsedMilliseconds);
        
        // sw.Restart();
        if(settings.LoadError.Any()) {
            // save defaulted configs
            await settings.SaveSettings();
        }
        // sw.Stop();
        // Logger.LogDebug("create defaults: {e}", sw.ElapsedMilliseconds);
        
        // read stored configuration
        LocalizationManager.CurrentCulture = settings.Preferences.Language;
        
        // baixar compilador
        StatusText = SplashScreenResources.InitializingTextValue;

        bool doOnlineCheck = DateTime.Now - settings.Preferences.LastOnlineCheck > settings.Preferences.OnlineCheckFrequency;
        if (doOnlineCheck) {
            settings.Preferences.LastOnlineCheck = DateTime.Now;
            // sw.Restart();
            await settings.SaveSettings();
            // sw.Stop();
            // Logger.LogDebug("save last online check: {e}", sw.ElapsedMilliseconds);
        }
        

        // sw.Restart();
        UpdateInstaller(); // removes old installer on post update
        // sw.Stop();
        // Logger.LogDebug("update installer: {e}", sw.ElapsedMilliseconds);
        if (doOnlineCheck) {
            // sw.Restart();
            await UpdateSoftware();
            // sw.Stop();
            // Logger.LogDebug("update software: {e}", sw.ElapsedMilliseconds);
        }
        
        // sw.Restart();
        List<Task> tasks = [
            DownloadCompiler(),
            DownloadGuides(doOnlineCheck),
            DownloadStdlib(doOnlineCheck),
            DownloadTemplates(doOnlineCheck)
        ];
        

        await Task.WhenAll(tasks);
        // sw.Stop();
        // Logger.LogDebug("tasks: {e}", sw.ElapsedMilliseconds);
        
        // sw.Restart();
        await settings.SaveSettings();
        // sw.Stop();
        // Logger.LogDebug("save settings: {e}", sw.ElapsedMilliseconds);
        
        StatusText = SplashScreenResources.DoneValue;
        
        // sw.Restart();
        SetUserTheme();
        // sw.Stop();
        // Logger.LogDebug("set user theme: {e}", sw.ElapsedMilliseconds);
    }

    private void SetUserTheme() {
        string name = settings.Preferences.Theme;
        IReadOnlyList<ThemeVariant> variants = theme.GetAvailableThemes();
        ThemeVariant selectedTheme = variants.FirstOrDefault(x => (string)x.Key == name) ?? ThemeVariant.Dark;
        
        theme.SetApplicationTheme(selectedTheme);
    }

    private void Localize(CultureInfo cultureInfo) {
        OnPropertyChanged(nameof(VersionText));
    }

    public void Dispose() {
        LocalizationManager.CultureChanged -= Localize;
    }

    private async Task DownloadTools(bool getAssembler, bool getLinker, bool getScript) {
        // get structure of remote repo
        StatusText = SplashScreenResources.PlatformCheckValue;
        string repoStructureJson = await http.GetStringAsync(CompilerGithubUrl + "structure.json");
        using JsonDocument repoStructure = JsonDocument.Parse(repoStructureJson);
        string os = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "mac" : "linux";
        string arch = Environment.Is64BitOperatingSystem ? "x64" : "x86";

        // get compiler and linker path in remote repo
        JsonElement info;
        try {
            info = repoStructure.RootElement
                .GetProperty(os)
                .GetProperty(arch);
        }
        catch (KeyNotFoundException) {
            // erro, plataforma nao suportada
            // eh disparado em linux 32bits, macos, arm etc
            IMsBox<ButtonResult>? msgBox = MessageBoxManager.GetMessageBoxStandard(new MessageBoxStandardParams() {
                ShowInCenter = true,
                CanResize = false,
                ContentMessage = $"Platform currently not supported: ({os}/{arch})",
                ContentHeader = "Not Supported",
                ButtonDefinitions = ButtonEnum.Ok,
                ContentTitle = "Not Supported",
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Topmost = true,
                EnterDefaultButton = ClickEnum.Ok,
                EscDefaultButton = ClickEnum.Ok
            });
            SplashScreen? view = GetView();
            if (view is not null) {
                await msgBox.ShowWindowDialogAsync(view);
            }
            return;
        }

        bool available = info.GetProperty("available").GetBoolean();
        if (!available) {
            // plataforma nao disponivel ainda
            // disparar message box
            IMsBox<ButtonResult>? msgBox = MessageBoxManager.GetMessageBoxStandard(new MessageBoxStandardParams() {
                ShowInCenter = true,
                CanResize = false,
                ContentMessage = $"Platform currently not supported: ({os}/{arch})",
                ContentHeader = "Not Supported",
                ButtonDefinitions = ButtonEnum.Ok,
                ContentTitle = "Not Supported",
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Topmost = true,
                EnterDefaultButton = ClickEnum.Ok,
                EscDefaultButton = ClickEnum.Ok
            });
            SplashScreen? view = GetView();
            if (view is not null) {
                await msgBox.ShowWindowDialogAsync(view);
            }
            return;
        }

        // download
        string? assemblerPath = info.GetProperty("mc").GetString();
        string? linkerPath = info.GetProperty("lld").GetString();
        string? scriptPath = info.GetProperty("linkerscript").GetString();

        if (assemblerPath is null || linkerPath is null || scriptPath is null) {
            // eh o fim. :(
            // nao tem caminho
            // disparar message box
            Logger.LogError("The remote tools json doesn't have the 'mc', 'lld' or 'linkerscript' property! Can't download resources!");
            return;
        }

        if (assemblerPath.StartsWith('/')) {
            assemblerPath = assemblerPath[1..];
        }

        if (linkerPath.StartsWith('/')) {
            linkerPath = linkerPath[1..];
        }

        if (scriptPath.StartsWith('/')) {
            scriptPath = scriptPath[1..];
        }

        assemblerPath = CompilerGithubUrl + assemblerPath;
        linkerPath = CompilerGithubUrl + linkerPath;
        scriptPath = CompilerGithubUrl + scriptPath;

        if (!settings.ToolsDirectory.Exists()) {
            settings.ToolsDirectory.Create();
        }

        Task assemblerTask = Task.Run(async () => {
            if (!getAssembler) {
                return;
            }
            
            StatusText = SplashScreenResources.DownloadingResourcesTextValue;

            using MemoryStream zipStream = new();
            using HttpRequestMessage requestMessage = new(HttpMethod.Get, assemblerPath);
            using HttpResponseMessage response =
                await http.SendAsync(requestMessage);
            if (!response.IsSuccessStatusCode)
            {
                Logger.LogError("Failed to download assembler. Error code: {err} ({reason})", response.StatusCode,
                    response.ReasonPhrase);
                return;
            }
            
            Logger.LogInformation("Downloading assembler from {compilerPath}", assemblerPath);
            Logger.LogInformation("Assembler download size: {size}", response.Content.Headers.ContentLength);
            await using Stream contentStream = await response.Content.ReadAsStreamAsync();
            await contentStream.CopyToAsync(zipStream);
            Logger.LogInformation("Download complete");
            

            zipStream.Seek(0, SeekOrigin.Begin);
            using ZipArchive archive = new(zipStream, ZipArchiveMode.Read);
            ZipArchiveEntry? entry = archive.GetEntry(UserPreferences.AssemblerFileName);
            if (entry is null) {
                Logger.LogError("Entry {Entry} not present on assembler zip file", UserPreferences.AssemblerFileName);
                return;
            }

            await using Stream entryStream = entry.Open();
            string filepath = settings.ToolsDirectory.File(UserPreferences.AssemblerFileName).ToString();
            await using var fs = new FileStream(filepath, FileMode.OpenOrCreate);
            await entryStream.CopyToAsync(fs);
            if (OperatingSystem.IsLinux()) {
                Logger.LogInformation("Execute permission set for file {File}", filepath);
                File.SetUnixFileMode(filepath, UnixFileMode.UserExecute);
            }
        });
        Task linkerTask = Task.Run(async () => {
            if (!getLinker) {
                return;
            }
            StatusText = SplashScreenResources.DownloadingResourcesTextValue;
            
            using MemoryStream zipStream = new();
            using HttpRequestMessage requestMessage = new(HttpMethod.Get, linkerPath);
            using HttpResponseMessage response =
                await http.SendAsync(requestMessage);
            if (!response.IsSuccessStatusCode)
            {
                Logger.LogError("Failed to download linker. Error code: {err} ({reason})", response.StatusCode,
                    response.ReasonPhrase);
                return;
            }
            
            Logger.LogInformation("Downloading linker from {linkerPath}. Size: {size}", linkerPath, response.Content.Headers.ContentLength);
            await using Stream contentStream = await response.Content.ReadAsStreamAsync();
            await contentStream.CopyToAsync(zipStream);
            Logger.LogInformation("Linker download completed, extracting...");

            zipStream.Seek(0, SeekOrigin.Begin);
            await using ZipArchive archive = new(zipStream, ZipArchiveMode.Read);
            await archive.ExtractToDirectoryAsync(settings.ToolsDirectory.ToString());
            string filepath = settings.ToolsDirectory.File(UserPreferences.LinkerFileName).ToString();
            if (OperatingSystem.IsLinux()) {
                Logger.LogInformation("Execute permission set for file {File}", filepath);
                File.SetUnixFileMode(filepath, UnixFileMode.UserExecute);
            }
        });
        Task scriptTask = Task.Run(async () => {
            if (!getScript) {
                return;
            }
            StatusText = SplashScreenResources.DownloadingResourcesTextValue;
            using HttpRequestMessage request = new(HttpMethod.Get, scriptPath);
            using HttpResponseMessage response =
                await http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                Logger.LogError("Failed to download script. Error code: {err}", response.StatusCode);
                return;
            }
                
            Logger.LogInformation("Downloading linker script from {scriptPath}", scriptPath);
            await using Stream download = await response.Content.ReadAsStreamAsync();
            await using var fs = new FileStream(settings.ToolsDirectory.File("linker.ld").ToString(),
                FileMode.OpenOrCreate);
            await download.CopyToAsync(fs);
            Logger.LogInformation("Linker script downloaded successfully");
        });  

        await Task.WhenAll(assemblerTask, linkerTask, scriptTask);
        StatusText = SplashScreenResources.DoneDownloadingValue;
    }

    private Task DownloadCompiler() {
        bool hasAssembler = settings.ToolsDirectory.File(UserPreferences.AssemblerFileName).Exists();
        bool hasLinker = settings.ToolsDirectory.File(UserPreferences.LinkerFileName).Exists();
        bool hasLinkerScript = settings.ToolsDirectory.File("linker.ld").Exists();

        if (hasAssembler && hasLinker && hasLinkerScript) {
            return Task.CompletedTask;
        }

        return DownloadTools(!hasAssembler, !hasLinker, !hasLinkerScript);
    }
    
    private async Task DownloadGuides(bool doOnlineCheck) {
        if (settings.GuideSettings.Version != 0 && !doOnlineCheck) {
            return;
        }

        string json = await http.GetStringAsync(ResourcesStructureUrl);
        using JsonDocument structureDoc = JsonDocument.Parse(json);
        JsonElement guideProperty = structureDoc.RootElement.GetProperty("guides");
        int remoteVersion = guideProperty.GetProperty("version").GetInt32();
        if (remoteVersion <= settings.GuideSettings.Version) {
            // ja esta atualizado
            return;
        }

        GuideSettings? guideSettings = guideProperty.Deserialize<GuideSettings>(SettingsSerializerContext.Default.GuideSettings);
        if (guideSettings is null) {
            Logger.LogError("Detected newer version for guides but couldn't parse structure json. Consider updating the app.");
            return;
        }

        await RequestDownload();
        
        // remove leading slash on read settings
        // common, archs and os
        guideSettings.Common = guideSettings.Common.Relativize(Path.DirectorySeparatorChar.ToString().ToDirectoryPath());
        guideSettings.Architectures.ForEach(x => {
            x.Path = x.Path.Relativize(Path.DirectorySeparatorChar.ToString().ToDirectoryPath());
            x.Os.ForEach(y => {
                y.Path = y.Path.Relativize(Path.DirectorySeparatorChar.ToString().ToDirectoryPath());
            });
        });
        
        
        // update current guide settings with modified paths from new guide settings
        settings.GuideSettings.Version = guideSettings.Version;
        settings.GuideSettings.Common = settings.ResourcesDirectory + guideSettings.Common;
        settings.GuideSettings.Architectures = guideSettings.Architectures
            .ForEachExt(x => {
                x.Path = settings.ResourcesDirectory + x.Path;
                x.Os.ForEach(y => {
                    y.Path = settings.ResourcesDirectory + y.Path;
                });
            })
            .ToList();
        // guide initialization is execute after project selection
        // to correctly filter arch and os guides. 
    }

    private async Task DownloadStdlib(bool doOnlineCheck) {
        if (settings.StdLibSettings.AvailableLibraries.Any(x => x.Version != 0)
            && !doOnlineCheck) {
            // has at least one library installed and already checked today, skip
            return;
        }
        
        string json = await http.GetStringAsync(ResourcesStructureUrl);
        using JsonDocument structureDoc = JsonDocument.Parse(json);
        JsonElement stdlibProperty = structureDoc.RootElement.GetProperty("stdlib");
        bool download = settings.StdLibSettings.AvailableLibraries.Count < stdlibProperty.GetArrayLength();

        JsonElement.ArrayEnumerator arrayEnumerator = stdlibProperty.EnumerateArray();
        List<StandardLibrary> libs = arrayEnumerator
            .Select(x => x.Deserialize(SettingsSerializerContext.Default.StandardLibrary))
            .Where(x => x is not null)
            .ToList()!;
        arrayEnumerator.Dispose();
        foreach (StandardLibrary installedLibrary in settings.StdLibSettings.AvailableLibraries) {
            if(download)break;
            StandardLibrary? target = libs
                .Find(x => x.Architecture == installedLibrary.Architecture
                           && x.OperatingSystemIdentifier == installedLibrary.OperatingSystemIdentifier);
            if (target is null) {
                continue;
            }

            if (target.Version <= installedLibrary.Version) continue;
            download = true;
            break;
        }

        if (!download) {
            return;
        }

        await RequestDownload();
        
        libs.ForEach(x => {
            x.Path = x.Path.Relativize(Path.DirectorySeparatorChar.ToString().ToDirectoryPath());
        });
        
        // atualiza settings com as novas versoes
        settings.StdLibSettings.AvailableLibraries = libs.ForEachExt(x => {
            x.Path = settings.ResourcesDirectory + x.Path;
        }).ToList();
    }

    private async Task DownloadTemplates(bool doOnlineCheck) {
        if (!doOnlineCheck) {
            return;
        }
        
        string json = await http.GetStringAsync(ResourcesStructureUrl);
        using JsonDocument structureDoc = JsonDocument.Parse(json);
        JsonElement templatesProperty = structureDoc.RootElement.GetProperty("templates");
        using JsonElement.ArrayEnumerator arrayEnumerator = templatesProperty.EnumerateArray();
        
        // se o remote tem mais templates que nos
        bool doDownload = templatesProperty.GetArrayLength() > settings.TemplateSettings.Templates.Count;
        if (!doDownload) {
            // ou algum dos nossos templates esta desatualzado
            foreach (JsonElement templateElement in arrayEnumerator) {
                int templateVersion = templateElement.GetProperty("version").GetInt32();
                string id = templateElement.GetProperty("id").GetString() ?? string.Empty;
                Template? localTemplate = settings.TemplateSettings.Templates.FirstOrDefault(x => x.Identifier == id);
                if (localTemplate is null) {
                    doDownload = true;
                    break;
                }

                if (localTemplate.Version < templateVersion) {
                    doDownload = true;
                    break;
                }
            }
        }

        if (!doDownload) {
            return;
        }
        
        await RequestDownload();
        
        arrayEnumerator.Reset();
        List<Template> remoteTemplates = arrayEnumerator
            .Select(x => x.Deserialize(SettingsSerializerContext.Default.Template))
            .Where(x => x is not null)
            .ToList()!;

        // atualiza settings dos templates
        settings.TemplateSettings.Templates.ForEach(x => x.Dispose());
        settings.TemplateSettings.Templates.Clear();
        settings.TemplateSettings.Templates.AddRange(remoteTemplates.ForEachExt(x => {
                x.ProjectPath = settings.ResourcesDirectory + x.ProjectPath.AsRelative();
            }
        ));
    }
    
    private Task RequestDownload()
    {
        if (downloadResourcesTask is not null)
        {
            return downloadResourcesTask.Task;
        }
        
        downloadResourcesTask = new TaskCompletionSource();
        DownloadResources().ContinueWith(t =>
        {
            if (t.Result)
            {
                downloadResourcesTask!.SetResult();
            }
            else
            {
                downloadResourcesTask!.SetCanceled();
            }
        });
        return downloadResourcesTask.Task;
    }

    private async Task<bool> DownloadResources()
    {
        StatusText = SplashScreenResources.DownloadingResourcesTextValue;


        Logger.LogInformation("Downloading new resources from {url}", ResourcesDownloadUrl);
        using HttpRequestMessage request = new(HttpMethod.Get, ResourcesDownloadUrl);
        using HttpResponseMessage response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            Logger.LogError("Failed to fetch new resources. Error code: {err} ({reason})", response.StatusCode,
                response.ReasonPhrase);
            return false;
        }


        // before extracting, delete old resources
        if (Directory.Exists(settings.ResourcesDirectory.ToString()))
        {
            Directory.Delete(settings.ResourcesDirectory.ToString(), true);
        }

        using MemoryStream zipStream = new();
        await using Stream contentStream = await response.Content.ReadAsStreamAsync();
        await contentStream.CopyToAsync(zipStream);
        zipStream.Seek(0, SeekOrigin.Begin);
        try
        {
            using ZipArchive zip = new(zipStream, ZipArchiveMode.Read);
            Logger.LogInformation("Extracting resources from zip archive");
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                string name = entry.FullName;
                string[] parts = name.Split('/',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                parts = parts.Skip(1).ToArray();
                // eh pasta, cria uma
                if (entry.FullName.EndsWith('/'))
                {
                    Directory.CreateDirectory(settings.ResourcesDirectory.Folders(parts).ToString());
                    Logger.LogInformation("Creating Folder {folder}",
                        settings.ResourcesDirectory.Folders(parts).ToString());
                    continue;
                }

                // eh arquivo, extrai arquivo
                PathObject filePath = settings.ResourcesDirectory.Folders(parts[..^1]).File(parts[^1]);
                Directory.CreateDirectory(Path.GetDirectoryName(filePath.ToString())!);

                // extrai o arquivo
                Logger.LogInformation("Extracting file {file}", filePath.ToString());
                try
                {
                    await using Stream entryStream = entry.Open();
                    await using FileStream fs = new(filePath.ToString(), FileMode.OpenOrCreate);
                    await entryStream.CopyToAsync(fs);
                }
                catch (Exception e)
                {
                    Logger.LogError("Cannot extract entry {entry.FullName} from zip archive: {error}.", entry.FullName,
                        e.Message);
                }
            }

            Logger.LogInformation("Resources downloaded and extracted successfully");
            return true;
        }
        catch (Exception e)
        {
            Logger.LogError("Error downloading and extracting zip. Error: {error}. StackTrace: {stack}", e.Message, e.StackTrace);
            return false;
        }

    }

    private void UpdateInstaller() {
        PathObject appLocation = Assembly.GetAssembly(typeof(App))!.Location.ToFilePath()
            .Path();
        PathObject newInstaller = appLocation.File(OperatingSystem.IsWindows() ? "Updater2.exe" : "Updater2");
        if (!newInstaller.Exists()) return;
        Logger.LogInformation("Removing old updater and using new one");
        PathObject oldInstaller = appLocation.File(OperatingSystem.IsWindows() ? "Updater.exe" : "Updater");
        oldInstaller.Delete();
        File.Delete(oldInstaller.ToString());
        File.Move(newInstaller.ToString(), oldInstaller.ToString());
    }
    
    private async Task UpdateSoftware() {
        
        GithubRelease? latest = (await updater.GetRemoteReleases())
            .Where(x => x.Version > Version)
            .OrderByDescending(x => x.Version)
            .FirstOrDefault();
        if (latest is null) {
            return;
        }
        IMsBox<ButtonResult>? messageBox = MessageBoxManager.GetMessageBoxStandard(new MessageBoxStandardParams() {
            ShowInCenter = true,
            CloseOnClickAway = false,
            EnterDefaultButton = ClickEnum.Yes,
            EscDefaultButton = ClickEnum.No,
            CanResize = false,
            ContentTitle = SplashScreenResources.UpdatePromptTitleValue,
            ContentMessage = SplashScreenResources.UpdatePromptBodyValue,
            Topmost = true,
            ButtonDefinitions = ButtonEnum.YesNo,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        });
        ButtonResult result;
        SplashScreen? view = GetView();
        if (view is not null) {
             result = await messageBox.ShowWindowDialogAsync(view);
        }
        else {
            result = await messageBox.ShowWindowAsync();
        }

        if (result != ButtonResult.Yes) {
            return;
        }

        GithubAsset? asset = latest.Assets.FirstOrDefault(x => (x.Type & GithubFileType.Compressed) > 0
            && x.Name.Contains(OperatingSystem.IsWindows() ? "Windows" : "Linux"));
        if (asset is null) {
            Logger.LogWarning("Could not find suitable asset in new release for this platform");
            return;
        }
        GithubAsset? signatureAsset = latest.Assets.FirstOrDefault(x => x.Type == GithubFileType.Signature
            && x.Name == $"{asset.Name}.sig");

        if (signatureAsset is null) {
            Logger.LogWarning("Found suitable release {ReleaseName}, but could not find signature", asset.Name);
            return;
        }

        using MemoryStream ms = new();
        using MemoryStream signatureMs = new();
        Logger.LogInformation("Downloading release {version} from {date}", latest.Version, latest.PublishDate.Date.ToShortDateString());
        StatusText = SplashScreenResources.DownloadingUpdateTextValue;
        await updater.DownloadAsset(asset, ms);
        await updater.DownloadAsset(signatureAsset, signatureMs);
        Logger.LogInformation("Unpacking release");
        StatusText = SplashScreenResources.UnpackingUpdateTextValue;
    
        // check signature
        if (!CheckSignature(ms, signatureMs)) {
            Logger.LogError("Could not verify signature. Aborting update");
            return;
        }
        Logger.LogInformation("Signature is valid. Update allowed.");
        ms.Seek(0, SeekOrigin.Begin);
        
        string artifactFolder = await updater.UnpackAsset(asset, ms);
        
        Logger.LogInformation("Updating. Bye-Bye");
        updater.Update(artifactFolder);
    }

    private bool CheckSignature(MemoryStream packageStream, MemoryStream signatureStream) {
        using RSA rsa = RSA.Create();
        Assembly assembly = Assembly.GetExecutingAssembly();
        string name = assembly.GetManifestResourceNames().First(x => x.EndsWith("public.key", StringComparison.OrdinalIgnoreCase));
        using Stream? s = assembly.GetManifestResourceStream(name);
        if (s is null) {
            Logger.LogCritical("Could not find embedded public key in the program. Aborting update");
            return false;
        }
        byte[] publicKey = new byte[s.Length];
        signatureStream.Seek(0, SeekOrigin.Begin);
        packageStream.Seek(0, SeekOrigin.Begin);
        byte[] signature = signatureStream.ToArray();
        s.ReadExactly(publicKey);
        rsa.ImportRSAPublicKey(publicKey, out int _);
        bool valid = rsa.VerifyData(packageStream, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        Logger.LogInformation("RSA::VerifyData() returned {Value}", valid);
        return valid;
    }

    private void GuessCulture() {
        bool found = LocalizationManager.AvailableCultures.Any(x => x.Equals(CultureInfo.CurrentUICulture));
        // if user's current culture is not in the list of supported cultures, default to english
        if (found) {
            LocalizationManager.CurrentCulture = CultureInfo.CurrentUICulture;
        }else {
            Logger.LogWarning("User's culture is not on the list of available cultures, defaulting to english. " +
                              "User culture: \"{Name}\"", CultureInfo.CurrentUICulture.Name);
            LocalizationManager.CurrentCulture = new CultureInfo("en-US");
        }
    }
}