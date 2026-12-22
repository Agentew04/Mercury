using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using AvaloniaEdit.Utils;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mercury.Editor.Extensions;
using Mercury.Editor.Generators;
using Mercury.Editor.Localization;
using Mercury.Editor.Models.Nodes;
using Mercury.Editor.Models.Nodes.DesignTime;
using Mercury.Editor.Models.Nodes.ExecuteTime;
using Mercury.Editor.Services.Nodes;
using Mercury.Editor.Utils;
using Mercury.Editor.Views.Design;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mercury.Editor.ViewModels.Design;

public partial class DesignViewModel : BaseViewModel<DesignViewModel,DesignView> {

    [ObservableProperty] 
    private EditorViewModel editorViewModel;

    [ObservableProperty]
    public partial string Output { get; set; }

    #region Create Design Props

    [ObservablePropertyCollection]
    [NotifyPropertyChangedFor(nameof(HasDesignsAvailable))]
    [NotifyCanExecuteChangedFor(nameof(CancelNewDesignCommand))]
    public partial ObservableCollectionEx<DesignMetadata> AvailableDesigns { get; set; }

    [NotifyPropertyChangedFor(nameof(ShowDesignSelector))]
    public bool HasDesignsAvailable => AvailableDesigns.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDesignSelector))]
    public partial bool IsCreatingDesign { get; set; }

    public bool ShowDesignSelector => !IsCreatingDesign && HasDesignsAvailable;
    
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NewDesignCommand))]
    public partial string NewDesignName { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveDesignCommand))]
    [NotifyCanExecuteChangedFor(nameof(CompileCommand))]
    [NotifyCanExecuteChangedFor(nameof(ValidateCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemoveDesignCommand))]
    public partial int CurrentSelectedDesign { get; set; } = -1;
    

    #endregion

    private NodeCompileType compileType = NodeCompileType.DotnetManaged;
    private IServiceProvider provider;
    private INodeCompiler? compiler;
    private DesignService designService;

    private string? lastSnapshotHash;
    private Models.Nodes.DesignTime.Design? currentDesign;
    private ICompiledDesign? currentCompiledDesign;
    

    public DesignViewModel(EditorViewModel editorViewModel, IServiceProvider serviceProvider, DesignService designService) {
        EditorViewModel = editorViewModel;
        provider = serviceProvider;
        this.designService = designService;
    }

    protected override void OnLoaded() {
        TopLevel? top = TopLevel.GetTopLevel(GetView());
        EditorViewModel.TopLevel = top;
        EditorViewModel.UseTopLevel();
        
        // load existing designs
        AvailableDesigns.Clear();
        AvailableDesigns.AddRange(designService.GetDesigns());
        OnPropertyChanged(nameof(ShowDesignSelector));
        if (AvailableDesigns.Count > 0) {
            int idx = LastDesignAccessedIndex();
            CurrentSelectedDesign = idx;
        }
    }

    #region Commands

    #region Toolbar commands

    [RelayCommand(CanExecute = nameof(CanCompile))]
    private async Task Compile() {
        // save design to file
        DesignSnapshot snapshot = EditorViewModel.Snapshot();
        if (lastSnapshotHash == snapshot.Hash) {
            Logger.LogInformation("Cached design compilation");
            return; // no change
        }
        lastSnapshotHash = snapshot.Hash;
        
        Models.Nodes.DesignTime.Design design = snapshot.ToDesign();
        if (compiler is null || compiler.CompileType != compileType) {
            compiler = provider.GetKeyedService<INodeCompiler>(compileType);
            if (compiler is null) {
                throw new NotSupportedException("Invalid node compilation type");
            }
        }
        
        UnloadPreviousDesign();

        currentCompiledDesign = compiler.CompileDesign(design);

        AdvanceClockCommand.NotifyCanExecuteChanged();
        if (currentCompiledDesign is null) {
            lastSnapshotHash = string.Empty;
            currentDesign = null;
            Output = "Compilation failed.";
            return;
        }
    }

    private bool CanCompile() {
        return CurrentSelectedDesign > 0 && CurrentSelectedDesign < AvailableDesigns.Count;
    }

    [RelayCommand(CanExecute = nameof(CanSaveDesign))]
    private void SaveDesign() {
        DesignSnapshot snapshot = EditorViewModel.Snapshot();
        Models.Nodes.DesignTime.Design design = snapshot.ToDesign();
        designService.SetDesignData(AvailableDesigns[CurrentSelectedDesign], design);
    }

    private bool CanSaveDesign() {
        return CurrentSelectedDesign > 0 && CurrentSelectedDesign < AvailableDesigns.Count;
    }

    [RelayCommand(CanExecute = nameof(CanValidate))]
    private void Validate() {
        DesignSnapshot snapshot = EditorViewModel.Snapshot();
        Models.Nodes.DesignTime.Design design = snapshot.ToDesign();
        if (compiler is null || compiler.CompileType != compileType) {
            compiler = provider.GetKeyedService<INodeCompiler>(compileType);
            if (compiler is null) {
                throw new NotSupportedException("Invalid node compilation type");
            }
        }

        StringBuilder sb = new();
        List<Diagnostic> diagnostics = compiler.Validate(design);
        
        sb.AppendLine(diagnostics.Count > 0
            ? string.Format(DesignResources.OutputVerificationCompleteErrorsValue, diagnostics.Count)
            : DesignResources.OutputVerificationCompleteValue);
        
        foreach (Diagnostic diagnostic in diagnostics) {
            switch (diagnostic) {
                case ConnectionBetweenTwoSizesDiagnostic connectionBetweenTwoSizesDiagnostic: {
                    sb.AppendLine(string.Format(DesignResources.ErrorIncompatibleSizesConnectionValue,
                        FormatItem(connectionBetweenTwoSizesDiagnostic.Connection.Start, connectionBetweenTwoSizesDiagnostic.Connection.StartOutput),
                        FormatItem(connectionBetweenTwoSizesDiagnostic.Connection.End, connectionBetweenTwoSizesDiagnostic.Connection.EndInput)));
                    break;
                }
                case MultiDrivenInputDiagnostic multiDrivenInputDiagnostic: {
                    sb.AppendLine(string.Format(DesignResources.ErrorMultiDrivenInputValue,
                        FormatItem(multiDrivenInputDiagnostic.Block,multiDrivenInputDiagnostic.Input),
                        string.Join(", ", multiDrivenInputDiagnostic.Connections
                            .Select(x => FormatItem(x.Start,x.StartOutput)))
                    ));
                    break;
                }
                case DuplicatedBlockNameDiagnostic duplicatedBlockNameDiagnostic: {
                    sb.AppendLine(string.Format(DesignResources.ErrorDuplicateBlockNameValue,
                        duplicatedBlockNameDiagnostic.Blocks[0].Name));
                    break;
                }
                case DuplicatedInputNameDiagnostic duplicatedInputNameDiagnostic: {
                    sb.AppendLine(string.Format(DesignResources.ErrorDuplicateInputNameValue,
                        duplicatedInputNameDiagnostic.Block.Name,
                        duplicatedInputNameDiagnostic.Inputs[0].Name
                    ));
                    break;
                }
                case DuplicatedOutputNameDiagnostic duplicatedOutputNameDiagnostic: {
                    sb.AppendLine(string.Format(DesignResources.ErrorDuplicateOutputNameValue,
                        duplicatedOutputNameDiagnostic.Block.Name,
                        duplicatedOutputNameDiagnostic.Outputs[0].Name
                    ));
                    break;
                }
                case InvalidBlockNameDiagnostic invalidBlockNameDiagnostic: {
                    sb.AppendLine(string.Format(DesignResources.ErrorInvalidBlockNameValue,
                        invalidBlockNameDiagnostic.Block.Name));
                    break;
                }
                case InvalidInputNameDiagnostic invalidInputNameDiagnostic: {
                    sb.AppendLine(string.Format(DesignResources.ErrorInvalidInputNameValue,
                        invalidInputNameDiagnostic.Block.Name,
                        invalidInputNameDiagnostic.Input.Name));
                    break;
                }
                case InvalidOutputNameDiagnostic invalidOutputNameDiagnostic: {
                    sb.AppendLine(string.Format(DesignResources.ErrorInvalidInputNameValue,
                        invalidOutputNameDiagnostic.Block.Name,
                        invalidOutputNameDiagnostic.Output.Name));
                    break;
                }
            }
        }

        Output = sb.ToString();
        
        AdvanceClockCommand.NotifyCanExecuteChanged();
        
        return;

        string FormatItem(DesignBlock block, IoItem item) => $"({block.Name},{item.Name})"; 
    }

    private bool CanValidate() {
        return CurrentSelectedDesign > 0 && CurrentSelectedDesign < AvailableDesigns.Count;
    }

    [RelayCommand(CanExecute = nameof(CanAdvanceClock))]
    private void AdvanceClock() {
        currentCompiledDesign?.Clock();
    }

    private bool CanAdvanceClock() {
        return currentCompiledDesign != null;
    }
    
    #endregion
    
    #region Creating Designs

    [RelayCommand]
    private void StartNewDesign() {
        IsCreatingDesign = true;
        NewDesignCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanNewDesign))]
    private void NewDesign() {
        DesignMetadata? metadata = designService.CreateDesignMetadata(NewDesignName);
        if (metadata is null) {
            Logger.LogError("could not create new design metadata");
            return;
        }
        AvailableDesigns.Add(metadata);
        CurrentSelectedDesign = -1;
        CurrentSelectedDesign = AvailableDesigns.IndexOf(metadata);
        IsCreatingDesign = false;
        OnPropertyChanged(nameof(ShowDesignSelector));
        Logger.LogInformation("Created new design '{Name}' at {Path}", metadata.Name, metadata.File);
    }

    private bool CanNewDesign() {
        string originalName = NewDesignName;
        if (string.IsNullOrWhiteSpace(originalName)) {
            return false;
        }
        if (designService.GetDesigns().Any(x => x.Name == originalName)) {
            return false;
        }
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanCancelNewDesign))]
    private void CancelNewDesign() {
        IsCreatingDesign = false;
        OnPropertyChanged(nameof(ShowDesignSelector));
    }

    private bool CanCancelNewDesign() {
        return AvailableDesigns.Count > 0;
    }    

    #endregion

    #region Modifying Designs

    [RelayCommand(CanExecute = nameof(CanRemoveDesign))]
    public void RemoveDesign() {
        
        Logger.LogInformation("a");
        return;
        if (CurrentSelectedDesign < 0 || CurrentSelectedDesign >= AvailableDesigns.Count) {
            Logger.LogError("The index of the selected design is not available in the design list");
            return;
        }

        DesignMetadata design = AvailableDesigns[CurrentSelectedDesign];
        designService.RemoveDesign(design);
        AvailableDesigns.Remove(design);
        if (CurrentSelectedDesign < AvailableDesigns.Count && AvailableDesigns.Count > 0) {
            int index = LastDesignAccessedIndex();
            CurrentSelectedDesign = index;
        }else if (AvailableDesigns.Count == 0) {
            CurrentSelectedDesign = -1;
            OnPropertyChanged(nameof(ShowDesignSelector));
        }
    }

    public bool CanRemoveDesign() {
        return CurrentSelectedDesign >= 0 && CurrentSelectedDesign < AvailableDesigns.Count;
    }

    partial void OnCurrentSelectedDesignChanged(int value) {
        if (value > 0 && value < AvailableDesigns.Count) {
            DesignMetadata metadata = AvailableDesigns[value];
            designService.MarkUsed(metadata);
        }
    }

    #endregion
    
    #endregion

    #region Helpers

    private int LastDesignAccessedIndex() {
        if (AvailableDesigns.Count == 0) {
            return -1;
        }
        int index = AvailableDesigns
            .Index()
            .OrderByDescending(x => x.Item.LastAccess)
            .First()
            .Index;
        return index;
    }
    

    #endregion

    private void UnloadPreviousDesign() {
        currentDesign = null;
        if (currentCompiledDesign != null) {
            currentCompiledDesign.Dispose(); // if is dotnet, may trigger GC
            if (currentCompiledDesign is DotnetCompiledDesign dotnet) {
                _ = Task.Run(async () => {
                    // wait like 15s to ensure no leaks
                    await Task.Delay(15000);
                    if (dotnet.Context.IsAlive) {
                        Logger.LogWarning("Previous unloaded design is still alive after GC sweep and 15s. Possible memory leak detected! " +
                                          "Use gcroot tool to identify leak source");
                    }
                });
            }
            currentCompiledDesign = null;
        }
    }
    
}
