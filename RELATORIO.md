# Relatório do trabalho: Mercury

Aluno: Francisco das Chagas Sousa Júnior
Disciplina: Arquitetura de Computadores
Repositório: https://github.com/FranciscoCSJunior/Mercury

## 1. O que foi feito

O trabalho pedia duas coisas: adicionar ao simulador as instruções MIPS que faltavam (MFHI, MTHI, LH, SH, LUI e JAL) e separar a FPU da CPU, transformando-a num módulo próprio que se comunica com a CPU por eventos. As duas partes foram concluídas e testadas no Editor do Mercury.

Durante os testes encontrei também dois erros no código original, que corrigi: a instrução MTLO copiava os dados no sentido contrário, e a definição da `mov.fmt` só aceitava `$f0` como registrador de destino.

## 2. Arquivos

Arquivos adicionados:

| Arquivo | Conteúdo |
|---|---|
| `src/Mercury.Engine/Mips/Instructions/Arithmetic/Mfhi.cs` | Formato da MFHI |
| `src/Mercury.Engine/Mips/Instructions/Arithmetic/Mthi.cs` | Formato da MTHI |
| `src/Mercury.Engine/Mips/Instructions/Memory/Lh.cs` | Formato da LH |
| `src/Mercury.Engine/Mips/Instructions/Memory/Sh.cs` | Formato da SH |
| `src/Mercury.Engine/Mips/Instructions/Logical/Lui.cs` | Formato da LUI |
| `src/Mercury.Engine/Mips/Instructions/Branch/Jal.cs` | Formato da JAL |
| `src/Mercury.Engine/Mips/Runtime/Events/UnhandledInstructionEvent.cs` | Evento que a CPU publica quando não executa uma instrução |
| `src/Mercury.Engine/Mips/Runtime/Events/BranchRequestEvent.cs` | Evento com que a FPU pede um desvio à CPU |
| `src/Mercury.Engine/Mips/Runtime/Fpu/MipsFpu.cs` | Módulo da FPU |

Arquivos modificados:

| Arquivo | Mudança |
|---|---|
| `src/Mercury.Engine/Mips/Runtime/Simple/Monocycle.TypeR.cs` | `case` da MFHI e da MTHI; correção da MTLO |
| `src/Mercury.Engine/Mips/Runtime/Simple/Monocycle.TypeI.cs` | `case` da LH, da SH e da LUI |
| `src/Mercury.Engine/Mips/Runtime/Simple/Monocycle.TypeJ.cs` | Execução da JAL |
| `src/Mercury.Engine/Mips/Runtime/Simple/Monocycle.Execute.cs` | Saiu a chamada a `ExecuteTypeF`; a CPU passa a publicar o `UnhandledInstructionEvent` |
| `src/Mercury.Engine/Mips/Runtime/Simple/Monocycle.cs` | A CPU passa a ouvir o `BranchRequestEvent` |
| `src/Mercury.Engine/Mips/Runtime/MipsMachineBuilder.cs` | Método `WithMipsFpu()` |
| `src/Mercury.Editor/Services/ExecuteService.cs` | O Editor monta a máquina com `.WithMipsFpu()` |
| `src/Mercury.Engine/Mips/Instructions/Fpu/Mov.cs` | Removido o `[FormatExact(10,6,0)]` |

Arquivo removido: `src/Mercury.Engine/Mips/Runtime/Simple/Monocycle.TypeF.cs`. O código dele foi para `Fpu/MipsFpu.cs`.

## 3. Instruções novas

Cada instrução nova precisou de duas partes: uma classe que descreve o formato de bits (com os atributos `[FormatExact]` para os bits fixos e `[Field]` para os campos variáveis, que o Source Generator usa para gerar o codificador e o decodificador) e um `case` na CPU com o comportamento. Os valores de opcode e funct foram conferidos com os testes que já existiam no projeto (`TypeRTest.cs`, `TypeITest.cs` e `TypeJTest.cs`).

### MFHI e MTHI

A MFHI copia o registrador especial HI para um registrador comum (`rd = HI`) e a MTHI faz o contrário (`HI = rs`). O HI é onde a `mult` e a `div` guardam parte do resultado.

As duas são do tipo R, com opcode 0. A MFHI tem funct 16 e usa só o campo `rd` (bits 15 a 11); o resto é zero. A MTHI tem funct 17 e usa só o `rs` (bits 25 a 21). Como na MTHI os bits 20 a 6 são todos zero, usei um único `[FormatExact(20,0,17)]` para eles e o funct, como já era feito na `Mtlo`.

Na CPU, o `case Mfhi` grava em `rd` o valor de `MipsGprRegisters.Hi`, e o `case Mthi` grava em `Hi` o conteúdo do registrador `rs`.

### LH e SH

A LH lê 2 bytes da memória e coloca num registrador de 32 bits com extensão de sinal (por exemplo, `0xFFFB` vira `0xFFFFFFFB`, ou seja, -5). É isso que a diferencia da LHU, que preenche com zeros. A SH grava na memória os 16 bits de baixo de um registrador, sem mexer nos bytes vizinhos.

