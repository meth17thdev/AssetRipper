using AssetRipper.Primitives;

namespace AssetRipper.Export.UnityProjects.Project;

/// <summary>
/// Maps the managed assemblies that a game shipped with to the Unity packages
/// they came from, and resolves a version appropriate to the editor version.
/// </summary>
/// <remarks>
/// This is a trimmed C# port of <c>arfix/db/packages.json</c>, which is the
/// authoritative table. Add entries here if you need packages that are not
/// listed. The SRP packages are not published past 10.x on the public registry
/// (from 11.0.0 they ship with the editor), so versions are keyed off the
/// editor version rather than queried from a registry.
/// </remarks>
public static class PackageDetection
{
	private static readonly Dictionary<string, string> AssemblyToPackage = new(StringComparer.Ordinal)
	{
		["UnityEngine.UI"] = "com.unity.ugui",
		["UnityEditor.UI"] = "com.unity.ugui",

		["Unity.RenderPipelines.Universal.Runtime"] = "com.unity.render-pipelines.universal",
		["Unity.RenderPipelines.Universal.Editor"] = "com.unity.render-pipelines.universal",
		["Unity.RenderPipelines.Universal.Shaders"] = "com.unity.render-pipelines.universal",
		["Unity.RenderPipeline.Universal.ShaderLibrary"] = "com.unity.render-pipelines.universal",
		["Unity.RenderPipelines.Universal.ShaderLibrary"] = "com.unity.render-pipelines.universal",
		["Unity.RenderPipelines.Universal.Config"] = "com.unity.render-pipelines.universal-config",
		["Unity.RenderPipelines.Core.Runtime"] = "com.unity.render-pipelines.core",
		["Unity.RenderPipelines.Core.Editor"] = "com.unity.render-pipelines.core",
		["Unity.RenderPipelines.Core.ShaderLibrary"] = "com.unity.render-pipelines.core",
		["Unity.RenderPipelines.HighDefinition.Runtime"] = "com.unity.render-pipelines.high-definition",
		["Unity.RenderPipelines.HighDefinition.Editor"] = "com.unity.render-pipelines.high-definition",
		["Unity.RenderPipelines.HighDefinition.ShaderLibrary"] = "com.unity.render-pipelines.high-definition",
		["Unity.RenderPipelines.HighDefinition.Config"] = "com.unity.render-pipelines.high-definition-config",
		["Unity.ShaderGraph.Editor"] = "com.unity.shadergraph",
		["Unity.RenderPipelines.ShaderGraph.ShaderGraphLibrary"] = "com.unity.shadergraph",
		["Unity.2D.Common.Runtime"] = "com.unity.2d.common",
		["Unity.2D.Common.Editor"] = "com.unity.2d.common",
		["Unity.InternalAPIEngineBridge.001"] = "com.unity.2d.common",

		["Unity.TextMeshPro"] = "com.unity.textmeshpro",
		["Unity.TextMeshPro.Editor"] = "com.unity.textmeshpro",
		["Unity.InputSystem"] = "com.unity.inputsystem",
		["Unity.InputSystem.ForUI"] = "com.unity.inputsystem",
		["Unity.Postprocessing.Runtime"] = "com.unity.postprocessing",
		["Unity.Timeline"] = "com.unity.timeline",
		["Unity.Recorder"] = "com.unity.recorder",
		["Unity.Recorder.Base"] = "com.unity.recorder",
		["Unity.Recorder.Editor"] = "com.unity.recorder",
		["Cinemachine"] = "com.unity.cinemachine",

		["Unity.2D.Sprite.Editor"] = "com.unity.2d.sprite",
		["Unity.2D.Tilemap.Editor"] = "com.unity.2d.tilemap",
		["Unity.2D.Animation.Runtime"] = "com.unity.2d.animation",
		["Unity.2D.IK.Runtime"] = "com.unity.2d.ik",
		["Unity.2D.PixelPerfect"] = "com.unity.2d.pixel-perfect",
		["Unity.2D.SpriteShape.Runtime"] = "com.unity.2d.spriteshape",

		["Unity.Addressables"] = "com.unity.addressables",
		["Unity.ResourceManager"] = "com.unity.resourcemanager",
		["Unity.Localization"] = "com.unity.localization",
		["Unity.Services.Core"] = "com.unity.services.core",
		["Unity.Netcode.Runtime"] = "com.unity.netcode.gameobjects",
		["Unity.XR.Management"] = "com.unity.xr.management",
		["Unity.XR.Interaction.Toolkit"] = "com.unity.xr.interaction.toolkit",
		["Unity.XR.OpenXR"] = "com.unity.xr.openxr",
		["Unity.ProBuilder"] = "com.unity.probuilder",
		["Unity.AI.Navigation"] = "com.unity.ai.navigation",
		["Unity.VisualScripting.Core"] = "com.unity.visualscripting",
		["UnityEngine.TestRunner"] = "com.unity.test-framework",
		["Unity.Collections"] = "com.unity.collections",
		["Unity.Burst"] = "com.unity.burst",
		["Unity.Mathematics"] = "com.unity.mathematics",
		["Unity.Jobs"] = "com.unity.jobs",
		["Unity.Entities"] = "com.unity.entities",
		["Unity.Physics"] = "com.unity.physics",
		["Unity.Networking.Transport"] = "com.unity.transport",
		["Newtonsoft.Json"] = "com.unity.nuget.newtonsoft-json",
	};

