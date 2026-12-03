# Relatório de mudanças: trabalho Mercury

**Aluno:** _(preencher)_
**Disciplina:** Arquitetura de Computadores
**Repositório:** https://github.com/FranciscoCSJunior/Mercury

---

## Progresso

| Tarefa | Situação |
|---|---|
| MFHI | ✅ Concluída |
| MTHI | ✅ Concluída |
| LH | ✅ Concluída |
| SH | ✅ Concluída |
| LUI | ✅ Concluída |
| JAL | ✅ Concluída |
| Separar a FPU em um módulo | ⏳ Pendente |
| _Extra:_ correção do bug na MTLO | ✅ Concluída |

---

## Resumo dos arquivos

### Adicionados
| Arquivo | Descrição |
|---|---|
| `src/Mercury.Engine/Mips/Instructions/Arithmetic/Mfhi.cs` | Definição do formato da instrução MFHI |
| `src/Mercury.Engine/Mips/Instructions/Arithmetic/Mthi.cs` | Definição do formato da instrução MTHI |
| `src/Mercury.Engine/Mips/Instructions/Memory/Lh.cs` | Definição do formato da instrução LH |
| `src/Mercury.Engine/Mips/Instructions/Memory/Sh.cs` | Definição do formato da instrução SH |
| `src/Mercury.Engine/Mips/Instructions/Logical/Lui.cs` | Definição do formato da instrução LUI |
| `src/Mercury.Engine/Mips/Instructions/Branch/Jal.cs` | Definição do formato da instrução JAL |

### Modificados
| Arquivo | Descrição |
|---|---|
| `src/Mercury.Engine/Mips/Runtime/Simple/Monocycle.TypeR.cs` | Adicionados o `case Mfhi` e o `case Mthi` (execução da MFHI e da MTHI); corrigido o `case Mtlo` (extra) |
| `src/Mercury.Engine/Mips/Runtime/Simple/Monocycle.TypeI.cs` | Adicionados o `case Lh`, o `case Sh` e o `case Lui` (execução da LH, da SH e da LUI) |
| `src/Mercury.Engine/Mips/Runtime/Simple/Monocycle.TypeJ.cs` | Adicionado o tratamento da `Jal` (execução da JAL) |

---

## Detalhes por instrução

### MFHI (Move From HI)

**Semântica:** `rd ← HI`. Copia o registrador especial `HI` (onde `mult`/`div` guardam parte do resultado) para um registrador de propósito geral.

**Formato (tipo R):**

| Campo | Bits | Valor |
|---|---|---|
| opcode | 31–26 | 0 |
| rs | 25–21 | 0 |
| rt | 20–16 | 0 |
| rd | 15–11 | variável |
| shamt | 10–6 | 0 |
| funct | 5–0 | 16 (`0x10`) |

**Arquivos:**
- `Mfhi.cs` (novo): classe `Mfhi` com `[FormatExact]` para os bits fixos (31–16, 10–6 e funct = 16) e `[Field(15,11)]` para o `Rd`. Segue o mesmo padrão da `Mflo`, mudando só o funct (18 → 16).
- `Monocycle.TypeR.cs` (modificado): novo `case Mfhi`, que grava em `Rd` o valor de `MipsGprRegisters.Hi`.

**Verificação:** o projeto `Mercury.Engine` compila sem erros. Os valores do formato batem com os testes existentes em `Mercury.Engine.Test/Mips/Assembly/TypeRTest.cs` (`MfhiAssembly`/`MfhiDisassembly`).

### MTHI (Move To HI)

**Semântica:** `HI ← rs`. Copia o conteúdo de um registrador de propósito geral para o registrador especial `HI`.

**Formato (tipo R):**

| Campo | Bits | Valor |
|---|---|---|
| opcode | 31–26 | 0 |
| rs | 25–21 | variável |
| rt, rd, shamt | 20–6 | 0 |
| funct | 5–0 | 17 (`0x11`) |

**Arquivos:**
- `Mthi.cs` (novo): classe `Mthi` com `[FormatExact(31,26,0)]` para o opcode, `[FormatExact(20,0,17)]` para os bits 20–0 (como os bits 20–6 são zero, o valor desse intervalo é o próprio funct) e `[Field(25,21)]` para o `Rs`. Segue o padrão da `Mtlo`, com funct 17 no lugar de 19.
- `Monocycle.TypeR.cs` (modificado): novo `case Mthi`, que grava em `MipsGprRegisters.Hi` o conteúdo do registrador `Rs` (`Registers.Get<MipsGprRegisters>(mthi.Rs)`).

