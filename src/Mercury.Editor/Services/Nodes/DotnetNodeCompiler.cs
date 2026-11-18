using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Mercury.Editor.Models.Nodes.DesignTime;
using Mercury.Editor.Models.Nodes.ExecuteTime;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.Extensions.Logging;

namespace Mercury.Editor.Services.Nodes;

public partial class DotnetNodeCompiler : BaseService<DotnetNodeCompiler>, INodeCompiler {
    public NodeCompileType CompileType => NodeCompileType.DotnetManaged;

    public ICompiledDesign CompileDesign(Design design) {
        Stopwatch sw = new();
        sw.Start();
        StringBuilder genCode = new();
        List<SyntaxTree> trees = [];
        Dictionary<DesignBlock, string> blockNames = new();
        trees.AddRange(design.Blocks.Select(block => GetBlockTree(block, blockNames, genCode)));
        trees.Add(GetDesignTree(design, blockNames, out _, genCode));
        // string generatedCode = genCode.ToString();

        string assemblyPath = Path.GetDirectoryName(typeof(object).Assembly.Location) ??
                              throw new Exception("Assembly path not found");
        var namedRefs = new[] {
            "System.Private.CoreLib.dll",
            "System.Console.dll",
            "System.Runtime.dll",
        }.Select(x => MetadataReference.CreateFromFile(Path.Combine(assemblyPath, x)));
        var asmRefs = new[] {
            // typeof(Logger).Assembly
            Assembly.GetExecutingAssembly()
        }.Select(x => MetadataReference.CreateFromFile(x.Location));
        IEnumerable<MetadataReference> references = namedRefs.Concat(asmRefs);

        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: $"Design_{Random.Shared.Next():X8}",
            syntaxTrees: trees,
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        using MemoryStream ms = new();
        EmitResult result = compilation.Emit(ms);
        
        // Logger.LogError("FullSource: {Src}", string.Join("\n", trees.Select(x => x.GetText())));
        if (!result.Success) {
            foreach (Microsoft.CodeAnalysis.Diagnostic diag in result.Diagnostics) {
                Logger.LogError("{Location}: {Id}: {Message}", diag.Location, diag.Id, diag.GetMessage());
            }

            return null!;
        }

        ms.Seek(0, SeekOrigin.Begin);
        BlockLoadContext ctx = new(Assembly.GetExecutingAssembly().Location);
        Assembly asm = ctx.LoadFromStream(ms);
        ms.Seek(0, SeekOrigin.Begin);
        File.WriteAllBytes("./generated.dll", ms.ToArray());
        Logger.LogInformation("Compiled design successfully. Saved to './generated.dll'");

        ctx.Unloading += ctx => Console.WriteLine("Unloading assembly: " + compilation.AssemblyName);
        DotnetCompiledDesign compiledDesign = new(design, asm, ctx);
        sw.Stop();
        Logger.LogInformation("Entire node compilation took {Elapsed}ms", sw.ElapsedMilliseconds);
        return compiledDesign;
    }

    private static SyntaxTree GetBlockTree(DesignBlock designBlock, Dictionary<DesignBlock, string> blockNames,
        StringBuilder? generatedCode = null) {
        StringBuilder inputSb = new();
        inputSb.AppendLine("    public struct __InputData__ {");
        foreach (IoItem input in designBlock.Inputs) {
            inputSb.Append("        public ");
            inputSb.Append(GetPortType(input));
            inputSb.Append(' ');
            inputSb.Append(input.Name);
            inputSb.AppendLine(";");
        }

        inputSb.AppendLine("    }");

        StringBuilder outputSb = new();
        outputSb.AppendLine("    public struct __OutputData__ {");
        foreach (IoItem output in designBlock.Outputs) {
            outputSb.Append("        public ");
            outputSb.Append(GetPortType(output));
            outputSb.Append(' ');
            outputSb.Append(output.Name);
            outputSb.AppendLine(";");
        }

        outputSb.AppendLine("    }");

        string name = $"{designBlock.Name}_{Random.Shared.Next():X8}";
        blockNames[designBlock] = name;

        string code =
            $$"""
              public class {{name}} {
              {{inputSb}}
              {{outputSb}}
                  public __InputData__ input = new();
                  public __OutputData__ output = new();
                  public __InputData__ uncommited = new();
                  private void Log<T>(T o) => logCallback(o);
                  public global::System.Action<object> logCallback;
                  public void Compute() {
                      {{designBlock.Source}}
                  }
              {{(!designBlock.IsBarrier ? "" :
                  """
                      public void Commit(){
                          input = uncommited;
                          uncommited = default;
                      }
                  """)}}
              }
              """;

        generatedCode?.AppendLine(code);
        
        SyntaxTree tree = CSharpSyntaxTree.ParseText(code);

        CastSyntaxRewriter rewriter = new(designBlock.Outputs.Select(x => (x.Name, GetPortType(x))).ToDictionary());
        SyntaxNode newRoot = rewriter.Visit(tree.GetRoot());
        tree = CSharpSyntaxTree.Create((CSharpSyntaxNode)newRoot,(CSharpParseOptions)tree.Options);
        return tree;
    }

