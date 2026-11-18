using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using Mercury.Editor.Models.Nodes.DesignTime;

namespace Mercury.Editor.Models.Nodes.ExecuteTime;

#pragma warning disable IL2026
#pragma warning disable IL2070
#pragma warning disable IL2072
#pragma warning disable IL2075

public class DotnetCompiledDesign : ICompiledDesign {

    private record RuntimeBlock(object Instance, FieldInfo InputField, FieldInfo OutputField);
    private object instance;
    private MethodInfo tick;
    private Dictionary<DesignBlock, RuntimeBlock> blocks = [];
    private BlockLoadContext ctx;
    
    public WeakReference Context { get; private set; }
    
    public DotnetCompiledDesign(Design design, Assembly asm, BlockLoadContext ctx) {
        this.ctx = ctx;
        Context = new WeakReference(ctx);
        TypeInfo type = asm.DefinedTypes.First(x => x.DeclaredMethods.Any(y => y.Name == "Tick"));
        instance = Activator.CreateInstance(type) ?? throw new Exception("No constructor found");
        MethodInfo? tickMethod = type.GetMethod("Tick");
        tick = tickMethod ?? throw new Exception("No tick method found");

        foreach (DesignBlock block in design.Blocks) {
            FieldInfo blockField = type.GetField(block.Name, BindingFlags.Instance | BindingFlags.Public)
                                   ?? throw new Exception($"Field {block.Name} not found");
            Type blockType = blockField.FieldType;
            FieldInfo inputField = blockType.GetField("input", BindingFlags.Instance | BindingFlags.Public)
                                   ?? throw new Exception($"Field input on {blockType.Name} not found");
            FieldInfo outputField = blockType.GetField("output", BindingFlags.Instance | BindingFlags.Public)
                                    ?? throw new Exception($"Field output on {blockType.Name} not found");

            FieldInfo logCallbackField = blockType.GetField("logCallback", BindingFlags.Instance | BindingFlags.Public)
                                          ?? throw new Exception($"Field logCallback on {blockType.Name} not found");
            object blockInstance = blockField.GetValue(instance)!;
            blocks[block] = new RuntimeBlock(blockInstance, inputField, outputField);
            logCallbackField.SetValue(blockInstance, (Action<object>)(o =>
            {
                Log(block, o);
            }));
        }
    }
    
    public void Clock() => tick.Invoke(instance, []);

    public T GetInputValue<T>(DesignBlock block, IoItem item) {
        (object blockInstance, FieldInfo inputField, _) = blocks[block];
        object inputStruct = inputField.GetValue(blockInstance)!;
        return (T)inputField.FieldType.GetField(item.Name)!.GetValue(inputStruct)!;
    }

    public T GetOutputValue<T>(DesignBlock block, IoItem item) {
        (object blockInstance, _, FieldInfo outputField) = blocks[block];
        object outputStruct = outputField.GetValue(blockInstance)!;
        return (T)outputField.FieldType.GetField(item.Name)!.GetValue(outputStruct)!;
    }

    public void Dispose() {
        ctx.Unload();
        ctx = null!;
        instance = null!;
        tick = null!;
        blocks.Clear();
        Stopwatch sw = new();
        sw.Start();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        sw.Stop();
        Console.WriteLine($"GC forced collection after Assembly unload took {sw.ElapsedMilliseconds}ms");
    }

    private void Log(DesignBlock block, object o) {
        string typeName = o.GetType().Name;
        string s;
        if (typeName is "__InputData__" or "__OutputData__") {
            RuntimeBlock runtimeBlock = blocks[block];
            StringBuilder sb = new();
            sb.AppendLine("{");
            bool isInput = typeName == "__InputData__"; 
            var items = isInput ? block.Inputs : block.Outputs;
            foreach (IoItem port in items) {
                sb.Append("  \"");
                sb.Append(port.Name);
                sb.Append("\": ");
                sb.Append((isInput ? runtimeBlock.InputField : runtimeBlock.OutputField).GetValue(runtimeBlock.Instance));
                sb.AppendLine(",");
            }
            sb.Append('}');
            s = sb.ToString();
        }
        else {
            s = o.ToString() ?? "null";
        }
        OnLogWrite?.Invoke(block, s);
    }

    public event Action<DesignBlock, string>? OnLogWrite;
}

#pragma warning restore IL2026
#pragma warning restore IL2070
#pragma warning restore IL2072
#pragma warning restore IL2075