**Verificação:** o projeto `Mercury.Engine` compila sem erros. Os valores do formato batem com os testes em `TypeRTest.cs` (`MthiAssembly`/`MthiDisassembly`, ex.: `mthi $ra` → `0x03E00011`).

### LH (Load Halfword)

**Semântica:** `rt ← SignExtend(Mem[base + offset], 16 bits)`. Lê meia palavra (2 bytes) da memória e grava num registrador de 32 bits com **extensão de sinal**: o bit 15 é replicado nos 16 bits superiores (ex.: `0xFFFB` vira `0xFFFFFFFB` = -5). É o que a diferencia da `LHU`, que estende com zeros (`0xFFFB` vira `0x0000FFFB` = 65531).

**Formato (tipo I):**

| Campo | Bits | Valor |
|---|---|---|
| opcode | 31–26 | 33 (`100001`) |
| base | 25–21 | variável |
| rt | 20–16 | variável |
| offset | 15–0 | variável (com sinal) |

**Arquivos:**
- `Lh.cs` (novo): classe `Lh` com `[FormatExact(31,26,33)]` e os campos `Base`, `Rt` e `Offset` (`short`). Mesmo formato da `Lhu`, que tem opcode 37 (`100101`); as duas diferem só em um bit.
- `Monocycle.TypeI.cs` (modificado): novo `case Lh`. Calcula o endereço (`Base + Offset`), publica `UnalignedMemoryAccessEvent` se o endereço for ímpar, lê 2 bytes com `ReadMemory` e converte com `BytesToInt16`. Como o resultado é mantido como `short` (com sinal), a conversão implícita para `int` no `Registers.Set` faz a extensão de sinal. Na `Lhu`, o valor é convertido para `ushort`, o que resulta em extensão por zero.

**Verificação:** o projeto `Mercury.Engine` compila sem erros. O opcode bate com os testes em `TypeITest.cs` (`LhAssembly`/`LhDisassembly`, ex.: `0x8561000F`).

### SH (Store Halfword)

**Semântica:** `Mem[base + offset] ← rt[15..0]`. Grava os 16 bits menos significativos do registrador `rt` na memória (2 bytes). Os bytes vizinhos não são alterados.

**Formato (tipo I):**

| Campo | Bits | Valor |
|---|---|---|
| opcode | 31–26 | 41 (`101001`) |
| base | 25–21 | variável |
| rt | 20–16 | variável |
| offset | 15–0 | variável (com sinal) |

O opcode segue o padrão do MIPS para acessos à memória: loads começam com `100` e stores com `101`, e os bits finais indicam o tamanho (`00` = byte, `01` = meia palavra, `11` = palavra). LH = `100001` (33), SH = `101001` (41).

**Arquivos:**
- `Sh.cs` (novo): classe `Sh` com `[FormatExact(31,26,41)]` e os campos `Base`, `Rt` e `Offset`. Mesmo formato do `Sb` (opcode 40).
- `Monocycle.TypeI.cs` (modificado): novo `case Sh`. Calcula o endereço (`Base + Offset`), publica `UnalignedMemoryAccessEvent` se o endereço for ímpar (`(address & 0b1) != 0`), converte o conteúdo de `rt` para 16 bits com um cast (descartando os 16 bits superiores), transforma em bytes com o helper `Int16ToBytes` (já existente em `Monocycle.Helpers.cs`, respeitando a endianness) e grava só 2 bytes com `WriteMemory(address, memoryBuffer[..2])`.

**Cuidado observado:** gravar o buffer inteiro (`memoryBuffer`, 4 bytes) sobrescreveria os 2 bytes seguintes da memória com o conteúdo residual do buffer. Por isso a gravação usa explicitamente `memoryBuffer[..2]`.

**Verificação:** o projeto `Mercury.Engine` compila sem erros. O opcode bate com os testes em `TypeITest.cs` (`ShAssembly`/`ShDisassembly`, ex.: `0xA561000F`).

### LUI (Load Upper Immediate)

**Semântica:** `rt ← immediate << 16`. Coloca o imediato de 16 bits na metade superior do registrador e zera a metade inferior (ex.: `lui $t0, 0x1234` → `$t0 = 0x12340000`). Junto com a `ori`, é usada para carregar constantes de 32 bits (é a base das pseudo-instruções `li` e `la`).

