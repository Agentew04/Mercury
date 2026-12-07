using Mercury.Engine.Common;

namespace Mercury.Engine.Mips.Runtime.Events;

internal sealed class InstructionExecutionRequestEvent {
    public required IInstruction Instruction { get; init; }
    public required RegisterCollection Registers { get; init; }
    public required uint Word { get; init; }
    public bool Handled { get; set; }
    public int? BranchOffset { get; set; }
}