    private static SyntaxTree GetDesignTree(Design design, Dictionary<DesignBlock, string> blockNames,
        out string designName, StringBuilder? generatedCode = null) {
        StringBuilder sb = new();

        List<DesignBlock> topo = GetTopologicalOrder(design);

        designName = $"CompiledDesign_{Random.Shared.Next():X8}";
        sb.AppendLine($"public class {designName} {{");
        foreach (DesignBlock block in design.Blocks) {
            // instantiate blocks
            sb.AppendLine($"    public readonly {blockNames[block]} {block.Name} = new();");
        }

        // tick method
        sb.AppendLine("    public void Tick() {");

        // barriers
        sb.AppendLine("        // compute barriers");
        foreach (DesignBlock barrier in design.Blocks.Where(b => b.IsBarrier)) {
            sb.AppendLine($"        {barrier.Name}.Compute();");
        }

        // combinacional
        Dictionary<Connection, bool> computed = design.Connections.ToDictionary(x => x, _ => false);
        sb.AppendLine("        // compute combinational logic");
        foreach (DesignBlock block in topo) {
            if (block.IsBarrier) {
                continue;
            }

            foreach (Connection incoming in design.Connections.Where(x => x.End == block)) {
                if (computed[incoming]) {
                    continue;
                }

                computed[incoming] = true;
                sb.AppendLine(
                    $"        {incoming.End.Name}.{(incoming.End.IsBarrier ? "uncommited" : "input")}.{incoming.End.Inputs[incoming.EndInputIndex].Name} " +
                    $"= {incoming.Start.Name}.output.{incoming.Start.Outputs[incoming.StartOutputIndex].Name};"
                );
            }

            sb.AppendLine($"        {block.Name}.Compute();");
            foreach (Connection outgoing in design.Connections.Where(x => x.Start == block)) {
                if (computed[outgoing]) {
                    continue;
                }

                computed[outgoing] = true;

                sb.AppendLine(
                    $"        {outgoing.End.Name}.{(outgoing.End.IsBarrier ? "uncommited" : "input")}.{outgoing.End.Inputs[outgoing.EndInputIndex].Name} " +
                    $"= {outgoing.Start.Name}.output.{outgoing.Start.Outputs[outgoing.StartOutputIndex].Name};"
                );
            }
        }

        sb.AppendLine("        // commit barriers");
        foreach (DesignBlock barrier in design.Blocks.Where(b => b.IsBarrier)) {
            sb.AppendLine($"        {barrier.Name}.Commit();");
        }

        sb.AppendLine("    }");

        sb.AppendLine("}");
        generatedCode?.AppendLine(sb.ToString());
        return CSharpSyntaxTree.ParseText(sb.ToString());
    }

    private static List<DesignBlock> GetTopologicalOrder(Design design) {
        Dictionary<DesignBlock, List<DesignBlock>> adjacency = new();
        Dictionary<DesignBlock, int> inDegree = new();
        // build graph
        foreach (DesignBlock block in design.Blocks) {
            adjacency[block] = [];
            inDegree[block] = 0;
        }

        foreach (Connection conn in design.Connections) {
            if (conn.Start.IsBarrier) continue;
            adjacency[conn.Start].Add(conn.End);
            inDegree[conn.End]++;
        }

        // topological sort
        Queue<DesignBlock> queue = new(
            design.Blocks.Where(b => !b.IsBarrier && inDegree[b] == 0)
        );

        List<DesignBlock> topo = [];

        while (queue.Count > 0) {
            DesignBlock b = queue.Dequeue();
            topo.Add(b);

            foreach (DesignBlock next in adjacency[b]) {
                inDegree[next]--;
                if (inDegree[next] == 0)
                    queue.Enqueue(next);
            }
        }

        if (topo.Count != design.Blocks.Count) {
            throw new Exception("Ciclo combinacional detectado no design");
        }

        // Console.WriteLine("Topological order: ");
        // foreach (DesignBlock block in topo) {
        //     Console.WriteLine("\t- " + block.Name);
        // }

        return topo;
    }

