using AssetRipper.Export.Configuration;
using AssetRipper.Import.Logging;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using System.Linq;

namespace AssetRipper.Export.UnityProjects.Project;

/// <summary>
/// Writes <c>Packages/manifest.json</c>. With <c>RestoreUnityPackages</c> enabled
/// it also adds the registry packages the game used (URP, uGUI, TextMeshPro, the
/// Input System, ...) on top of the built-in modules.
/// </summary>
public class PackageManifestPostExporter : IPostExporter
{
	public void DoPostExport(GameData gameData, FullConfiguration settings, FileSystem fileSystem)
	{
		string packagesDirectory = fileSystem.Path.Join(settings.ProjectRootPath, "Packages");
		fileSystem.Directory.Create(packagesDirectory);
		string path = fileSystem.Path.Join(packagesDirectory, "manifest.json");

		PackageManifest manifest = CreateManifest(settings.Version);
		if (settings.ExportSettings.RestoreUnityPackages)
		{
			AddDetectedPackages(gameData, settings, manifest);
		}

		using Stream stream = fileSystem.File.Create(path);
		manifest.Save(stream);
	}

	protected virtual PackageManifest CreateManifest(UnityVersion version)
	{
		return PackageManifest.CreateDefault(version);
	}

	private static void AddDetectedPackages(GameData gameData, FullConfiguration settings, PackageManifest manifest)
	{
		// AssetRipper derives ProjectVersion from globalgamemanagers already; this
		// cross-checks resources.assets too and warns when they disagree.
		UnityVersion? probed = UnityVersionProbe.ProbeGameData(gameData);
		if (probed is not null && probed.Value.ToString() != settings.Version.ToString())
		{
			Logger.Info(LogCategory.Export,
				$"Warning: Unity version in globalgamemanagers/resources.assets ({probed}) "
				+ $"differs from the export version ({settings.Version}); using the export version.");
		}

		string[] assemblyNames = gameData.AssemblyManager.GetAssemblies()
			.Select(static assembly => assembly.Name?.ToString())
			.Where(static name => !string.IsNullOrEmpty(name))
			.Select(static name => name!)
			.ToArray();

		manifest.AddDetectedDependencies(assemblyNames, settings.Version);
	}
}
