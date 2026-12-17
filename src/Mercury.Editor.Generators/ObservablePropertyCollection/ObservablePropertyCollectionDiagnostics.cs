using Microsoft.CodeAnalysis;

namespace Mercury.Generators.ObservablePropertyCollection;

internal static class ObservablePropertyCollectionDiagnostics {

    public static readonly DiagnosticDescriptor UseObservableCollectionEx = new(
        id: "MRCY0006",
        title: "Use ObservableCollectionEx<T> for [ObservablePropertyCollection]",
        messageFormat: "[ObservablePropertyCollection] requires the property type to inherit from ObservableCollectionEx<T>; use ObservableCollectionEx<T> instead of '{0}'",
        category: "Usage",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);
}