**Formato (tipo I):**

| Campo | Bits | Valor |
|---|---|---|
| opcode | 31–26 | 15 (`001111`) |
| rs | 25–21 | 0 (não usado) |
| rt | 20–16 | variável |
| immediate | 15–0 | variável |

**Arquivos:**
- `Lui.cs` (novo): classe `Lui` com `[FormatExact(31,26,15)]` para o opcode, `[FormatExact(25,21,0)]` para o `rs` (sempre zero, sem propriedade correspondente) e os campos `Rt` e `Immediate`. Diferente da `Ori`, que usa o `rs` como operando. Fixar o `rs` em zero faz com que padrões com `rs ≠ 0`, que não são uma `lui` válida, não sejam reconhecidos como LUI.
- `Monocycle.TypeI.cs` (modificado): novo `case Lui`, que grava em `Rt` o valor `ZeroExtend(Immediate) << 16`. O `ZeroExtend` (helper já existente) converte o imediato para `int` sem extensão de sinal, e o deslocamento de 16 bits leva-o para a metade superior. Para imediatos ≥ `0x8000` o resultado é negativo como `int` (ex.: `0x80000000`), o que é o comportamento esperado em 32 bits.

**Verificação:** o projeto `Mercury.Engine` compila sem erros. O formato bate com os testes em `TypeITest.cs` (`LuiAssembly`/`LuiDisassembly`, ex.: `0x3C01000F`).

### JAL (Jump And Link)

**Semântica:** `$ra ← PC + 4` (ou `PC + 8` com branch delay slot) e `PC ← PC[31..28] | (target << 2)`. É a chamada de função do MIPS: salva o endereço de retorno em `$ra` e salta para o destino. O retorno é feito com `jr $ra`.

**Formato (tipo J):**

| Campo | Bits | Valor |
|---|---|---|
| opcode | 31–26 | 3 (`000011`) |
| target | 25–0 | variável (endereço ÷ 4) |

Difere da `J` (opcode 2, `000010`) apenas no último bit do opcode.

**Arquivos:**
- `Jal.cs` (novo): classe `Jal` com `[FormatExact(31,26,3)]` e o campo `[Field(25,0)] int Immediate`. Mesmo formato da `J`, incluindo os dois `ToString()` (um deles recebe os bits altos do PC para exibir o endereço completo).
- `Monocycle.TypeJ.cs` (modificado): novo `if (instruction is Jal jal)` em `ExecuteTypeJ`. Chama o helper já existente `Link()` (de `Monocycle.Helpers.cs`), que grava em `$ra` o endereço de retorno levando em conta a configuração `UseBranchDelaySlot`, e depois calcula o destino como a `J`: os 4 bits superiores do PC atual combinados com `Immediate << 2`. O salto não altera o PC diretamente: marca `isExecutingBranch = true` e preenche `branchAddress`, e o `ClockAsync` efetua o desvio (o que permite simular o delay slot).

**Verificação:** o projeto `Mercury.Engine` compila sem erros. O formato bate com os testes em `TypeJTest.cs` (`JalAssembly`/`JalDisassembly`, ex.: `jal 0x0040001C` → `0x0C100007`).

---

## Teste de execução no Editor

Além de conferir o formato de bits com os valores dos testes existentes, as instruções foram executadas passo a passo no Editor do Mercury com o programa abaixo (projeto criado em branco, SO Mars, MIPS big-endian):

```asm
.data
valor: .word 0xAABBCCDD     # 4 bytes conhecidos em 0x10010000

.text
main:
    lui  $t0, 0x1234        # $t0 = 0x12340000
    ori  $t0, $t0, 0x8005   # $t0 = 0x12348005
    lui  $s0, 0x1001        # $s0 = 0x10010000 (endereço de "valor")
    sh   $t0, 0($s0)        # grava só 0x8005 nos 2 primeiros bytes
    lh   $t1, 0($s0)        # $t1 = 0xFFFF8005 (sinal estendido)
    lhu  $t2, 0($s0)        # $t2 = 0x00008005 (sem sinal, para comparar)
    mthi $t0                # HI  = 0x12348005
    mfhi $t3                # $t3 = 0x12348005
    jal  funcao             # $ra = endereço de retorno
    li   $v0, 10            # sair
    syscall
funcao:
    addi $t4, $zero, 7      # $t4 = 7 (prova que a função rodou)
    jr   $ra
```