	// [minimum Unity (major, minor)] -> package version, highest first.
	private static readonly Dictionary<string, (int Major, int Minor, string Version)[]> Rules = new(StringComparer.Ordinal)
	{
		["com.unity.render-pipelines.universal"] = SrpRules("17.0.4", "16.0.5", "15.0.7", "14.0.12", "13.1.9", "12.1.16", "11.0.0", "10.10.1"),
		["com.unity.render-pipelines.core"] = SrpRules("17.0.4", "16.0.5", "15.0.7", "14.0.12", "13.1.9", "12.1.16", "11.0.0", "10.10.1"),
		["com.unity.shadergraph"] = SrpRules("17.0.4", "16.0.5", "15.0.7", "14.0.12", "13.1.9", "12.1.16", "11.0.0", "10.10.1"),
		["com.unity.render-pipelines.high-definition"] = SrpRules("17.0.4", "16.0.5", "15.0.7", "14.0.12", "13.1.9", "12.1.16", "11.0.0", "10.10.1"),
		["com.unity.render-pipelines.universal-config"] = SrpRules("17.0.3", "16.0.4", "15.0.6", "14.0.9"),
		["com.unity.render-pipelines.high-definition-config"] = SrpRules("17.0.3", "16.0.4", "15.0.6", "14.0.9"),
		["com.unity.ugui"] = new[] { (2023, 2, "2.0.0"), (2019, 2, "1.0.0") },
		["com.unity.textmeshpro"] = new[] { (2020, 3, "3.0.6"), (2019, 2, "2.1.6") },
		["com.unity.inputsystem"] = new[] { (6000, 0, "1.11.2"), (2023, 1, "1.7.0"), (2022, 3, "1.7.0"), (2021, 3, "1.4.4"), (2020, 3, "1.4.4"), (2019, 4, "1.1.1") },
		["com.unity.postprocessing"] = new[] { (2023, 1, "3.4.0"), (2019, 4, "3.2.2") },
		["com.unity.timeline"] = new[] { (6000, 0, "1.8.7"), (2023, 1, "1.8.6"), (2022, 3, "1.7.6"), (2021, 3, "1.6.5"), (2020, 3, "1.5.7"), (2019, 4, "1.3.5") },
		["com.unity.cinemachine"] = new[] { (6000, 0, "3.1.4"), (2023, 1, "3.0.1"), (2022, 3, "2.10.3"), (2021, 3, "2.8.9"), (2020, 3, "2.6.11"), (2019, 4, "2.6.3") },
		["com.unity.2d.common"] = new[] { (2022, 3, "7.0.3"), (2021, 3, "6.0.6"), (2020, 3, "5.0.10") },
		["com.unity.recorder"] = new[] { (2022, 1, "3.0.3"), (2021, 3, "3.0.3"), (2020, 3, "2.5.7"), (2019, 4, "2.2.0") },
		["com.unity.addressables"] = new[] { (6000, 0, "2.2.2"), (2022, 3, "1.21.21"), (2021, 3, "1.19.19"), (2020, 3, "1.16.19"), (2019, 4, "1.8.5") },
		["com.unity.burst"] = new[] { (6000, 0, "1.8.18"), (2022, 3, "1.8.9"), (2021, 3, "1.6.6"), (2020, 3, "1.5.2"), (2019, 4, "1.4.11") },
		["com.unity.mathematics"] = new[] { (6000, 0, "1.3.2"), (2023, 1, "1.3.0"), (2022, 1, "1.2.6"), (2020, 1, "1.2.5"), (2019, 4, "1.2.6") },
		["com.unity.collections"] = new[] { (6000, 0, "2.4.0"), (2023, 1, "2.1.4"), (2022, 1, "1.2.4"), (2020, 1, "0.15.0"), (2019, 4, "0.9.0") },
		["com.unity.test-framework"] = new[] { (6000, 0, "1.4.5"), (2022, 3, "1.3.9"), (2021, 3, "1.3.3"), (2020, 3, "1.1.33"), (2019, 4, "1.1.31") },
		["com.unity.nuget.newtonsoft-json"] = new[] { (2019, 4, "3.2.1") },
	};

