// Copyright © Erickson Lopez. MIT License.
using System.Threading.Tasks;

namespace EricksonLopez.Specification.Showcase.Levels;

/// <summary>
/// Defines a progressive showcase level that demonstrates a specific architectural layer or contract.
/// </summary>
public interface ILevel
{
    /// <summary>Gets the sequential level number (00-11).</summary>
    int LevelNumber { get; }

    /// <summary>Gets the display title of the level.</summary>
    string Title { get; }

    /// <summary>Gets a brief description of what the level demonstrates.</summary>
    string Description { get; }

    /// <summary>
    /// Executes the level's demonstration logic.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task RunAsync();
}
