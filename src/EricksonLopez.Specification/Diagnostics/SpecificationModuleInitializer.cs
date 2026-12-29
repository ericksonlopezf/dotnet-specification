// Copyright © Erickson Lopez. MIT License.
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace EricksonLopez.Specification.Diagnostics;

internal static class SpecificationModuleInitializer
{
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255:The 'ModuleInitializer' attribute should not be used in libraries",
        Justification = "Registers ExpressionDebugFormatter eagerly when EricksonLopez.Specification loads so ToDebugString is deterministic before generic Specification<T> instantiation.")]
    internal static void Initialize()
    {
        ExpressionDebugFormatterRegistry.Formatter = ExpressionDebugFormatter.Format;
    }
}
