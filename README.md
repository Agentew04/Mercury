# Mercury

## What is Mercury?

Mercury is an extensible and modular framework for instruction-accurate computer simulation.
It uses C# as a Domain Specific Language (DSL) to describe an ISA's architectural details and instructions.

With Mercury, a wide range of ISAs<sup>*</sup> can be described once and reused across machines built from
independent modules, which keeps the effort of adding execution support for a new ISA to a minimum.
Mercury also provides an adaptive GUI with an embedded IDE that coordinates the compilation, loading and
execution flow of programs.

<sup>*</sup>Currently only fixed width instructions are supported. (i.e. MIPS, Arm, etc.). One ISA **can** have
different instruction sizes (i.e. RISC-V compressed, Arm Thumb).

> [!NOTE]
> This project is product of my graduation thesis. Available [here](https://repositorio.ufsm.br/bitstream/handle/1/37299/Appelt_Rodrigo_2025_TCC.pdf).

## How Does It Work?

Mercury is split into parts with well-defined responsibilities, used in the following order:

1. **ISA Definition:** architectures, register groups and instructions are declared in C# through attributes
(`[Architecture]`, `[Register]`, `[Instruction]`, `[FormatExact]` and `[Field]`). Source generators turn those
declarations into register collections, the instruction pool, the text parser and the assembler/disassembler,
so the ISA description stays declarative.
2. **CPU Implementation:** the behaviour of each instruction is written once, in a CPU module implementing
`ICpuModule` that reacts to clock events. Instruction extensions can add whole instruction families (e.g. SIMD)
on top of an existing CPU.
3. **Machine Assembly:** a `MachineBuilder` composes CPU, memory, syscall provider and peripherals into a `Machine`.
Modules do not reference each other directly: they communicate through a typed publish/subscribe event bus, and an
address decoder routes memory accesses to the device mapped at that range (e.g. a framebuffer), so adding a
peripheral requires no changes to the CPU.
4. **Execution Analysis:** modules describe their own configurable properties, which the GUI turns into settings
forms; from those settings it builds the machine, compiles and links programs, and runs them step by step while
exposing registers, memory, output and per-instruction side effects. The GUI also includes an experimental
node-based view for sketching hardware blocks and connections, compiled to C# at runtime.

## Modules

There are a variety of pre-implemented modules that can be used:
1. A MIPS-I CPU module with optional branch delay slot simulation.
2. Optimized RAM module (complete 64-bit address), can save state to disk
3. MIPS Syscall Provider: has most syscalls supported by MARS (and by extension SPIM)

## GUI Application

The GUI application (referred as Editor) is a cross-platform user-friendly interface that
hosts an embedded IDE so the user can create its own programs in an immersive way. Also,
it automates some processes, such as compilation, assembling, linking and loading. 
In addition, it abstracts details from the underlying framework, selecting different modules 
based on current project settings. Finally, it exposes a view for the user to execute 
the programs it has created and analyze program behaviour.

![Printscreen showing the coding interface of Mercury](docs/images/code-view.png)
![Printscreen showing the execution interface of Mercury](docs/images/execute-view.png)

## Installation

Access the [Releases page](https://github.com/Agentew04/Mercury/releases) and download
the respective package:
* **Windows:** download the file `MercurySetup_VERSION_Windows.exe` to install. Subsequent 
updates are handled automatically by the application. 
  * For Portable installations, download `Mercury-VERSION.rar` and extract it to the desired folder. 
* **Linux:** download the file `MercurySetup_VERSION_Ubuntu.deb` to install