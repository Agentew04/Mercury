using Mercury.Engine.Common;
using Mercury.Engine.Generators.Instruction;

namespace Mercury.Engine.Mips.Instructions;

[Instruction]
[FormatExact(31,26,3)]
public partial class Jal : IInstruction {

    [Field(25,0)]
    public int Immediate { get; set; }

    internal uint GetTargetAddress(uint pc) =>
        (unchecked(pc + 4) & 0xF000_0000u) | ((uint)Immediate << 2);

    public override string ToString() => ToString(0);

    public string ToString(uint pc) => $"jal 0x{GetTargetAddress(pc):X7}";
}
