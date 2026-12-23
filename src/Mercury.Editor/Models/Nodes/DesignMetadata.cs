using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Mercury.Engine.Common;

namespace Mercury.Editor.Models.Nodes;


public class DesignMetadata : ObservableObject{
    public string Name { get; set; } = string.Empty;
    public DateTime LastAccess { get; set; }
    public PathObject File { get; set; }
    public bool Invalid { get; set; }
}