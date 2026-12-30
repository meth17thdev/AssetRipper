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
			if (settings.ExportSettings.CelSectorProfile)
			{
				ApplyCelSectorVersions(manifest);
			}
	}

	private static void ApplyCelSectorVersions(PackageManifest manifest)
	{
		Dictionary<string, string> pinned = new(StringComparer.Ordinal)
		{
			["com.unity.render-pipelines.universal"] = "14.0.6",
			["com.unity.render-pipelines.core"] = "14.0.6",
			["com.unity.shadergraph"] = "14.0.6",
			["com.unity.burst"] = "1.8.21",
			["com.unity.collections"] = "1.2.4",
			["com.unity.mathematics"] = "1.2.6",
		};
		foreach ((string package, string version) in pinned)
		{
			if (manifest.Dependencies.ContainsKey(package))
			{
				manifest.Dependencies[package] = version;
			}
		}
	}
}
