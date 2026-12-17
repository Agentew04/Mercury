namespace Mercury.Generators.ObservablePropertyCollection;

internal readonly record struct ObservablePropertyCollectionInfo(
    string Namespace,
    string ContainingTypeName,
    string TypeAccessibility,
    string TypeKeyword,
    bool IsPropertyTarget,
    string PropertyName,
    string PropertyTypeName,
    string NonNullableTypeName,
    string OldValueTypeName,
    string PropertyModifiers,
    string GetterModifiers,
    string SetterModifiers,
    string? BackingFieldName,
    EquatableArray<string> NotifyPropertyChangedFor,
    EquatableArray<string> NotifyCanExecuteChangedFor);
