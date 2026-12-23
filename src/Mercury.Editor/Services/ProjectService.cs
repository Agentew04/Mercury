using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using Mercury.Editor.Models;
using Mercury.Editor.Models.Modules;
using Mercury.Editor.Utils.Extensions;
using Mercury.Engine.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mercury.Editor.Services;

/// <summary>
/// A service to read, write and manage projects.
/// </summary>

public class ProjectService : BaseService<ProjectService> {

    private readonly SettingsService settingsService;
    private ProjectFile? currentProject;

    public ProjectService(SettingsService settingsService) {
        this.settingsService = settingsService;
    }
    
    /// <summary>
    /// Returns the path to the most recent projects.
    /// </summary>
    /// <returns></returns>
    public List<ProjectFile> GetRecentProjects() {
        List<UserPreferences.ProjectAccess> recent = settingsService.Preferences.RecentProjects;
        // usar foreach normal?
        // azar, nao deve ter performance ruim nem rodar toda hora
        return recent
            .Select(x => (Project: ReadProject(x.Path.ToFilePath()), LastAccess: x.LastOpen))
            .Where(x => x.Project is not null)
            .ForEachExt(x => x.Project!.LastAccessed = x.LastAccess)
            .Select(x => x.Project!)
            .ToList();
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026:Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code", Justification = "<Pending>")]
    private ProjectFile? ReadProject(PathObject path) {
        if (path.Extension != ".asmproj") {
            return null;
        }
        
        if (!File.Exists(path.ToString())) {
            return null;
        }
        
        using var reader = XmlReader.Create(path.ToString(), new XmlReaderSettings());
        
        System.Xml.Serialization.XmlSerializer serializer = new(typeof(ProjectFile));
        ProjectFile? project;
        try {
            if (serializer.Deserialize(reader) is not ProjectFile proj) {
                return null;
            }

            project = proj;
        }
        catch (InvalidOperationException) {
            return null;
        }
        if (project.ProjectVersion > ProjectFile.LatestProjectVersion) {
            Logger.LogError("A versao do projeto eh maior que a versao suportada! Atualize o programa.");
            return null;
        }
        
        project.OperatingSystem = OperatingSystemManager.GetAvailableOperatingSystems()
            .First(x => x.Name == project.OperatingSystemName);

        project.ProjectPath = path;
        return project;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026:Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code", 
        Justification = "ProjectFile class is annotated with [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]")]
    private static void WriteProject(ProjectFile project) {
        if (project.ProjectPath.Extension != ".asmproj") {
            throw new ArgumentException("Project path must end with .asmproj");
        }
        Directory.CreateDirectory(project.ProjectDirectory.ToString());
        using var writer = XmlWriter.Create(project.ProjectPath.ToString(), new XmlWriterSettings() {
            Indent = true,
            IndentChars = "    "
        });
        
        project.OperatingSystemName = project.OperatingSystem.Name;
        
        System.Xml.Serialization.XmlSerializer serializer = new(typeof(ProjectFile));
        serializer.Serialize(writer, project);
    }

    private async Task<ProjectFile> CreateProjectFromTemplateAsync(string path, string name,
        Template template) {
        if (template.IsBlank) {
            Logger.LogError("Empty template to CreateProjectFromTemplateAsync");
            return null!;
        }

        PathObject oldPath = template.ProjectPath;
        PathObject newPath = path.ToFilePath();
        ProjectFile? templateProject = ReadProject(oldPath);
        if (templateProject is null) {
            Logger.LogError("Could not parse Template Project");
            return null!;
        }
        // recursively copy files from templated path to destination path
        Directory.CreateDirectory(newPath.Path().ToString());
        CopyFolder(oldPath.Path(), newPath.Path());
        
        // remove copied .asmproj
        File.Delete(newPath.Path().File(templateProject.ProjectName,"asmproj").ToString());
        
        templateProject.ProjectName = name;
        templateProject.ProjectPath = newPath;
        
        WriteProject(templateProject);

        Directory.CreateDirectory((templateProject.ProjectDirectory + templateProject.OutputDirectory).ToString());

        SetRecentAccess(templateProject);
        await settingsService.SaveSettings();
        return templateProject;

        void CopyFolder(PathObject old, PathObject @new) {
            Logger.LogInformation("Copying folder {old} to {new}", old.ToString(), @new.ToString());
            foreach (string file in Directory.EnumerateFiles(old.ToString())) {
                string filename = Path.GetFileName(file);
                string newFile = @new.File(filename).ToString();
                Logger.LogInformation("Copying file {old} to {new}", file, newFile);
                File.Copy(file, newFile);
            }

            foreach (string folder in Directory.EnumerateDirectories(old.ToString())) {
                string folderName = Path.GetFileName(folder);
                Directory.CreateDirectory(@new.Folder(folderName).ToString());
                CopyFolder(old.Folder(folderName), @new.Folder(folderName));
            }
        }
    }
    
