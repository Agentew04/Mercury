using Mercury.Engine.Common;

namespace Mercury.Engine.Mips.Runtime.Events;

public readonly struct UnrecognizedInstructionEvent {
    public IInstruction Instruction { get; init; }
    public ulong Address { get; init; }
    public uint Word { get; init; }
    public RegisterCollection Registers { get; init; }
    public Action<int> BranchTo { get; init; }
    public Action MarkHandled { get; init; }
}
