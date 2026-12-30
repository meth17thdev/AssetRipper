using AssetRipper.Export.Configuration;
using AssetRipper.Import.Logging;
using AssetRipper.Processing;
using System.IO;
using System.Text.RegularExpressions;

namespace AssetRipper.Export.UnityProjects.Project;

/// <summary>
/// Repairs the exported URP/HDRP pipeline asset so Unity loads it instead of
/// falling back to the built-in renderer: the pipeline asset, renderer data and
/// global settings get the real package script GUIDs, and
/// <c>GraphicsSettings</c>/<c>QualitySettings</c> are pointed at the asset.
/// </summary>
/// <remarks>
/// The script GUIDs are committed in the SRP packages and are identical across
/// versions, so one table covers every Unity release.
/// </remarks>
public sealed class RenderPipelineRepairPostExporter : IPostExporter
{
	private const string UrpAssetGuid = "bf2edee5c58d82540a51f03df9d42094";
	private const string UrpRendererGuid = "de640fe3d0db1804a85f9fc8f5cadab6";
	private const string UrpRenderer2DGuid = "11145981673336645838492a2d98e247";
	private const string UrpGlobalGuid = "2ec995e51a6e251468d2a3fd8a686257";
	private const string HdrpAssetGuid = "0cf1dab834d4ec34195b920ea7bbf9ec";
	private const string HdrpGlobalGuid = "781cc897cf8675041a751163b51f97dd";

