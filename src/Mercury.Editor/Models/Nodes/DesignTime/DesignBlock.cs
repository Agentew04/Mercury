using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Mercury.Editor.Models.Nodes.DesignTime;

public class DesignBlock : IEquatable<DesignBlock> {
    public DesignBlock(string name, List<IoItem> inputs, List<IoItem> outputs, bool isBarrier, string source, Vector2 position) {
        Name = name;
        Inputs = inputs;
        Outputs = outputs;
        IsBarrier = isBarrier;
        Source = source;
        Position = position;
    }

    public string Name { get; init; }
    public List<IoItem> Inputs { get; init; }
    public List<IoItem> Outputs { get; init; }
    public bool IsBarrier { get; init; }
    public string Source { get; init; }
    public Vector2 Position { get; init; }

    public override bool Equals(object? obj) {
        if (obj is DesignBlock other) {
            return Equals(other);
        }
        return false;
    }

    public bool Equals(DesignBlock? other) {
        if (other is null) {
            return false;
        }
        if (ReferenceEquals(this, other)) {
            return true;
        }
        return Name == other.Name 
               && Inputs.SequenceEqual(other.Inputs) 
               && Outputs.SequenceEqual(other.Outputs) 
               && IsBarrier == other.IsBarrier 
               && Source == other.Source
               && Position.Equals(other.Position);
    }

    public override int GetHashCode() {
        return HashCode.Combine(Name, Inputs, Outputs, IsBarrier, Source, Position);
    }
}
