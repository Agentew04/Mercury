using Microsoft.CodeAnalysis;

namespace Mercury.Generators.ObservablePropertyCollection;

internal readonly record struct ObservablePropertyCollectionResult(
    ObservablePropertyCollectionInfo? Info,
    Diagnostic? Diagnostic);
