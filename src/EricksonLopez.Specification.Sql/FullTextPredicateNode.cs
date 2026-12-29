// Copyright © Erickson Lopez. MIT License.
using System;

namespace EricksonLopez.Specification.Sql;

/// <summary>
/// Represents a full-text search predicate on a column.
/// </summary>
public sealed record FullTextPredicateNode : SqlPredicateNode
{
    private readonly string _language = "english";

    /// <summary>Gets the SQL column name.</summary>
    public string ColumnName { get; init; }

    /// <summary>Gets the search phrase parameter name.</summary>
    public string ParameterName { get; init; }

    /// <summary>Gets the text search configuration language identifier.</summary>
    /// <exception cref="ArgumentException">The assigned value is <see langword="null"/>, whitespace, or contains characters outside <c>[A-Za-z_][A-Za-z0-9_]*</c>.</exception>
    public string Language
    {
        get => _language;
        init
        {
            ValidateLanguageIdentifier(value);
            _language = value;
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="FullTextPredicateNode"/> class.
    /// </summary>
    /// <param name="columnName">The SQL column name.</param>
    /// <param name="parameterName">The search phrase parameter name.</param>
    /// <param name="language">The text search configuration language (must be a valid ASCII identifier).</param>
    /// <exception cref="ArgumentException"><paramref name="columnName"/>, <paramref name="parameterName"/>, or <paramref name="language"/> is invalid.</exception>
    public FullTextPredicateNode(
        string columnName,
        string parameterName,
        string language = "english")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(columnName);
        ArgumentException.ThrowIfNullOrWhiteSpace(parameterName);
        ValidateLanguageIdentifier(language);

        ColumnName = columnName;
        ParameterName = parameterName;
        _language = language;
    }

    /// <summary>
    /// Validates that a full-text configuration language is a strict ASCII identifier (<c>[A-Za-z_][A-Za-z0-9_]*</c>).
    /// </summary>
    /// <param name="language">The language identifier to validate.</param>
    /// <exception cref="ArgumentException"><paramref name="language"/> is <see langword="null"/>, whitespace, or contains non-identifier characters.</exception>
    public static void ValidateLanguageIdentifier(string language)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        if (!(char.IsAsciiLetter(language[0]) || language[0] == '_'))
        {
            throw new ArgumentException($"Invalid full-text language configuration '{language}'. Only ASCII letters, digits, and underscores are permitted.", nameof(language));
        }

        for (int i = 1; i < language.Length; i++)
        {
            char c = language[i];
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_'))
            {
                throw new ArgumentException($"Invalid full-text language configuration '{language}'. Only ASCII letters, digits, and underscores are permitted.", nameof(language));
            }
        }
    }
}
