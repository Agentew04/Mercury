using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mercury.Editor.Generators;
using Mercury.Editor.Models.Nodes.DesignTime;
using Mercury.Editor.Utils;
using Mercury.Editor.Utils.Extensions;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.Logging;

namespace Mercury.Editor.ViewModels.Design;

public partial class EditorViewModel : ObservableObject {
    public TopLevel? TopLevel { get; set; }
    public ObservableCollection<NodeViewModel> Nodes { get; set; } = [];
    public ObservableCollection<ConnectionViewModel> Connections { get; set; } = [];
    public PendingConnectionViewModel PendingConnection { get; }

    [ObservablePropertyCollection]
    public partial ObservableCollectionEx<ConnectionViewModel> SelectedConnections { get; set; } = [];
    [ObservablePropertyCollection]
    public partial ObservableCollectionEx<NodeViewModel> SelectedNodes { get; set; } = [];

    private readonly ILogger<EditorViewModel> logger;
    private Dictionary<ConnectorViewModel, NodeViewModel> connectorToNode = [];

    public EditorViewModel(ILogger<EditorViewModel> logger) {
        this.logger = logger;
        PendingConnection = new PendingConnectionViewModel(this);
        var welcome = new NodeViewModel(this) {
            Name = "Welcome23",
            Input = [
                new ConnectorViewModel {
                    Title = "Input 1",
                    Type = ConnectorType.Input,
                    BitWidth = 1
                }
            ],
            Output = [
                new ConnectorViewModel {
                    Title = "Output 1",
                    Type = ConnectorType.Output,
                    BitWidth = 1
                }
            ],
            Location = new Point(200, 200),
            Code = "output.Output_1 = input.Input_1;"
        };
        welcome.Output.ForEachExt(x => connectorToNode[x] = welcome);
        welcome.Input.ForEachExt(x => connectorToNode[x] = welcome);
        var nodify = new NodeViewModel(this) {
            Name = "Nodify",
            Input = [
                new ConnectorViewModel {
                    Title = "Input",
                    Type = ConnectorType.Input,
                    BitWidth = 1
                }
            ],
            Output = [
                new ConnectorViewModel {
                    Title = "Output",
                    Type = ConnectorType.Output,
                    BitWidth = 1
                }
            ],
            Location = new Point(400, 400),
            // Code = "output.Output = (sbyte)(input.Input == 0 ? 1 : 0);"
            Code = "output.Output = input.Input == 0 ? 1 : 0;"
        };
        nodify.Output.ForEachExt(x => connectorToNode[x] = nodify);
        nodify.Input.ForEachExt(x => connectorToNode[x] = nodify);
        Nodes.Add(welcome);
        Nodes.Add(nodify);
        SelectedNodes.Add(welcome);

        Connections.Add(new ConnectionViewModel(welcome.Output[0], nodify.Input[0]));
        // Connections.Add(new ConnectionViewModel(nodify.Output[0], welcome.Input[0]));
    }

    partial void OnSelectedConnectionsChanged(ObservableCollectionEx<ConnectionViewModel> value) {
        logger.LogDebug("Selected connections changed");
    }

    partial void OnSelectedNodesChanged(ObservableCollectionEx<NodeViewModel> value) {
        logger.LogDebug("Selected nodes changed");
    }

    public void UseTopLevel() {
        foreach (NodeViewModel node in Nodes) {
            node.TopLevel = TopLevel;
        }
    }

    public void Connect(ConnectorViewModel source, ConnectorViewModel target) {
        if (source.Type != ConnectorType.Output || target.Type != ConnectorType.Input) {
            logger.LogError(
                "Cannot connect \"{SourceTitle}\" (type {ConnectorType}) to \"{TargetTitle}\" (type {TargetType})",
                source.Title, source.Type, target.Title, target.Type);
            return;
        }

        NodeViewModel node = connectorToNode[source];
        NodeViewModel targetNode = connectorToNode[target];
        if (node == targetNode) {
            logger.LogError(
                "Cannot connect two connections in the same node together (\"{source}\" -> \"{target}\") on {node}",
                source.Title, target.Title, targetNode.Name);
            return;
        }

        Connections.Add(new ConnectionViewModel(source, target));
    }

    [RelayCommand]
    private void DisconnectConnector(ConnectorViewModel connector) {
        ConnectionViewModel connection = Connections.First(x => x.Source == connector || x.Target == connector);
        connection.Source.IsConnected = false;
        connection.Target.IsConnected = false;
        Connections.Remove(connection);
    }

    public void RefreshChanges() {
        // here, we may have changes that we have not considered.
        List<NodeViewModel> dirty = Nodes.Where(x => x.Dirty).ToList();
        if (dirty.Count > 0) {
            logger.LogInformation("Found {dirty} nodes dirty. Rebuilding connector cache for them.", dirty.Count);
        }
        foreach (NodeViewModel node in dirty) {
            // unlink all connectors from this node
            List<ConnectorViewModel> toDelete = [];
            foreach (var kvp in connectorToNode) {
                if (kvp.Value != node) {
                    continue;
                }
                toDelete.Add(kvp.Key);
            }
            toDelete.ForEach(x => connectorToNode.Remove(x));
            
            // link new connectors
            foreach (ConnectorViewModel input in node.Input) {
                connectorToNode[input] = node;
            }
            foreach (ConnectorViewModel output in node.Output) {
                connectorToNode[output] = node;
            }

            node.Dirty = false;
        }
    }

    /// <summary>
    /// Creates a <b>mutable</b> snapshot of the current design.
    /// </summary>
    /// <remarks>
    /// The snapshot is not immutable because the members hold references to each other and
    /// cloning them would deny some possible visual effects later.
    /// </remarks>
    /// <returns></returns>
    public DesignSnapshot Snapshot() {
        List<NodeViewModel> nodes = [.. Nodes];
        List<ConnectionViewModel> connections = [.. Connections];
        DesignSnapshot snapshot = DesignSnapshot.Create(nodes, connections);
        return snapshot;
    }
}