	private static readonly Dictionary<string, string> Defaults = new(StringComparer.Ordinal)
	{
		["com.unity.render-pipelines.universal"] = "14.0.12",
		["com.unity.render-pipelines.core"] = "14.0.12",
		["com.unity.shadergraph"] = "14.0.12",
		["com.unity.render-pipelines.high-definition"] = "14.0.12",
		["com.unity.ugui"] = "1.0.0",
		["com.unity.textmeshpro"] = "3.0.6",
		["com.unity.2d.common"] = "6.0.6",
		["com.unity.recorder"] = "3.0.3",
		["com.unity.inputsystem"] = "1.7.0",
		["com.unity.collections"] = "1.2.4",
	};

	/// <summary>
	/// Whether <paramref name="assemblyName"/> belongs to a Unity package
	/// (used to drop the exported copy once the package is in the manifest).
	/// </summary>
	public static bool TryGetPackage(string assemblyName, out string package)
	{
		return AssemblyToPackage.TryGetValue(assemblyName, out package!);
	}

	/// <summary>
	/// Whether the assembly's package is actually present in the manifest, so the
	/// exported copy can be removed. Handles uGUI being built-in before 2019.2 and
	/// TextMeshPro being provided by uGUI 2.0.0 from 2023.2.
	/// </summary>
	public static bool IsProvidedByManifest(string assemblyName, UnityVersion version, ISet<string> packages)
	{
		if (!AssemblyToPackage.TryGetValue(assemblyName, out string? package))
		{
			return false;
		}
		if (package == "com.unity.ugui" && !version.GreaterThanOrEquals(2019, 2))
		{
			return false;
		}
		if (package == "com.unity.textmeshpro" && version.GreaterThanOrEquals(2023, 2))
		{
			package = "com.unity.ugui";
		}
		return packages.Contains(package);
	}

	public static IReadOnlyDictionary<string, string> Detect(IEnumerable<string> assemblyNames, UnityVersion version)
	{
		SortedDictionary<string, string> result = new(StringComparer.Ordinal);
		foreach (string raw in assemblyNames)
		{
			if (string.IsNullOrEmpty(raw))
			{
				continue;
			}
			string name = raw.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? raw[..^4] : raw;
			if (IsBuiltin(name) || IsGameCode(name))
			{
				continue;
			}
			if (!AssemblyToPackage.TryGetValue(name, out string? package))
			{
				continue;
			}
			// uGUI was a built-in module before 2019.2.
			if (package == "com.unity.ugui" && !version.GreaterThanOrEquals(2019, 2))
			{
				continue;
			}
			// TextMeshPro merged into uGUI 2.0.0 in Unity 2023.2 / Unity 6.
			if (package == "com.unity.textmeshpro" && version.GreaterThanOrEquals(2023, 2))
			{
				result.TryAdd("com.unity.ugui", Resolve("com.unity.ugui", version));
				continue;
			}
			result.TryAdd(package, Resolve(package, version));
		}
		return result;
	}

	private static string Resolve(string package, UnityVersion version)
	{
		if (Rules.TryGetValue(package, out (int Major, int Minor, string Version)[]? rules))
		{
			foreach ((int major, int minor, string value) in rules)
			{
				if (version.GreaterThanOrEquals((ushort)major, (ushort)minor))
				{
					return value;
				}
			}
		}
		return Defaults.TryGetValue(package, out string? fallback) ? fallback : "1.0.0";
	}

	private static bool IsBuiltin(string name)
	{
		if (name == "UnityEngine")
		{
			return true;
		}
		if (name.StartsWith("UnityEngine.", StringComparison.Ordinal) && name.EndsWith("Module", StringComparison.Ordinal))
		{
			return true;
		}
		return name.StartsWith("UnityEditor", StringComparison.Ordinal)
			&& !name.StartsWith("UnityEditor.UI", StringComparison.Ordinal)
			&& !name.StartsWith("UnityEditor.TestRunner", StringComparison.Ordinal);
	}

	private static bool IsGameCode(string name)
	{
		return name.StartsWith("Assembly-CSharp", StringComparison.Ordinal);
	}

	private static (int Major, int Minor, string Version)[] SrpRules(
		string v6000, string v2023_2, string v2023_1, string v2022_3)
	{
		return new[]
		{
			(6000, 0, v6000),
			(2023, 2, v2023_2),
			(2023, 1, v2023_1),
			(2022, 3, v2022_3),
		};
	}

	private static (int Major, int Minor, string Version)[] SrpRules(
		string v6000, string v2023_2, string v2023_1, string v2022_3, string v2022_1, string v2021_3, string v2021_1, string v2020_3)
	{
		return new[]
		{
			(6000, 0, v6000),
			(2023, 2, v2023_2),
			(2023, 1, v2023_1),
			(2022, 3, v2022_3),
			(2022, 1, v2022_1),
			(2021, 3, v2021_3),
			(2021, 1, v2021_1),
			(2020, 3, v2020_3),
		};
	}
}