As duas são do tipo I, com os campos `base`, `rt` e `offset`. A LH tem opcode 33 (`100001`) e a SH, opcode 41 (`101001`). No MIPS os loads começam com `100` e os stores com `101`, e os bits do fim indicam o tamanho do acesso, o que ajudou a descobrir os valores.

O `case Lh` segue o da LHU: calcula o endereço, avisa se ele for ímpar (acesso desalinhado), lê 2 bytes e converte. A diferença é que o valor fica como `short`, e a conversão para `int` já faz a extensão de sinal.

O `case Sh` calcula o endereço, verifica o alinhamento, converte o registrador para `short` e grava com `WriteMemory(address, memoryBuffer[..2])`. É importante gravar só os 2 primeiros bytes do buffer: gravando o buffer inteiro, os 2 bytes seguintes da memória seriam sobrescritos.

### LUI

A LUI coloca um valor de 16 bits na metade de cima do registrador e zera a de baixo (`lui $t0, 0x1234` deixa `$t0 = 0x12340000`). Junto com a `ori`, é o que permite carregar constantes de 32 bits, e é a base das pseudo-instruções `li` e `la`.

É do tipo I com opcode 15. O campo `rs` não é usado e deve ser zero, então ficou fixo com `[FormatExact(25,21,0)]`. Na CPU, o resultado é `ZeroExtend(Immediate) << 16`.

### JAL

A JAL é a chamada de função: salva o endereço de retorno em `$ra` e salta para o destino. É do tipo J com opcode 3 (a J tem opcode 2) e um campo de 26 bits com o endereço dividido por 4.

Na CPU, a execução chama o `Link()`, que já existia e grava o endereço de retorno levando em conta o delay slot, e depois calcula o destino como a J faz: os 4 bits de cima do PC atual com `Immediate << 2`. O salto é feito marcando `isExecutingBranch` e `branchAddress`, e não alterando o PC direto, porque é o `ClockAsync` que faz o desvio.

### Teste no Editor

Criei um projeto em branco no Editor (SO Mars) e executei passo a passo o programa abaixo:

```asm
.data
valor: .word 0xAABBCCDD

.text
main:
    lui  $t0, 0x1234
    ori  $t0, $t0, 0x8005   # t0 = 0x12348005
    lui  $s0, 0x1001        # endereço de "valor"
    sh   $t0, 0($s0)
    lh   $t1, 0($s0)
    lhu  $t2, 0($s0)
    mthi $t0
    mfhi $t3
    jal  funcao
    li   $v0, 10
    syscall
funcao:
    addi $t4, $zero, 7
    jr   $ra
```

Resultados:

| Registrador ou memória | Valor obtido | Instrução verificada |
|---|---|---|
| `t0` | `0x12348005` | LUI |
| memória em `0x10010000` | `0x8005CCDD` | SH (os bytes `CCDD` foram mantidos) |
| `t1` | `0xFFFF8005` | LH, com extensão de sinal |
| `t2` | `0x00008005` | LHU, para comparar |
| `t3` | `0x12348005` | MTHI e MFHI |
| `t4` | `0x00000007` | JAL (a função rodou e voltou) |

Todos os valores foram os esperados. Depois acrescentei `mtlo $t0` e `mflo $t5` para testar a correção da MTLO, e o `t5` ficou com `0x12348005`.

## 4. Separação da FPU

### Situação original

A FPU ficava dentro da CPU, no método `ExecuteTypeF` (arquivo `Monocycle.TypeF.cs`, cerca de 380 linhas). O `Execute` tentava as instruções do tipo R, I e J e, por último, as de ponto flutuante. Não havia como montar uma máquina sem FPU ou trocar a FPU sem mexer na CPU.

### Como ficou

Agora a FPU é a classe `MipsFpu`, um módulo como a memória e o sistema operacional, e conversa com a CPU só pelo barramento de eventos:

1. A CPU tenta executar a instrução como tipo R, I ou J.
2. Se não conseguir, publica um `UnhandledInstructionEvent` com a instrução e o endereço dela.
3. A FPU, que está inscrita nesse evento, verifica se a instrução é de ponto flutuante. Se for, executa e marca `Handled = true`. Se não for, não faz nada.
4. A CPU olha o `Handled`. Se estiver marcado, a instrução foi executada. Se não, a CPU publica o `UntreatedInstructionEvent`, como já fazia antes para instruções desconhecidas.

Se a máquina for montada sem a FPU, ninguém responde ao evento e as instruções de ponto flutuante só caem como "não tratadas", sem travar o simulador.

### Problemas encontrados e como resolvi

O primeiro foi a CPU saber se a FPU executou a instrução. A maioria dos eventos do projeto é `readonly struct`, que é copiada quando passa pelo barramento, então uma alteração feita pela FPU não chegaria na CPU. Por isso o `UnhandledInstructionEvent` é uma `class`, e a CPU vê o `Handled` que a FPU alterou.

