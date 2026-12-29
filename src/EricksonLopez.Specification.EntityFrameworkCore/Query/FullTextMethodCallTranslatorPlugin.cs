// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Query;

namespace EricksonLopez.Specification.EntityFrameworkCore.Query;

/// <summary>
/// EF Core method call translator plugin registering full-text search translation.
/// </summary>
internal sealed class FullTextMethodCallTranslatorPlugin : IMethodCallTranslatorPlugin
{
    public IEnumerable<IMethodCallTranslator> Translators { get; }

    public FullTextMethodCallTranslatorPlugin(ISqlExpressionFactory sqlExpressionFactory)
    {
        ArgumentNullException.ThrowIfNull(sqlExpressionFactory);
        Translators = [new FullTextMethodCallTranslator(sqlExpressionFactory)];
    }
}
