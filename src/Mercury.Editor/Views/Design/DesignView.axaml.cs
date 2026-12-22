using System.Reactive;
using Avalonia;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Media;
using Mercury.Editor.ViewModels.Design;

namespace Mercury.Editor.Views.Design;

public partial class DesignView : BaseControl<DesignView, DesignViewModel> {
    public DesignView() {
        InitializeComponent();

        // DrawingBrush? smallGrid = (DrawingBrush?)Resources["SmallGridLinesDrawingBrush"];
        // DrawingBrush? largeGrid = (DrawingBrush?)Resources["LargeGridLinesDrawingBrush"];
        //
        // smallGrid?.Transform = Editor.ViewportTransform;
        // largeGrid?.Transform = Editor.ViewportTransform;
    }
}