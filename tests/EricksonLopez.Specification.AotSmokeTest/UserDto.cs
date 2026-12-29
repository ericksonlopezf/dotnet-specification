// Copyright © Erickson Lopez. MIT License.
using System.Collections.Generic;

namespace EricksonLopez.Specification.AotSmokeTest;

/// <summary>
/// DTO representing a user for Native AOT smoke testing.
/// </summary>
internal sealed class UserDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public int Age { get; set; }
    public IReadOnlyList<string> Tags { get; set; } = [];
}