**Resultados (todos conforme o esperado):**

| Verificação | Esperado | Obtido | Instrução testada |
|---|---|---|---|
| `t0` | `0x12348005` | `0x12348005` ✅ | LUI |
| Memória em `0x10010000` | `0x8005CCDD` | `0x8005CCDD` ✅ | SH (os bytes vizinhos `CCDD` foram preservados) |
| `t1` | `0xFFFF8005` | `0xFFFF8005` ✅ | LH (extensão de sinal) |
| `t2` | `0x00008005` | `0x00008005` ✅ | LHU (comparação) |
| `t3` | `0x12348005` | `0x12348005` ✅ | MTHI + MFHI |
| `t4` | `0x00000007` | `0x00000007` ✅ | JAL (a função foi executada e retornou com `jr $ra`) |

A correção da MTLO foi testada em seguida, acrescentando `mtlo $t0` e `mflo $t5` ao programa: `t5 = 0x12348005` ✅ (o valor de `t0` foi copiado para o `LO` e lido de volta, e o `t0` não foi sobrescrito).

---

## Observações sobre o código original

- **Testes de comportamento não compilam:** `ArithmeticBehaviourTest.cs` e `SystemBehaviourTest.cs` chamam `MipsMachineBuilder.WithAnonymousOs()`, que não existe no Engine. Por isso o projeto `Mercury.Engine.Test` inteiro não compila, independentemente das instruções novas.
- **`case Sw` em `Monocycle.TypeI.cs`:** ao publicar `UnalignedMemoryAccessEvent`, usa `AccessSize = 2`, mas uma palavra tem 4 bytes. Provável erro de cópia (não corrigido).
- **`case Jalr` em `Monocycle.TypeR.cs` (a confirmar):** grava em `rd` o valor atual do PC (endereço da própria `jalr`) em vez do endereço de retorno (`PC + 4`/`PC + 8`, como faz o helper `Link()`), e altera o PC diretamente em vez de usar o mecanismo de branch (`isExecutingBranch`/`branchAddress`). Como o `ClockAsync` soma 4 ao PC depois de instruções sem branch, o salto iria para `rs + 4` e não para `rs`. Não corrigido.
- **Editor: projetos criados a partir de um modelo não executam.** Em `ProjectService.cs`, `CreateProjectAsync` (projeto em branco) chama `AddDefaultModules`, que adiciona os módulos de CPU e memória, mas `CreateProjectFromTemplateAsync` não chama. O projeto fica com `<Modules />` vazio e, ao executar, `ExecuteService.LoadProgram()` (linha 69) lança `InvalidOperationException: Sequence contains no elements` no `.First()` e o Editor fecha. Contorno usado nos testes: criar o projeto em branco. Não corrigido.
- **Editor: o RAM Viewer não atualiza os valores após uma escrita.** Em `RamViewModel.cs`, o handler de `MemoryWriteEvent` (`MemoryAccessed`) só destaca a linha acessada; os valores só são relidos quando a página muda (`PopulateRam()`). Durante o teste, depois do `sh` a tela continuou mostrando `0xAABBCCDD` até a página ser trocada e voltar, e então mostrou `0x8005CCDD`. Não corrigido.
- **`MipsMachineBuilder.WithMipsMonocycle()`:** cria duas instâncias de `Monocycle` (`cpu = new Monocycle();` e `Modules.Add(new Monocycle());`). Possível bug, a investigar.
- **Bug no `case Mtlo` em `Monocycle.TypeR.cs` (corrigido, extra):** o código original fazia `Registers.Set<MipsGprRegisters>(mtlo.Rs, Registers.Get(MipsGprRegisters.Lo))`, ou seja, `rs ← LO`. É o sentido inverso da definição do MIPS (`LO ← rs`): a instrução sobrescrevia o registrador `rs` em vez de alterar o `LO`. Foi corrigido para `Registers.Set<MipsGprRegisters>(MipsGprRegisters.Lo, Registers.Get<MipsGprRegisters>(mtlo.Rs))`, no mesmo padrão da MTHI. O teste `TestHiLo` em `ArithmeticBehaviourTest.cs` já esperava esse comportamento (`mtlo $t1` seguido de `mflo $t3` e `beq $t1, $t3`).
