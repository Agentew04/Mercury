using Mercury.Engine.Common;
using Mercury.Engine.Memory;

namespace Mercury.Engine.Mips.Runtime.Events;

/// <summary>
/// Published by the CPU when it decodes an instruction that it does not know how to execute.
/// Other modules (e.g. the FPU) can listen to it and, if they recognize the instruction,
/// execute it and call <see cref="MarkHandled"/>. Otherwise, they must ignore it.
/// </summary>
public readonly struct UnrecognizedInstructionEvent {
    /// <summary>
    /// The decoded instruction.
    /// </summary>
    public IInstruction Instruction { get; init; }

    /// <summary>
    /// The binary word of the instruction.
    /// </summary>
    public uint Word { get; init; }

    /// <summary>
    /// The address of the instruction.
    /// </summary>
    public ulong Address { get; init; }

    /// <summary>
    /// The register file of the CPU, which also contains the coprocessor registers.
    /// </summary>
    public RegisterCollection Registers { get; init; }

    /// <summary>
    /// The condition flags of the CPU.
    /// </summary>
    public bool[] Flags { get; init; }

    /// <summary>
    /// The endianess used by the CPU to access memory.
    /// </summary>
    public Endianess Endianess { get; init; }

    /// <summary>
    /// Requests a relative branch, using the same offset semantics as the CPU branches.
    /// </summary>
    public Action<int> BranchTo { get; init; }

    /// <summary>
    /// Notifies that the <see cref="Flags"/> were changed.
    /// </summary>
    public Action FlagsUpdated { get; init; }

    /// <summary>
    /// Tells the CPU that the instruction was executed by the listener.
    /// </summary>
    public Action MarkHandled { get; init; }
}
