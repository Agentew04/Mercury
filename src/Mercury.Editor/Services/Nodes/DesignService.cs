using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Mercury.Editor.Extensions;
using Mercury.Editor.Models;
using Mercury.Editor.Models.Nodes;
using Mercury.Editor.Models.Nodes.DesignTime;
using Microsoft.Extensions.Logging;

namespace Mercury.Editor.Services.Nodes;

public class DesignService : BaseService<DesignService> {

    private readonly ProjectService projectService;

    private bool isInitialized = false;
    private readonly List<DesignMetadata> metadataList = [];

    public DesignService(ProjectService projectService) {
        this.projectService = projectService;
        Initialize();
    }

    #region Public

    
    public IReadOnlyList<DesignMetadata> GetDesigns() {
        return metadataList;
    }

    public DesignMetadata? CreateDesignMetadata(string name) {
        if (metadataList.Any(x => x.Name == name)) {
            Logger.LogInformation("User tried creating design metadata with an existing name");
            return null;
        }
        
        ProjectFile? project = projectService.GetCurrentProject();
        if (project is null) {
            Logger.LogError("Tried creating design metadata without a project loaded");
            return null;
        }
        PathObject designsPath = project.ProjectDirectory + project.DesignsDirectory;
        PathObject file = designsPath.File($"{name}.json");
        if (file.Exists()) {
            do {
                file = designsPath.File($"{name}_{Random.Shared.GetHexString(8,true)}.json");
            } while (file.Exists());
        }

        JsonObject root = new() {
            ["metadata"] = new JsonObject() {
                ["name"] = name,
                ["last_access"] = DateTime.Now
            },
            ["design"] = new JsonObject()
        };
        
        using FileStream fs = File.OpenWrite(file);
        using Utf8JsonWriter writer = new(fs);
        root.WriteTo(writer, new JsonSerializerOptions() {
            WriteIndented = true,
            IndentCharacter = ' ',
            IndentSize = 2
        });
        DesignMetadata metadata = new() {
            Name = name,
            File = file,
            LastAccess = DateTime.Now
        };
        metadataList.Add(metadata);
        return metadata;
    }

    public Design? GetDesignData(DesignMetadata metadata) {
        if (!isInitialized) {
            Logger.LogError("Could not get design data for metadata {Metadata} because service is not initialized.", metadata.Name);
            return null;
        }

        using FileStream s = File.OpenRead(metadata.File);
        using JsonDocument document = JsonDocument.Parse(s);
        JsonElement designRoot = document.RootElement.GetProperty("design");
        try {
            return DesignSerializer.DeserializeFromJsonElement(designRoot);
        }
        catch (Exception e) {
            Logger.LogError("Could not deserialize design at {Path} ({Error})", metadata.File.ToString(), e.Message);
            return null;
        }
    }

    public void SetDesignData(DesignMetadata metadata, Design design) {
        if (!isInitialized) {
            Logger.LogError("Could not set design data for metadata {Metadata} because service is not initialized.", metadata.Name);
            return;
        }
        using FileStream fs = File.Open(metadata.File, FileMode.Open, FileAccess.ReadWrite);
        JsonNode? jsonObject = JsonNode.Parse(fs);
        if (jsonObject is null) {
            Logger.LogError("Could not deserialize metadata to write design data");
            return;
        }
        
        try {
            JsonObject designObj = DesignSerializer.SerializeToJsonObject(design);
            jsonObject["design"] = designObj;
        }
        catch (Exception e) {
            Logger.LogError("Could not serialize design at {Path} ({Error})", metadata.File.ToString(), e.Message);
            return;
        }

        fs.Seek(0, SeekOrigin.Begin);
        using Utf8JsonWriter writer = new(fs, new JsonWriterOptions {
            IndentCharacter = ' ',
            IndentSize = 2,
            Indented = true
        });
        jsonObject.WriteTo(writer);
        fs.SetLength(fs.Position); // truncate
        Logger.LogInformation("Saved design {Name}", metadata.Name);
    }
    
    #endregion
    

    #region Private

    private void Initialize() {
        if (isInitialized) {
            return;
        }
        isInitialized = true;
        Stopwatch sw = new();
        Logger.LogInformation("Initializing Design Service. May freeze.");
        sw.Start();
        List<DesignMetadata> diskDesigns = ReadDesigns();
        metadataList.AddRange(diskDesigns);
        
        sw.Stop();
        Logger.LogInformation("DesignService initialized in {Elapsed}ms with {Designs} designs.", 
            sw.ElapsedMilliseconds,
            metadataList.Count);
    }

    private List<DesignMetadata> ReadDesigns() {
        ProjectFile? current = projectService.GetCurrentProject();
        if (current is null) {
            Logger.LogError("Tried initializing designs but no project is loaded");
            return [];
        }

        List<DesignMetadata> metadatas = [];
        PathObject designsPath = current.ProjectDirectory + current.DesignsDirectory;
        designsPath.Create();

        foreach (PathObject entry in designsPath) {
            if (!entry.IsFile || entry.Extension != ".json") {
                continue;
            }
            DesignMetadata? metadata = ReadMetadata(entry);
            if (metadata is not null) {
                metadatas.Add(metadata);
            }
        }
        return metadatas;
    }
    
    private DesignMetadata? ReadMetadata(PathObject path) {
        using FileStream fs = File.OpenRead(path);
        using JsonDocument doc = JsonDocument.Parse(fs);
        JsonElement metadataProperty = doc.RootElement.GetProperty("metadata");

        string name = metadataProperty.GetProperty("name").GetString() ?? string.Empty;
        DateTime lastAccess = metadataProperty.GetProperty("last_access").GetDateTime();

        return new DesignMetadata() {
            Name = name,
            LastAccess = lastAccess,
            File = path
        };
    }
    
    #endregion
    

}

