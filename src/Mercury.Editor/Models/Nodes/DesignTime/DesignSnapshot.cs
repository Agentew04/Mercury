using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Mercury.Editor.Extensions;
using Mercury.Editor.ViewModels.Design;
using Nodify.Avalonia.Nodes;

namespace Mercury.Editor.Models.Nodes.DesignTime;

public class DesignSnapshot {

    // design based representation
    private readonly List<DesignBlock> blocks = [];
    private readonly List<Connection> connections = [];

    public string Hash { get; private set; } = string.Empty;
    
    /// <summary>
    /// Convert the viewmodel representation to the canonical backend <see cref="Design"/> based
    /// representation.
    /// </summary>
    /// <param name="nodes">A list with the nodes existent in the design</param>
    /// <param name="connections">A list with all connections between the nodes in the design</param>
    /// <returns>A <see cref="Design"/> based snapshot of the design</returns> 
    public static DesignSnapshot Create(List<NodeViewModel> nodes, List<ConnectionViewModel> connections) {
        DesignSnapshot snapshot =  new();
        
        // convert 
        Dictionary<ConnectorViewModel, (DesignBlock,NodeViewModel)> portMap = [];
        foreach (NodeViewModel node in nodes) {
            List<IoItem> inputs = [];
            List<IoItem> outputs = [];

            foreach (ConnectorViewModel input in node.Input) {
                string sanitizedTitle = SanitizeName(input.Title);
                inputs.Add(new IoItem(sanitizedTitle, input.BitWidth, true)); // TODO: (un)signed
            }
            foreach (ConnectorViewModel output in node.Output) {
                string sanitizedTitle = SanitizeName(output.Title);
                outputs.Add(new IoItem(sanitizedTitle, output.BitWidth, true)); // TODO: (un)signed
            }

            bool isBarrier = node.NodeType == NodeType.Sequential;
            string sanitizedName = SanitizeName(node.Name);
            DesignBlock block = new(sanitizedName, inputs, outputs, isBarrier, node.Code, node.Location.ToVector2());
            snapshot.blocks.Add(block);
            
            // update port mapping
            // do after because 'block' is readonly
            foreach (ConnectorViewModel input in node.Input) {
                portMap[input] = (block, node);
            }
            foreach (ConnectorViewModel output in node.Output) {
                portMap[output] = (block, node);
            }
        }

        foreach (ConnectionViewModel connection in connections) {
            (DesignBlock, NodeViewModel) sourceMapping = portMap[connection.Source];
            (DesignBlock, NodeViewModel) targetMapping = portMap[connection.Target];

            int outputIndex = sourceMapping.Item2.Output.IndexOf(connection.Source);
            int inputIndex = targetMapping.Item2.Input.IndexOf(connection.Target);

            Connection conn = new(sourceMapping.Item1, outputIndex, targetMapping.Item1, inputIndex);
            snapshot.connections.Add(conn);
        }

        snapshot.CalculateHash();

        return snapshot;
    }

    private void CalculateHash() {
        if (!string.IsNullOrWhiteSpace(Hash)) {
            return;
        }
        
        StringBuilder sb = new();
        IOrderedEnumerable<DesignBlock> blocksOrdered = blocks.OrderBy(x => x.Name, StringComparer.Ordinal);
        foreach (DesignBlock block in blocksOrdered) {
            sb.Append('b');
            sb.Append(block.Name);
            sb.Append(block.IsBarrier ? '1' : '0');
            sb.Append('i');
            foreach (IoItem input in block.Inputs) {
                sb.Append(input.Name);
                sb.Append(input.Signed ? '1' : '0');
                sb.Append(input.Size);
            }
            sb.Append('o');
            foreach (IoItem output in block.Outputs) {
                sb.Append(output.Name);
                sb.Append(output.Signed ? '1' : '0');
                sb.Append(output.Size);
            }
            sb.Append('s');
            sb.AppendLine(block.Source);
        }

        IOrderedEnumerable<Connection> connectionsOrdered =
            connections.OrderBy(x => x.Start.Name + x.StartOutputIndex + x.End.Name + x.EndInputIndex, StringComparer.Ordinal);
        foreach (Connection conn in connectionsOrdered) {
            sb.Append("cs");
            sb.Append(conn.Start.Name);
            sb.Append(conn.StartOutputIndex);
            sb.Append("ce");
            sb.Append(conn.End.Name);
            sb.Append(conn.EndInputIndex);
            sb.AppendLine();
        }

        byte[] strBytes = Encoding.UTF8.GetBytes(sb.ToString());
        Span<byte> hashBytes = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(strBytes, hashBytes);
        Hash = Convert.ToHexString(hashBytes);
    }

    private static string SanitizeName(string name) {
        name = name.Trim();
        if (!char.IsAsciiLetter(name[0])) {
            name = "_" + name;
        }

        StringBuilder sb = new();

        for (int i = 0; i < name.Length; i++) {
            char c = name[i];
            if (!char.IsAsciiLetterOrDigit(c) && c != '_') {
                sb.Append('_');
            }
            else {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    public Design ToDesign() {
        return new Design() {
            Blocks = blocks,
            Connections = connections
        };
    }
}