    public List<Diagnostic> Validate(Design design) {
        List<Diagnostic> diags = [];

        // size and signedness compatibility
        foreach (Connection conn in design.Connections) {
            var start = conn.Start.Outputs[conn.StartOutputIndex];
            var end = conn.End.Inputs[conn.EndInputIndex];
            if (start.Signed != end.Signed || start.Size != end.Size) {
                diags.Add(new Diagnostic(DiagnosticType.ConnectionBetweenTwoSizes, null, [start, end], [conn]));
            }
        }

        // max 1 input for each output
        foreach (var block in design.Blocks) {
            foreach (IoItem input in block.Inputs) {
                List<Connection> conns = design.Connections
                    .Where(c => c.End == block && c.EndInputIndex == block.Inputs.IndexOf(input))
                    .ToList();
                if (conns.Count > 1) {
                    diags.Add(new Diagnostic(DiagnosticType.MultiDrivenInput, null,
                        [input, .. conns.Select(x => x.Start.Outputs[x.StartOutputIndex])], [.. conns]));
                }
            }
        }

        // cant have duplicate block names
        if (design.Blocks.Select(b => b.Name).Distinct().Count() != design.Blocks.Count) {
            foreach (DesignBlock block in design.Blocks) {
                string name = block.Name;
                IEnumerable<DesignBlock> blocks = design.Blocks.Where(x => x != block && x.Name == name);
                diags.Add(new Diagnostic(DiagnosticType.DuplicatedBlockName, [block, .. blocks], null, null));
            }
        }

        // each block must have unique ios
        foreach (var block in design.Blocks) {
            // inputs
            if (block.Inputs.Select(i => i.Name).Distinct().Count() != block.Inputs.Count) {
                foreach (IoItem input in block.Inputs) {
                    string name = input.Name;
                    IEnumerable<IoItem> inputs = block.Inputs.Where(x => x != input && x.Name == name);
                    diags.Add(new Diagnostic(DiagnosticType.DuplicateInputName, null, [input, .. inputs], null));
                }
            }

            // outputs
            if (block.Outputs.Select(i => i.Name).Distinct().Count() != block.Outputs.Count) {
                foreach (IoItem output in block.Outputs) {
                    string name = output.Name;
                    IEnumerable<IoItem> outputs = block.Outputs.Where(x => x != output && x.Name == name);
                    diags.Add(new Diagnostic(DiagnosticType.DuplicateOutputName, null, [output, .. outputs], null));
                }
            }
        }

        // each block must have valid names(identifier rules)
        foreach (DesignBlock block in design.Blocks) {
            Regex regex = IdRegex();
            if (!regex.IsMatch(block.Name)) {
                diags.Add(new Diagnostic(DiagnosticType.InvalidBlockName, [block], null, null));
            }

            if (block.Inputs.Any(input => !regex.IsMatch(input.Name))) {
                foreach (IoItem input in block.Inputs) {
                    if (regex.IsMatch(input.Name)) {
                        continue;
                    }

                    diags.Add(new Diagnostic(DiagnosticType.InvalidInputName, null, [input], null));
                }
            }

            if (block.Outputs.Any(output => !regex.IsMatch(output.Name))) {
                foreach (IoItem output in block.Outputs) {
                    if (regex.IsMatch(output.Name)) {
                        continue;
                    }

                    diags.Add(new Diagnostic(DiagnosticType.InvalidOutputName, null, [output], null));
                }
            }
        }

        return diags;
    }

    private static string GetPortType(IoItem item) {
        switch (item.Size) {
            case <= 8:
                return item.Signed ? "sbyte" : "byte";
                break;
            case <= 16:
                return item.Signed ? "short" : "ushort";
                break;
            case <= 32:
                return item.Signed ? "int" : "uint";
                break;
            case <= 64:
                return item.Signed ? "long" : "ulong";
                break;
            default:
                throw new Exception("Input size too large");
        }
    }

    [GeneratedRegex("^[_A-Za-z][_A-Za-z0-9]*$")]
    private static partial Regex IdRegex();

    private class CastSyntaxRewriter : CSharpSyntaxRewriter {
        public readonly Dictionary<string, string> OutputTypes;

        struct Input {
            public sbyte Input_1;
        }

        private Input input;
        
        public CastSyntaxRewriter(Dictionary<string, string> outputTypes) {
            OutputTypes = outputTypes;

            input.Input_1 = 5;
        }

        public override SyntaxNode? VisitMethodDeclaration(MethodDeclarationSyntax node) {
            string name = node.Identifier.ToString();
            if (name != "Compute") {
                return node;
            }
            return base.VisitMethodDeclaration(node);
        }

        public override SyntaxNode? VisitAssignmentExpression(AssignmentExpressionSyntax node) {
            node = (AssignmentExpressionSyntax)base.VisitAssignmentExpression(node)!;

            // check if is in format output.port
            if (node.Left is not MemberAccessExpressionSyntax memberAccess) {
                return node;
            }
            
            // check OUTPUT.port
            if (memberAccess.Expression is not IdentifierNameSyntax idLeft) {
                return node;
            }
            if (idLeft.Identifier.ToString() != "output") {
                return node;
            }

            // get output.PORT
            if (memberAccess.Name is not IdentifierNameSyntax idRight) {
                return node;
            }
            string outputPort = idRight.Identifier.ToString();
            if (!OutputTypes.TryGetValue(outputPort, out string? typeName)) {
                throw new Exception($"OutputType didn't have type of port {outputPort}");
            }
            
            CastExpressionSyntax cast = SyntaxFactory.CastExpression(
                SyntaxFactory.ParseTypeName(typeName),
                SyntaxFactory.ParenthesizedExpression(node.Right));

            return node.WithRight(cast);

            return node;
        }
    }
}