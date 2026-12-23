using Mercury.Editor.Models.Nodes.DesignTime;

namespace Mercury.Editor.Services.Nodes;

public closed record Diagnostic;

public record ConnectionBetweenTwoSizesDiagnostic(Connection Connection) : Diagnostic;
public record MultiDrivenInputDiagnostic(DesignBlock Block, IoItem Input, Connection[] Connections) : Diagnostic;
public record DuplicatedBlockNameDiagnostic(DesignBlock[] Blocks) : Diagnostic;
public record DuplicatedInputNameDiagnostic(DesignBlock Block, IoItem[] Inputs): Diagnostic;
public record DuplicatedOutputNameDiagnostic(DesignBlock Block, IoItem[] Outputs): Diagnostic;
public record InvalidBlockNameDiagnostic(DesignBlock Block) : Diagnostic;
public record InvalidInputNameDiagnostic(DesignBlock Block, IoItem Input): Diagnostic;
public record InvalidOutputNameDiagnostic(DesignBlock Block, IoItem Output): Diagnostic;