    public async Task<ProjectFile> CreateProjectAsync(string path, string name, OperatingSystemType os, Architecture isa, Template template) {
        if (!template.IsBlank) {
            return await CreateProjectFromTemplateAsync(path, name, template);
        }
        
        ProjectFile project = new() {
            ProjectName = name,
            ProjectPath = path.ToFilePath(),
            EntryFile = "main.asm".ToFilePath(),
            SourceDirectory = "src/".ToDirectoryPath(),
            OutputDirectory = "bin/".ToDirectoryPath(),
            DesignsDirectory = "designs/".ToDirectoryPath(),
            OutputFile = $"{name}.elf".ToFilePath(),
            OperatingSystem = os,
            OperatingSystemName = os.Name,
            ProjectVersion = ProjectFile.LatestProjectVersion,
            IncludeStandardLibrary = true,
            Architecture = isa,
            InstalledModules = []
        };
        AddDefaultModules(project);
        WriteProject(project);
        // create folder structure
        string srcDir = project.ProjectDirectory.Append(project.SourceDirectory).ToString();
        string binDir = project.ProjectDirectory.Append(project.OutputDirectory).ToString();
        string designsDir = project.ProjectDirectory.Append(project.DesignsDirectory).ToString();
        string entryFile = project.ProjectDirectory.Append(project.SourceDirectory).Append(project.EntryFile).ToString();
        Logger.LogInformation("Creating directory: {dir}", srcDir);
        Directory.CreateDirectory(srcDir);
        Logger.LogInformation("Creating directory: {dir}", binDir);
        Directory.CreateDirectory(binDir);
        Logger.LogInformation("Creating directory: {dir}", designsDir);
        Directory.CreateDirectory(designsDir);
        Logger.LogInformation("Creating file: {file}", entryFile);
        await File.WriteAllTextAsync(entryFile, "");
        SetRecentAccess(project);
        await settingsService.SaveSettings();
        return project;
    }

    private void AddDefaultModules(ProjectFile project) {
        switch (project.Architecture) {
            case Architecture.Mips:
                project.InstalledModules.Add(new MipsMonocycleModuleDescription());
                break;
            default:
                Logger.LogError("There is not default CPU module description for this architecture. Fix in ProjectService.AddDefaultModules(ProjectFile)");
                break;
        }
        project.InstalledModules.Add(new MemoryModuleDescription {
            BlockCount = 1048576, // 4GB
            BlockSize = 4096, // 4KB
        });
    }
    
    public async Task<ProjectFile?> OpenProject(PathObject path) {
        ProjectFile? project = ReadProject(path);
        if (project is null) {
            return null;
        }

        if (UpdateProject(project)) {
            WriteProject(project);
        }
        SetRecentAccess(project);
        await settingsService.SaveSettings();
        return project;
    }
    
    private void SetRecentAccess(ProjectFile project) {
        DateTime accessTime = DateTime.Now;
        project.LastAccessed = accessTime;
        settingsService.Preferences.RecentProjects.RemoveAll(x => x.Path.ToFilePath().Equals(project.ProjectPath));
        settingsService.Preferences.RecentProjects.Add(new UserPreferences.ProjectAccess(project.ProjectPath.ToString(), accessTime));
    }

    private bool UpdateProject(ProjectFile projectFile) {
        if(projectFile.ProjectVersion == ProjectFile.LatestProjectVersion) {
            return false;
        }
        
        if(projectFile.ProjectVersion == 1) {
            projectFile.OutputDirectory = "bin/".ToDirectoryPath();
            projectFile.OutputFile = "main.elf".ToFilePath();
            projectFile.ProjectVersion = 2;
            Logger.LogInformation("Projeto atualizado para versao 2");
        }

        if (projectFile.ProjectVersion == 2) {
            projectFile.SourceDirectory = "src/".ToDirectoryPath();
            Logger.LogInformation("Projeto atualizado para versao 3");
        }

        if (projectFile.ProjectVersion == 3) {
            projectFile.DesignsDirectory = "designs/".ToDirectoryPath();
            Logger.LogInformation("Projeto atualizado para versao 4");
        }
        // preencher com novas versoes quando houver
        return true;
    }
    
    public ProjectFile? GetCurrentProject() {
        return currentProject;
    }
    
    public void SetCurrentProject(ProjectFile? project) {
        currentProject = project;
    }
    
    public void SaveProject() {
        if (currentProject is null) {
            return;
        }
        WriteProject(currentProject);
    }
}