using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Mercury.Generators.ObservablePropertyCollection;

[Generator]
internal class ObservablePropertyCollectionGenerator : IIncrementalGenerator {

    private const string AttributeMetadataName = "Mercury.Editor.Generators.ObservablePropertyCollectionAttribute";
    private const string NotifyPropertyChangedForMetadataName = "CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedForAttribute";
    private const string NotifyCanExecuteChangedForMetadataName = "CommunityToolkit.Mvvm.ComponentModel.NotifyCanExecuteChangedForAttribute";

    public void Initialize(IncrementalGeneratorInitializationContext context) {
        context.RegisterPostInitializationOutput(ctx => {
            ctx.AddSource("ObservablePropertyCollectionAttribute.g.cs",
                SourceText.From(ObservablePropertyCollectionTemplates.ObservablePropertyCollectionAttribute, Encoding.UTF8));
        });

        IncrementalValuesProvider<ObservablePropertyCollectionResult> candidates = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeMetadataName,
                predicate: static (node, _) => node is PropertyDeclarationSyntax or VariableDeclaratorSyntax,
                transform: static (ctx, _) => GetSemanticTargetForGeneration(ctx))
            .Where(x => x.HasValue)
            .Select(static (x, _) => x!.Value);

        context.RegisterSourceOutput(candidates, static (spc, result) => {
            if (result.Diagnostic is not null) {
                spc.ReportDiagnostic(result.Diagnostic);
            }
            if (result.Info is not null) {
                ObservablePropertyCollectionEmitter.Emit(spc, result.Info.Value);
            }
        });
    }

    private static ObservablePropertyCollectionResult? GetSemanticTargetForGeneration(GeneratorAttributeSyntaxContext ctx) {
        ISymbol memberSymbol = ctx.TargetSymbol;

        bool isPropertyTarget = memberSymbol is IPropertySymbol;
        string propertyName;
        ITypeSymbol propertyType;
        INamedTypeSymbol containingType;
        string propertyModifiers;
        string getterModifiers;
        string setterModifiers;
        string? backingFieldName;

        if (memberSymbol is IPropertySymbol propertySymbol) {
            // Only partial definitions without an implementation are supported for property targets.
            if (propertySymbol is not { IsPartialDefinition: true, PartialImplementationPart: null }) {
                return null;
            }

            if (propertySymbol.IsStatic || ctx.TargetNode is not PropertyDeclarationSyntax propertySyntax) {
                return null;
            }

            containingType = propertySymbol.ContainingType;
            propertyName = propertySymbol.Name;
            propertyType = propertySymbol.Type;

            (propertyModifiers, getterModifiers, setterModifiers) = GetPropertyAndAccessorModifiers(propertySyntax, propertySymbol);
            if (propertyModifiers.Length == 0) {
                return null;
            }

            backingFieldName = null;
        }
        else if (memberSymbol is IFieldSymbol fieldSymbol) {
            if (fieldSymbol.IsStatic || fieldSymbol.IsConst || fieldSymbol.IsReadOnly || fieldSymbol.IsImplicitlyDeclared) {
                return null;
            }

            containingType = fieldSymbol.ContainingType;
            propertyName = GetGeneratedPropertyName(fieldSymbol.Name);
            if (propertyName.Length == 0 || propertyName == fieldSymbol.Name) {
                return null;
            }

            propertyType = fieldSymbol.Type;
            propertyModifiers = "public";
            getterModifiers = string.Empty;
            setterModifiers = string.Empty;
            backingFieldName = fieldSymbol.Name;
        }
        else {
            return null;
        }

        if (containingType is null || containingType.ContainingType is not null) {
            return null;
        }

        if (!IsObservableCollectionEx(propertyType)) {
            Location location = memberSymbol.Locations.Length > 0
                ? memberSymbol.Locations[0]
                : Location.None;
            Diagnostic diagnostic = Diagnostic.Create(
                ObservablePropertyCollectionDiagnostics.UseObservableCollectionEx,
                location,
                propertyType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));

            return new ObservablePropertyCollectionResult(null, diagnostic);
        }

        if (!InheritsObservableObject(containingType)) {
            return null;
        }

        string propertyTypeName = propertyType.ToDisplayString(GetTypeDisplayFormat());
        string nonNullableTypeName = propertyTypeName.EndsWith("?", StringComparison.Ordinal)
            ? propertyTypeName.Substring(0, propertyTypeName.Length - 1)
            : propertyTypeName;
        string oldValueTypeName = isPropertyTarget
            ? propertyTypeName
            : (propertyTypeName.EndsWith("?", StringComparison.Ordinal) ? propertyTypeName : propertyTypeName + "?");

        ImmutableArray<string> notifyPropertyChangedFor =
            GetDependentNames(memberSymbol, NotifyPropertyChangedForMetadataName);
        ImmutableArray<string> notifyCanExecuteChangedFor =
            GetDependentNames(memberSymbol, NotifyCanExecuteChangedForMetadataName);

        INamespaceSymbol? containingNamespace = containingType.ContainingNamespace;

        ObservablePropertyCollectionInfo info = new(
            containingNamespace is null || containingNamespace.IsGlobalNamespace
                ? string.Empty
                : containingNamespace.ToDisplayString(),
            containingType.Name,
            containingType.DeclaredAccessibility == Accessibility.Public ? "public" : "internal",
            containingType.TypeKind == TypeKind.Struct ? "struct" : (containingType.IsRecord ? "record class" : "class"),
            isPropertyTarget,
            propertyName,
            propertyTypeName,
            nonNullableTypeName,
            oldValueTypeName,
            propertyModifiers,
            getterModifiers,
            setterModifiers,
            backingFieldName,
            notifyPropertyChangedFor,
            notifyCanExecuteChangedFor);

        return new ObservablePropertyCollectionResult(info, null);
    }

    private static SymbolDisplayFormat GetTypeDisplayFormat() {
        return SymbolDisplayFormat.FullyQualifiedFormat
            .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
    }

    private static bool InheritsObservableObject(INamedTypeSymbol type) {
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType) {
            if (current.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                == "global::CommunityToolkit.Mvvm.ComponentModel.ObservableObject") {
                return true;
            }
        }
        return false;
    }

    private static bool IsObservableCollectionEx(ITypeSymbol type) {
        for (ITypeSymbol? current = type; current is not null; current = current.BaseType) {
            if (current is INamedTypeSymbol named
                && named.OriginalDefinition.Name == "ObservableCollectionEx"
                && named.OriginalDefinition.ContainingNamespace?.ToDisplayString() == "Mercury.Editor.Utils") {
                return true;
            }
        }
        return false;
    }

    private static string GetGeneratedPropertyName(string fieldName) {
        string name = fieldName;
        if (name.StartsWith("m_", StringComparison.Ordinal)) {
            name = name.Substring(2);
        }
        else if (name.StartsWith("_", StringComparison.Ordinal)) {
            name = name.TrimStart('_');
        }

        if (name.Length == 0) {
            return string.Empty;
        }

        return char.ToUpperInvariant(name[0]) + name.Substring(1);
    }

    private static (string PropertyModifiers, string GetterModifiers, string SetterModifiers) GetPropertyAndAccessorModifiers(
        PropertyDeclarationSyntax propertySyntax,
        IPropertySymbol propertySymbol) {
        List<string> modifiers = [];

        if (propertySymbol.DeclaredAccessibility == Accessibility.NotApplicable) {
            return (string.Empty, string.Empty, string.Empty);
        }
        modifiers.Add(AccessibilityToText(propertySymbol.DeclaredAccessibility));

        foreach (SyntaxToken modifier in propertySyntax.Modifiers) {
            switch (modifier.Kind()) {
                case SyntaxKind.NewKeyword:
                case SyntaxKind.VirtualKeyword:
                case SyntaxKind.OverrideKeyword:
                case SyntaxKind.SealedKeyword:
                case SyntaxKind.RequiredKeyword:
                    modifiers.Add(modifier.Text);
                    break;
            }
        }

        string getterModifiers = string.Empty;
        string setterModifiers = string.Empty;
        foreach (AccessorDeclarationSyntax accessor in propertySyntax.AccessorList?.Accessors ?? []) {
            string accessorModifiers = accessor.Modifiers.Count == 0
                ? string.Empty
                : string.Join(" ", accessor.Modifiers.Select(static m => m.Text)) + " ";

            switch (accessor.Kind()) {
                case SyntaxKind.GetAccessorDeclaration:
                    getterModifiers = accessorModifiers;
                    break;
                case SyntaxKind.SetAccessorDeclaration:
                    setterModifiers = accessorModifiers;
                    break;
            }
        }

        return (string.Join(" ", modifiers), getterModifiers, setterModifiers);
    }

    private static string AccessibilityToText(Accessibility accessibility) {
        return accessibility switch {
            Accessibility.Public => "public",
            Accessibility.Internal => "internal",
            Accessibility.Protected => "protected",
            Accessibility.Private => "private",
            Accessibility.ProtectedOrInternal => "protected internal",
            Accessibility.ProtectedAndInternal => "private protected",
            _ => string.Empty
        };
    }

    private static ImmutableArray<string> GetDependentNames(ISymbol memberSymbol, string attributeMetadataName) {
        string attributeFullName = "global::" + attributeMetadataName;
        List<string> names = [];

        foreach (AttributeData attribute in memberSymbol.GetAttributes()) {
            INamedTypeSymbol? attributeClass = attribute.AttributeClass;
            if (attributeClass is null) {
                continue;
            }
            if (attributeClass.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) != attributeFullName) {
                continue;
            }

            foreach (TypedConstant argument in attribute.ConstructorArguments) {
                AddDependentNames(argument, names);
            }
        }

        return names.Distinct().ToImmutableArray();
    }

    private static void AddDependentNames(TypedConstant argument, List<string> names) {
        if (argument.Kind == TypedConstantKind.Array) {
            foreach (TypedConstant value in argument.Values) {
                if (value.Value is string { Length: > 0 } name) {
                    names.Add(name);
                }
            }
        }
        else if (argument.Value is string { Length: > 0 } singleName) {
            names.Add(singleName);
        }
    }
}
