using Mercury.Engine.Common;
using Mercury.Engine.Mips.Instructions;
using Mercury.Engine.Mips.Runtime.Events;

namespace Mercury.Engine.Mips.Runtime.Simple;

public partial class Monocycle {
    private async ValueTask Execute(IInstruction instruction) {
        if (await ExecuteTypeR(instruction)) {
            return;
        }

        if (await ExecuteTypeI(instruction)) {
            return;
        }

        if (ExecuteTypeJ(instruction)) {
            return;
        }

        if (instruction is Nop) {
            return;
        }
        
        bool handled = false;

        await eventBus.PublishAsync(new UnrecognizedInstructionEvent {
            Instruction = instruction, 
            Address = (ulong)Registers.Get(MipsGprRegisters.Pc), 
            Word = (uint)BytesToInt32(instructionBuffer.Span), 
            Registers = Registers, 
            BranchTo = BranchTo, 
            MarkHandled = () => handled = true
        });
        
        if (handled){
            return;
        }

        eventBus.Publish(new UntreatedInstructionEvent {
            Address = (ulong)Registers.Get(MipsGprRegisters.Pc),
            Word = BitConverter.ToUInt32(instructionBuffer.Span),
            Description = instruction.ToString()
        });
    }
    
    private Task InvokeSignal(SignalExceptionEventArgs e) {
        return SignalException is null ? Task.CompletedTask : SignalException.Invoke(e);
    }
}