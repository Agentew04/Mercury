using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mercury.Editor.Models;
using Mercury.Editor.Models.Nodes;
using Mercury.Editor.Models.Nodes.DesignTime;
using Mercury.Editor.Utils.Extensions;
using Mercury.Engine.Common;
using Microsoft.Extensions.Logging;

namespace Mercury.Editor.Services.Nodes;

public class DesignService : BaseService<DesignService> {

    private readonly ProjectService projectService;

    private bool isInitialized;
    private readonly List<DesignMetadata> metadataList = [];

    private const string DisabledExtension = ".disabled";
    private const int DisabledPurgeThreshold = 5;
    private readonly JsonSerializerOptions writerOptions = new() {
        IndentCharacter = ' ',
        IndentSize = 2,
        WriteIndented = true
    };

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
        
        PathObject designsPath = GetDesignsPath();
        PathObject file = designsPath.File($"{name}.json").SanitizeFilename();
        while (file.Exists()) {
            file = designsPath.File($"{name}_{Random.Shared.GetHexString(8,true)}.json").SanitizeFilename();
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

    public void RemoveDesign(DesignMetadata metadata) {
        // so we don't lose data if user accidentally removed an important design,
        // we only change the extension for the design.
        // if the user deleted 'x' designs, we purge everything
        metadata.Invalid = true;
        PathObject file = metadata.File;
        file.Move(file.ChangeExtension(DisabledExtension));
        metadataList.Remove(metadata);
        PurgeDisabled();
    }

    public void MarkUsed(DesignMetadata metadata) {
        if (!isInitialized) {
            Logger.LogError("Could not set design data for metadata {Metadata} because service is not initialized.", metadata.Name);
            return;
        }
        
        metadata.LastAccess = DateTime.Now;
        using FileStream fs = File.Open(metadata.File, FileMode.Open, FileAccess.ReadWrite);
        JsonNode? jsonObject = JsonNode.Parse(fs);
        if (jsonObject is null) {
            Logger.LogError("Could not deserialize metadata to write design data");
            return;
        }

        JsonNode? metadataProperty = jsonObject.AsObject()["metadata"];
        if (metadataProperty is null) {
            Logger.LogWarning("Could not mark metadata file {File} as used ('metadata' obj missing).", metadata.File);
            return;
        }
        JsonNode? lastAccess = metadataProperty["last_access"];
        if (lastAccess is null) {
            Logger.LogWarning("Could not mark metadata file {File} as used ('last_access' obj missing).", metadata.File);
            return;
        }
        lastAccess.ReplaceWith(metadata.LastAccess);

        fs.Seek(0, SeekOrigin.Begin);
        using Utf8JsonWriter writer = new(fs);
        jsonObject.WriteTo(writer, writerOptions);
        fs.Truncate();
        Logger.LogInformation("Marked design {Name} as accessed", metadata.Name);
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
        PathObject designsPath = GetDesignsPath();
        List<DesignMetadata> metadatas = [];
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
        JsonDocument doc;
        try {
            doc = JsonDocument.Parse(fs);
        }
        catch (JsonException) {
            return null;
        }
        JsonElement metadataProperty = doc.RootElement.GetProperty("metadata");

        string name = metadataProperty.GetProperty("name").GetString() ?? string.Empty;
        DateTime lastAccess = metadataProperty.GetProperty("last_access").GetDateTime();
        
        doc.Dispose();

        return new DesignMetadata() {
            Name = name,
            LastAccess = lastAccess,
            File = path
        };
    }

    private PathObject GetDesignsPath() {
        ProjectFile? project = projectService.GetCurrentProject();
            if (project is null) {
            Logger.LogError("Tried creating design metadata without a project loaded");
            return PathObject.Empty;
        }
        PathObject designsPath = project.ProjectDirectory + project.DesignsDirectory;
        return designsPath;
    }

    private void PurgeDisabled() {
        int count = 0;
        foreach (PathObject path in GetDesignsPath()) {
            if (path.Extension == DisabledExtension) {
                count++;
            }
        }

        if (count < DisabledPurgeThreshold) {
            return;
        }
        Logger.LogInformation("Found {Count} designs disabled, more than threshold({Thresh}). Purging.",
            count,
            DisabledPurgeThreshold);
        foreach (PathObject path in GetDesignsPath()) {
            if (path.Extension == DisabledExtension) {
                path.Delete();
            }
        }
    }
    
    #endregion
    

}

