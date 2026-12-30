using AsmResolver.DotNet;
using AssetRipper.Export.Configuration;
using AssetRipper.Import.Logging;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using System.IO;
using System.Linq;

namespace AssetRipper.Export.UnityProjects.Project;

/// <summary>
/// Removes exported copies of package assemblies so the restored package is the
/// single source of truth. AssetRipper saves package DLLs to
/// <c>Assets/Plugins</c> (Hybrid mode) and decompiles them to
/// <c>Assets/Scripts/&lt;Assembly&gt;/</c> (Decompiled mode); keeping both the
/// copy and the package makes the project fail with duplicate-assembly errors.
/// </summary>
public sealed class PackageAssemblyPruner : IPostExporter
{
	public void DoPostExport(GameData gameData, FullConfiguration settings, FileSystem fileSystem)
	{
		if (!settings.ExportSettings.RestoreUnityPackages)
		{
			return;
		}

		string assets = Path.Combine(settings.ProjectRootPath, "Assets");
		MigrateLegacyBackup(assets, settings.ProjectRootPath);
		if (!settings.ExportSettings.PruneExportedPackageAssemblies)
		{
			return;
		}

		string[] assemblyNames = gameData.AssemblyManager.GetAssemblies()
			.Select(static assembly => assembly.Name?.ToString())
			.Where(static name => !string.IsNullOrEmpty(name))
			.Select(static name => name!)
			.ToArray();
		HashSet<string> packages = PackageDetection.Detect(assemblyNames, settings.Version).Keys.ToHashSet(StringComparer.Ordinal);

		string backupRoot = Path.Combine(settings.ProjectRootPath, "_arfix_backup", "exported_assemblies");
		int count = PrunePlugins(Path.Combine(assets, "Plugins"), backupRoot, settings.Version, packages)
			+ PruneScriptFolders(Path.Combine(assets, "Scripts"), backupRoot, settings.Version, packages);
        if (count > 0)
        {
            Logger.Info(LogCategory.Export,
                $"Moved {count} exported package assembly copy(ies) to _arfix_backup/exported_assemblies.");
        }

        if (settings.ExportSettings.ScriptExportMode is ScriptExportMode.Hybrid)
        {
            Logger.Info(LogCategory.Export,
                "Hybrid script export keeps game assemblies as DLLs in Assets/Plugins; " +
                "global types in those DLLs can collide with Unity package editor code. " +
                "Use Script Export Mode = Decompiled to avoid this class of errors.");
        }

        ScanForGlobalTypeCollisions(Path.Combine(assets, "Plugins"), settings.ProjectRootPath);
    }

    private static readonly string[] CollidingGlobalTypes = ["Direction", "CameraExtensions", "Recorder"];

    private static void ScanForGlobalTypeCollisions(string pluginsDirectory, string projectRoot)
    {
        if (!Directory.Exists(pluginsDirectory))
        {
            return;
        }

        List<string> collisions = [];
        foreach (string dll in Directory.EnumerateFiles(pluginsDirectory, "*.dll", SearchOption.TopDirectoryOnly))
        {
            try
            {
                AssemblyDefinition assembly = AssemblyDefinition.FromFile(dll);
                foreach (ModuleDefinition module in assembly.Modules)
                {
                    foreach (TypeDefinition type in module.TopLevelTypes)
                    {
                        string @namespace = (type.Namespace ?? AsmResolver.Utf8String.Empty).ToString();
                        string name = type.Name?.ToString() ?? string.Empty;
                        if (@namespace.Length == 0 && CollidingGlobalTypes.Contains(name))
                        {
                            collisions.Add($"{name} in {Path.GetFileName(dll)}");
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                Logger.Warning(LogCategory.Export,
                    $"Could not inspect exported plugin '{Path.GetFileName(dll)}': {exception.Message}");
            }
        }

        if (collisions.Count == 0)
        {
            return;
        }

        string reportPath = Path.Combine(projectRoot, "_arfix_backup", "plugin_collisions.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
        File.WriteAllLines(reportPath, collisions);
        Logger.Warning(LogCategory.Export,
            $"Exported plugins declare global type(s) that can collide with Unity package editor code: " +
            $"{string.Join(", ", collisions)}. Set Auto Reference = off for these DLLs and reference them " +
            $"explicitly, or use Script Export Mode = Decompiled. Report: {reportPath}");
    }

	private static void MigrateLegacyBackup(string assets, string projectRoot)
	{
		string legacy = Path.Combine(assets, "_arfix_backup");
		if (!Directory.Exists(legacy))
		{
			return;
		}
		MergeDirectory(legacy, Path.Combine(projectRoot, "_arfix_backup"));
		Logger.Info(LogCategory.Export, "Moved legacy Assets/_arfix_backup outside Assets/.");
	}

	private static void MergeDirectory(string source, string destination)
	{
		Directory.CreateDirectory(destination);
		foreach (string file in Directory.EnumerateFiles(source))
		{
			File.Move(file, UniquePath(Path.Combine(destination, Path.GetFileName(file))));
		}
		foreach (string directory in Directory.EnumerateDirectories(source))
		{
			MergeDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
		}
		Directory.Delete(source, recursive: true);
	}

	private static int PrunePlugins(string pluginsDirectory, string backupRoot, UnityVersion version, HashSet<string> packages)
	{
		if (!Directory.Exists(pluginsDirectory))
		{
			return 0;
		}
		int count = 0;
		foreach (string dll in Directory.EnumerateFiles(pluginsDirectory, "*.dll", SearchOption.TopDirectoryOnly))
		{
			if (!PackageDetection.IsProvidedByManifest(Path.GetFileNameWithoutExtension(dll), version, packages))
			{
				continue;
			}
			count += MoveFile(dll, Path.Combine(backupRoot, "Plugins", Path.GetFileName(dll)));
			string meta = dll + ".meta";
			if (File.Exists(meta))
			{
				count += MoveFile(meta, Path.Combine(backupRoot, "Plugins", Path.GetFileName(meta)));
			}
		}
		return count;
	}

	private static int PruneScriptFolders(string scriptsDirectory, string backupRoot, UnityVersion version, HashSet<string> packages)
	{
		if (!Directory.Exists(scriptsDirectory))
		{
			return 0;
		}
		int count = 0;
		foreach (string directory in Directory.EnumerateDirectories(scriptsDirectory, "*", SearchOption.TopDirectoryOnly))
		{
			string name = Path.GetFileName(directory);
			if (!PackageDetection.IsProvidedByManifest(name, version, packages))
			{
				continue;
			}
			string destination = UniquePath(Path.Combine(backupRoot, "Scripts", name));
			Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
			Directory.Move(directory, destination);
			count++;
		}
		return count;
	}

	private static int MoveFile(string source, string destination)
	{
		destination = UniquePath(destination);
		Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
		File.Move(source, destination);
		return 1;
	}

	private static string UniquePath(string path)
	{
		if (!File.Exists(path) && !Directory.Exists(path))
		{
			return path;
		}
		for (int index = 1; index < 1000; index++)
		{
			string candidate = $"{path}.{index}";
			if (!File.Exists(candidate) && !Directory.Exists(candidate))
			{
				return candidate;
			}
		}
		return $"{path}.{Guid.NewGuid():N}";
	}
}
