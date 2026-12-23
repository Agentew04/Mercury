using Mercury.Editor.ViewModels.Execute;

namespace Mercury.Editor.Views.ExecuteView;

public partial class ExecuteView : BaseControl<ExecuteView, ExecuteViewModel> {
    public ExecuteView() {
        InitializeComponent();
        Unloaded += (_, _) => ViewModel.OnUnload();
        Loaded += (_, _) => ViewModel.OnLoad();
    }
}