	private static readonly Regex ScriptGuidRegex = new(
		@"m_Script:\s*\{[^}]*?guid:\s*([0-9a-fA-F]{32})",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);
	private static readonly Regex MetaGuidRegex = new(
		@"^\s*guid:\s*([0-9a-fA-F]{32})",
		RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.CultureInvariant);
	private static readonly Regex CustomPipelineRegex = new(
		@"m_CustomRenderPipeline:\s*\{[^}]*\}",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);
	private static readonly Regex QualityPipelineRegex = new(
		@"customRenderPipeline:\s*\{fileID:\s*(\d+)(?:,\s*guid:\s*[0-9a-fA-F]{32},\s*type:\s*\d+)?\}",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);
	private static readonly Regex RendererListRegex = new(
		@"(m_RendererDataList:\s*\r?\n)((?:[ \t]*-[ \t]*\{fileID:\s*\d+,\s*guid:\s*[0-9a-fA-F]{32},\s*type:\s*\d+\}\s*\r?\n)+)",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);
	private static readonly Regex RefLineRegex = new(
		@"\{fileID:\s*\d+,\s*guid:\s*([0-9a-fA-F]{32}),\s*type:\s*\d+\}",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public void DoPostExport(GameData gameData, FullConfiguration settings, FileSystem fileSystem)
	{
		if (!settings.ExportSettings.RestoreUnityPackages || !settings.ExportSettings.RepairRenderPipeline)
		{
			return;
		}
		string assets = Path.Combine(settings.ProjectRootPath, "Assets");
		string projectSettings = Path.Combine(settings.ProjectRootPath, "ProjectSettings");
		if (!Directory.Exists(assets))
		{
			return;
		}

		Dictionary<string, string> guidToAsset = BuildGuidMap(assets);
		string? pipelineAsset = null;
		bool isUrp = false;
		foreach (string asset in Directory.EnumerateFiles(assets, "*.asset", SearchOption.AllDirectories))
		{
			if (asset.Contains($"{Path.DirectorySeparatorChar}_arfix_backup{Path.DirectorySeparatorChar}"))
			{
				continue;
			}
			string text = File.ReadAllText(asset);
			string? script = GetScriptGuid(text);
			if (script == UrpAssetGuid || (text.Contains("m_RendererDataList:") && !text.Contains("m_RendererFeatures:")))
			{
				pipelineAsset = asset;
				isUrp = true;
				break;
			}
			if (script == HdrpAssetGuid || text.Contains("m_RenderPipelineSettings:"))
			{
				pipelineAsset = asset;
				isUrp = false;
				break;
			}
		}
		if (pipelineAsset is null)
		{
			return;
		}

		string assetGuid = EnsureMetaGuid(pipelineAsset);
		int changes = 0;
		if (isUrp)
		{
			changes += ReplaceScriptGuid(pipelineAsset, UrpAssetGuid);
			changes += RepairUrpRendererData(guidToAsset, pipelineAsset);
			changes += RepairGlobalSettings(assets, UrpGlobalGuid);
		}
		else
		{
			changes += ReplaceScriptGuid(pipelineAsset, HdrpAssetGuid);
			changes += RepairGlobalSettings(assets, HdrpGlobalGuid);
		}
		changes += WireGraphics(Path.Combine(projectSettings, "GraphicsSettings.asset"), assetGuid);
		changes += WireQuality(Path.Combine(projectSettings, "QualitySettings.asset"), assetGuid);

		if (changes > 0)
		{
			Logger.Info(LogCategory.Export, $"Repaired render pipeline wiring ({changes} change(s)).");
		}
	}

	private static Dictionary<string, string> BuildGuidMap(string assets)
	{
		Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
		foreach (string meta in Directory.EnumerateFiles(assets, "*.asset.meta", SearchOption.AllDirectories))
		{
			string? guid = GetMetaGuid(meta);
			if (guid is not null)
			{
				map[guid] = meta[..^".meta".Length];
			}
		}
		return map;
	}

	private static string? GetScriptGuid(string text)
	{
		Match match = ScriptGuidRegex.Match(text);
		return match.Success ? match.Groups[1].Value : null;
	}

	private static int ReplaceScriptGuid(string path, string guid)
	{
		string text = File.ReadAllText(path);
		Match match = ScriptGuidRegex.Match(text);
		if (!match.Success || match.Groups[1].Value.Equals(guid, StringComparison.OrdinalIgnoreCase))
		{
			return 0;
		}
		Group group = match.Groups[1];
		string updated = text[..group.Index] + guid + text[(group.Index + group.Length)..];
		File.WriteAllText(path, updated);
		return 1;
	}

	private static int RepairUrpRendererData(Dictionary<string, string> guidToAsset, string pipelineAsset)
	{
		string text = File.ReadAllText(pipelineAsset);
		Match list = RendererListRegex.Match(text);
		if (!list.Success)
		{
			return 0;
		}
		int changes = 0;
		string block = list.Groups[2].Value;
		string newBlock = RefLineRegex.Replace(block, match =>
		{
			if (!guidToAsset.TryGetValue(match.Groups[1].Value, out string? target))
			{
				return match.Value;
			}
			string current = GetScriptGuid(File.ReadAllText(target)) ?? string.Empty;
			bool is2D = current.Equals(UrpRenderer2DGuid, StringComparison.OrdinalIgnoreCase)
				|| Path.GetFileName(target).Contains("2D", StringComparison.OrdinalIgnoreCase);
			changes += ReplaceScriptGuid(target, is2D ? UrpRenderer2DGuid : UrpRendererGuid);
			return $"{{fileID: 11400000, guid: {EnsureMetaGuid(target)}, type: 2}}";
		});
		if (newBlock == block)
		{
			return changes;
		}
		Group group = list.Groups[2];
		File.WriteAllText(pipelineAsset, text[..group.Index] + newBlock + text[(group.Index + group.Length)..]);
		return changes + 1;
	}

	private static int RepairGlobalSettings(string assets, string globalGuid)
	{
		int changes = 0;
		foreach (string asset in Directory.EnumerateFiles(assets, "*.asset", SearchOption.AllDirectories))
		{
			if (asset.Contains($"{Path.DirectorySeparatorChar}_arfix_backup{Path.DirectorySeparatorChar}"))
			{
				continue;
			}
			string text = File.ReadAllText(asset);
			bool isGlobal = GetScriptGuid(text) == globalGuid
				|| (Path.GetFileNameWithoutExtension(asset).Contains("GlobalSettings", StringComparison.Ordinal)
					&& text.Contains("m_Script:"));
			if (isGlobal)
			{
				changes += ReplaceScriptGuid(asset, globalGuid);
			}
		}
		return changes;
	}

	private static int WireGraphics(string path, string assetGuid)
	{
		if (!File.Exists(path))
		{
			return 0;
		}
		string text = File.ReadAllText(path);
		Match match = CustomPipelineRegex.Match(text);
		if (!match.Success)
		{
			return 0;
		}
		string replacement = $"m_CustomRenderPipeline: {{fileID: 11400000, guid: {assetGuid}, type: 2}}";
		if (match.Value == replacement)
		{
			return 0;
		}
		File.WriteAllText(path, text[..match.Index] + replacement + text[(match.Index + match.Length)..]);
		return 1;
	}

	private static int WireQuality(string path, string assetGuid)
	{
		if (!File.Exists(path))
		{
			return 0;
		}
		string text = File.ReadAllText(path);
		int changes = 0;
		string updated = QualityPipelineRegex.Replace(text, match =>
		{
			if (match.Groups[1].Value == "0")
			{
				return match.Value;
			}
			string replacement = $"customRenderPipeline: {{fileID: 11400000, guid: {assetGuid}, type: 2}}";
			if (match.Value == replacement)
			{
				return match.Value;
			}
			changes++;
			return replacement;
		});
		if (changes > 0)
		{
			File.WriteAllText(path, updated);
		}
		return changes;
	}

	private static string EnsureMetaGuid(string assetPath)
	{
		string meta = assetPath + ".meta";
		string? guid = GetMetaGuid(meta);
		if (guid is not null)
		{
			return guid;
		}
		guid = Guid.NewGuid().ToString("N");
		File.WriteAllText(meta, $"fileFormatVersion: 2\nguid: {guid}\n");
		return guid;
	}

	private static string? GetMetaGuid(string metaPath)
	{
		if (!File.Exists(metaPath))
		{
			return null;
		}
		Match match = MetaGuidRegex.Match(File.ReadAllText(metaPath));
		return match.Success ? match.Groups[1].Value : null;
	}
}
