// Copyright © Erickson Lopez. MIT License.
using System;

namespace EricksonLopez.Specification;

/// <summary>
/// Provides extension methods for inclusive range comparisons in specifications and LINQ expressions.
/// </summary>
public static class BetweenExtensions
{
    /// <summary>
    /// Determines whether the value is inclusively between the lower and upper bounds.
    /// </summary>
    /// <typeparam name="T">The value type implementing <see cref="IComparable{T}"/>.</typeparam>
    /// <param name="value">The value to test; returns <see langword="false"/> when <see langword="null"/> for reference types.</param>
    /// <param name="lower">The inclusive lower bound.</param>
    /// <param name="upper">The inclusive upper bound.</param>
    /// <returns><see langword="true"/> if <paramref name="value"/> is between <paramref name="lower"/> and <paramref name="upper"/>; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="lower"/> or <paramref name="upper"/> is <see langword="null"/> when <typeparamref name="T"/> is a reference type.</exception>
    public static bool Between<T>(this T value, T lower, T upper) where T : IComparable<T>
    {
        if (!typeof(T).IsValueType)
        {
            ArgumentNullException.ThrowIfNull(lower);
            ArgumentNullException.ThrowIfNull(upper);
            if (value is null)
            {
                return false;
            }
        }

        return value.CompareTo(lower) >= 0 && value.CompareTo(upper) <= 0;
    }
}
