using System.IO;
using System.Windows;

namespace WinArcher.DocGen;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        string? outDir = null;
        string? sceneFilter = null;
        string characterId = "indian_archer";
        string? previewDir = null;
        bool listOnly = false;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg.ToLowerInvariant())
            {
                case "--list":
                    listOnly = true;
                    break;
                case "--out":
                    if (i + 1 >= args.Length) return UsageError("Missing value for --out");
                    outDir = args[++i];
                    break;
                case "--scene":
                    if (i + 1 >= args.Length) return UsageError("Missing value for --scene");
                    sceneFilter = args[++i];
                    break;
                case "--character":
                    if (i + 1 >= args.Length) return UsageError("Missing value for --character");
                    characterId = args[++i];
                    break;
                case "--preview-dir":
                    if (i + 1 >= args.Length) return UsageError("Missing value for --preview-dir");
                    previewDir = args[++i];
                    break;
                case "--help":
                case "-h":
                    PrintUsage();
                    return 0;
                default:
                    return UsageError($"Unknown argument: {arg}");
            }
        }

        IReadOnlyList<SceneDefinition> allScenes = Scenes.GetAll();
        if (listOnly)
        {
            foreach (var scene in allScenes)
            {
                Console.WriteLine($"{scene.Name,-20} {scene.Kind,-3}  {scene.Description}");
            }
            return 0;
        }

        string repoRoot = FindRepoRoot();
        outDir ??= Path.Combine(repoRoot, "docs", "media");
        Directory.CreateDirectory(outDir);

        if (!string.IsNullOrWhiteSpace(previewDir))
        {
            Directory.CreateDirectory(previewDir);
        }

        List<SceneDefinition> selected;
        if (string.IsNullOrWhiteSpace(sceneFilter))
        {
            selected = allScenes.ToList();
        }
        else
        {
            var match = allScenes.FirstOrDefault(s =>
                string.Equals(s.Name, sceneFilter, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                Console.Error.WriteLine($"Unknown scene '{sceneFilter}'. Available scenes:");
                foreach (var scene in allScenes)
                {
                    Console.Error.WriteLine($"  - {scene.Name}");
                }
                return 1;
            }
            selected = [match];
        }

        if (Application.Current is null)
        {
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        }

        var context = new SceneContext(outDir, characterId, previewDir);
        try
        {
            foreach (var scene in selected)
            {
                var result = scene.Run(context);
                double kb = new FileInfo(result.OutputPath).Length / 1024.0;
                string extra = result.FrameCount > 1 ? $", {result.FrameCount} frames" : "";
                Console.WriteLine($"Generated {Path.GetFileName(result.OutputPath),-24} ({result.Width}x{result.Height}{extra}, {kb:F1} KB)");
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"ERROR: {ex}");
            return 1;
        }
        finally
        {
            Application.Current?.Shutdown(0);
        }
    }

    private static string FindRepoRoot()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "WinArcherPet.sln")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
        }

        return Directory.GetCurrentDirectory();
    }

    private static int UsageError(string message)
    {
        Console.Error.WriteLine(message);
        PrintUsage();
        return 1;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Usage: WinArcher.DocGen [options]");
        Console.WriteLine("  --out <dir>          Output directory (default: <repoRoot>/docs/media)");
        Console.WriteLine("  --scene <name>       Generate only one scene");
        Console.WriteLine("  --character <id>     Character ID from CharacterRegistry (default: indian_archer)");
        Console.WriteLine("  --preview-dir <dir>  Write 2x2 contact sheet PNGs for generated GIFs");
        Console.WriteLine("  --list               List available scenes");
    }
}
