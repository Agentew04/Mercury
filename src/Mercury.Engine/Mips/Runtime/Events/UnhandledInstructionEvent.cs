using Mercury.Engine.Common;
using Mercury.Engine.Mips.Instructions;
using Mercury.Engine.Mips.Runtime;
using Mercury.Engine.Mips.Runtime.Events;
using Microsoft.Win32;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Mercury.Engine.Mips.Runtime.Events
{
    public class UnhandledInstructionEvent
    {
        public ulong InstructionAddress { get; init; }
        public required IInstruction Instruction { get; init; }
        public bool Handled { get; set; }
       
    }
}
