using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mercury.Editor.Models.Nodes.DesignTime;
using Mercury.Editor.Models.Nodes.ExecuteTime;
using Mercury.Editor.Services.Nodes;
using Mercury.Editor.Views.Design;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mercury.Editor.ViewModels.Design;

public partial class DesignViewModel : BaseViewModel<DesignViewModel,DesignView> {

    [ObservableProperty] private EditorViewModel editorViewModel;

    private NodeCompileType compileType = NodeCompileType.DotnetManaged;
    private IServiceProvider provider;
    private INodeCompiler? compiler;

    public DesignViewModel(EditorViewModel editorViewModel, IServiceProvider serviceProvider) {
        EditorViewModel = editorViewModel;
        provider = serviceProvider;
    }

    protected override void OnLoaded() {
        TopLevel? top = TopLevel.GetTopLevel(GetView());
        EditorViewModel.TopLevel = top;
        EditorViewModel.UseTopLevel();
    }

    [RelayCommand]
    private async Task Compile() {
        DesignSnapshot snapshot = EditorViewModel.Snapshot();
        Models.Nodes.DesignTime.Design design = snapshot.ToDesign();
        if (compiler is null || compiler.CompileType != compileType) {
            compiler = provider.GetKeyedService<INodeCompiler>(compileType);
            if (compiler is null) {
                throw new NotSupportedException("Invalid node compilation type");
            }
        }

        DotnetCompiledDesign? compiled = (DotnetCompiledDesign?)compiler.CompileDesign(design);
        if (compiled == null) {
            return;
        }
        compiled.Dispose();
        _ = Task.Run(async () => {
            await Task.Delay(5000);
            Logger.LogInformation("Is dll still alive 5s after unload? {Alive}", compiled.Context.IsAlive);
        });
    }

    [RelayCommand]
    private void Validate() {
        DesignSnapshot snapshot = EditorViewModel.Snapshot();
        Models.Nodes.DesignTime.Design design = snapshot.ToDesign();
        if (compiler is null || compiler.CompileType != compileType) {
            compiler = provider.GetKeyedService<INodeCompiler>(compileType);
            if (compiler is null) {
                throw new NotSupportedException("Invalid node compilation type");
            }
        }

        List<Diagnostic> diagnostics = compiler.Validate(design);
        // todo show on console
    }
}
