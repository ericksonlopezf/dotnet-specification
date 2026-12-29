// Copyright © Erickson Lopez. MIT License.
using System;
using System.Text;

namespace EricksonLopez.Specification.Sql;

/// <summary>
/// Converts PascalCase or camelCase property names to acronym-aware snake_case SQL column names.
/// </summary>
public sealed class SnakeCaseColumnNameResolver : IColumnNameResolver
{
    /// <summary>Gets the shared singleton instance.</summary>
    public static readonly SnakeCaseColumnNameResolver Default = new();

    private SnakeCaseColumnNameResolver() { }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><paramref name="propertyName"/> is <see langword="null"/> or whitespace.</exception>
    public string Resolve(string propertyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);
        return ToSnakeCase(propertyName);
    }

    internal static string ToSnakeCase(string name)
    {
        var result = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && name[i - 1] != '_')
                {
                    bool prevIsLowerOrDigit = char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1]);
                    bool nextIsLower = i + 1 < name.Length && char.IsLower(name[i + 1]);
                    if (prevIsLowerOrDigit || (char.IsUpper(name[i - 1]) && nextIsLower))
                    {
                        result.Append('_');
                    }
                }

                result.Append(char.ToLowerInvariant(c));
            }
            else
            {
                result.Append(c);
            }
        }

        return result.ToString();
    }
}
