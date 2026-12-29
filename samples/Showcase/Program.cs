// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using EricksonLopez.Specification.Showcase.Levels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EricksonLopez.Specification.Showcase;

internal sealed class Program
{
    private static async Task<int> Main(string[] args)
    {
        bool runAll = args.Any(static a =>
            string.Equals(a, "--all", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a, "-a", StringComparison.OrdinalIgnoreCase));

        using IHost host = Host.CreateDefaultBuilder(Array.Empty<string>())
            .ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.AddSimpleConsole(options =>
                {
                    options.SingleLine = true;
                    options.TimestampFormat = "HH:mm:ss ";
                });
            })
            .ConfigureServices(services =>
            {
                services.AddTransient<ILevel, Level0_Conceptual>();
                services.AddTransient<ILevel, Level1_QuickStart>();
                services.AddTransient<ILevel, Level2_Configuration>();
                services.AddTransient<ILevel, Level3_RealUseCases>();
                services.AddTransient<ILevel, Level4_AdvancedIntegration>();
                services.AddTransient<ILevel, Level5_Processing>();
                services.AddTransient<ILevel, Level6_ErrorHandling>();
                services.AddTransient<ILevel, Level7_Scalability>();
                services.AddTransient<ILevel, Level8_Customization>();
                services.AddTransient<ILevel, Level9_Extensions>();
                services.AddTransient<ILevel, Level10_EnterpriseArchitecture>();
                services.AddTransient<ILevel, Level11_ApiCoverageGate>();
            })
            .Build();

        ILogger<Program> logger = host.Services.GetRequiredService<ILogger<Program>>();
        IReadOnlyList<ILevel> levels = host.Services.GetServices<ILevel>()
            .OrderBy(static l => l.LevelNumber)
            .ToArray();

        if (runAll || Console.IsInputRedirected)
        {
            return await RunAllLevelsAsync(levels, logger);
        }

        return await RunInteractiveMenuAsync(levels, logger);
    }

    private static async Task<int> RunAllLevelsAsync(IReadOnlyList<ILevel> levels, ILogger<Program> logger)
    {
        Stopwatch totalWatch = Stopwatch.StartNew();
        logger.LogInformation("Starting EricksonLopez.Specification Showcase (--all, {Count} levels)...", levels.Count);

        foreach (ILevel level in levels)
        {
            Stopwatch levelWatch = Stopwatch.StartNew();
            Console.WriteLine();
            Console.WriteLine(new string('=', 72));
            Console.WriteLine($" [Level {level.LevelNumber:D2}] {level.Title}");
            Console.WriteLine($" {level.Description}");
            Console.WriteLine(new string('=', 72));

            try
            {
                await level.RunAsync();
                levelWatch.Stop();
                Console.WriteLine($"[PASS] Level {level.LevelNumber:D2} completed in {levelWatch.ElapsedMilliseconds} ms.");
            }
            catch (Exception ex)
            {
                levelWatch.Stop();
                logger.LogError(ex, "Level {LevelNumber:D2} ({Title}) failed after {ElapsedMs} ms.", level.LevelNumber, level.Title, levelWatch.ElapsedMilliseconds);
                return 1;
            }
        }

        totalWatch.Stop();
        Console.WriteLine();
        logger.LogInformation("Showcase completed successfully ({Count} levels in {ElapsedMs} ms).", levels.Count, totalWatch.ElapsedMilliseconds);
        return 0;
    }

    private static async Task<int> RunInteractiveMenuAsync(IReadOnlyList<ILevel> levels, ILogger<Program> logger)
    {
        while (true)
        {
            if (!Console.IsOutputRedirected)
            {
                Console.Clear();
            }

            Console.WriteLine("========================================================================");
            Console.WriteLine("  EricksonLopez.Specification — Interactive Showcase (.NET 10)");
            Console.WriteLine("========================================================================");
            foreach (ILevel level in levels)
            {
                Console.WriteLine($"  [{level.LevelNumber,2}] {level.Title}");
            }

            Console.WriteLine("  [ A] Run all levels sequentially");
            Console.WriteLine("  [ Q] Quit");
            Console.Write("\nSelect a level number, 'A' for all, or 'Q' to quit: ");

            string? input = Console.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(input) || string.Equals(input, "Q", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (string.Equals(input, "A", StringComparison.OrdinalIgnoreCase))
            {
                int exitCode = await RunAllLevelsAsync(levels, logger);
                if (exitCode != 0)
                {
                    return exitCode;
                }

                Console.WriteLine("\nPress Enter to return to menu...");
                Console.ReadLine();
                continue;
            }

            if (int.TryParse(input, out int selectedNumber))
            {
                ILevel? selected = levels.FirstOrDefault(l => l.LevelNumber == selectedNumber);
                if (selected is not null)
                {
                    Console.WriteLine();
                    Console.WriteLine(new string('=', 72));
                    Console.WriteLine($" [Level {selected.LevelNumber:D2}] {selected.Title}");
                    Console.WriteLine(new string('=', 72));

                    try
                    {
                        await selected.RunAsync();
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Level {LevelNumber:D2} failed.", selected.LevelNumber);
                        return 1;
                    }

                    Console.WriteLine("\nPress Enter to return to menu...");
                    Console.ReadLine();
                }
            }
        }
    }
}