Também foi preciso garantir que a FPU termine antes de a CPU olhar o `Handled`. O `EventBus` não espera os handlers assíncronos, então a FPU se inscreve com um handler síncrono.

A FPU usa coisas que são da CPU: os registradores `$f`, os registradores inteiros (na `mfc1` e na `mtc1`) e as flags de comparação (gravadas pela `c.eq.s` e lidas pela `bc1t`). A `MipsFpu` recebe no construtor a mesma coleção de registradores e o mesmo vetor de flags da CPU. Num MIPS real o coprocessador 1 também compartilha esse estado com a CPU.

A `bc1t` e a `bc1f` precisam mudar o PC, que é da CPU. Em vez de a FPU alterar o PC, ela publica um `BranchRequestEvent` com o deslocamento, e a CPU chama o `BranchTo` que já existia. Assim o controle do desvio (e do delay slot) continua na CPU.

O acesso à memória (`lwc1`, `swc1`, `ldc1`, `sdc1`) já era feito por eventos e não precisou de mudança.

Para montar a máquina com a FPU, criei o método `WithMipsFpu()` no `MipsMachineBuilder`. Ele precisa ser chamado depois de `WithCpu(...)`, porque pega os registradores e as flags da CPU; se a CPU não tiver sido definida, lança uma exceção. No Editor, o `ExecuteService` passou a chamar `.WithMipsFpu()`.

### Teste no Editor

```asm
.data
a: .float 2.0
b: .float 8.0

.text
main:
    lui   $s0, 0x1001
    lwc1  $f0, 0($s0)        # 2.0
    lwc1  $f2, 4($s0)        # 8.0

    add.s  $f4,  $f0, $f2
    sub.s  $f6,  $f2, $f0
    mul.s  $f8,  $f0, $f2
    div.s  $f10, $f2, $f0
    sqrt.s $f12, $f8
    neg.s  $f14, $f0
    mov.s  $f16, $f2

    mfc1  $t0, $f4
    li    $t5, 0x3F800000    # 1.0
    mtc1  $t5, $f18

    c.lt.s $f0, $f2          # verdadeiro
    bc1t  pulou1
    addi  $t1, $zero, 1      # não deve executar
pulou1:
    addi  $t2, $zero, 2

    c.eq.s $f0, $f2          # falso
    bc1f  pulou2
    addi  $t3, $zero, 3      # não deve executar
pulou2:
    addi  $t4, $zero, 4

    li    $v0, 10
    syscall
```

Resultados:

| Registrador | Valor obtido | Significado |
|---|---|---|
| `f4` | `0x41200000` (10.0) | `add.s` |
| `f6` | `0x40C00000` (6.0) | `sub.s` |
| `f8` | `0x41800000` (16.0) | `mul.s` |
| `f10` | `0x40800000` (4.0) | `div.s` |
| `f12` | `0x40800000` (4.0) | `sqrt.s` |
| `f14` | `0xC0000000` (-2.0) | `neg.s` |
| `f16` | `0x41000000` (8.0) | `mov.s`, depois da correção do `Mov.cs` |
| `f18` | `0x3F800000` (1.0) | `mtc1` |
| `t0` | `0x41200000` | `mfc1` |
| `t1` | `0` | o `bc1t` desviou |
| `t2` | `2` | |
| `t3` | `0` | o `bc1f` desviou |
| `t4` | `4` | |

As contas mostram que a CPU passa as instruções para a FPU, e os valores de `t1` e `t3` mostram que os pedidos de desvio da FPU chegam à CPU.

## 5. Correções extras

### MTLO

O `case Mtlo` original fazia `Registers.Set<MipsGprRegisters>(mtlo.Rs, Registers.Get(MipsGprRegisters.Lo))`, ou seja, copiava o LO para o `rs`. A MTLO deveria fazer o contrário (`LO = rs`). Corrigi para `Registers.Set<MipsGprRegisters>(MipsGprRegisters.Lo, Registers.Get<MipsGprRegisters>(mtlo.Rs))`, igual à MTHI. O teste `TestHiLo` em `ArithmeticBehaviourTest.cs` já esperava esse comportamento.

### Formato da `mov.fmt`

No primeiro teste da FPU, só o `f16` ficou zerado. O `case Mov` era o mesmo do código original, então fui olhar a definição da instrução em `Mov.cs`, que tinha estes dois atributos:

```csharp
[FormatExact(10,6,0)]
...
[Field(10,6)]
public byte Fd { get; set; }
```

O primeiro diz que os bits 10 a 6 são sempre zero, e o segundo diz que esses mesmos bits são o registrador de destino. Pelo formato do MIPS (`17 | fmt | 0 | fs | fd | 6`), o segundo está certo. Com o `FormatExact`, a `mov.s` só era reconhecida quando o destino era `$f0`, e `mov.s $f16, $f2` não era decodificada como `Mov`. Removi a linha do `FormatExact` e, repetindo o teste, o `f16` ficou com `0x41000000`.
