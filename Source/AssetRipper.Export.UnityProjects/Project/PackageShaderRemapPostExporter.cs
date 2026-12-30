using AssetRipper.Export.Configuration;
using AssetRipper.Import.Logging;
using AssetRipper.IO.Files;
using AssetRipper.Processing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace AssetRipper.Export.UnityProjects.Project;

/// <summary>
/// Points material references at the real package shader instead of the
/// decompiled copy AssetRipper exports for shaders such as
/// <c>Universal Render Pipeline/Lit</c>.  A decompiled URP Lit is not the real
/// shader: its variants, keywords, SRP Batcher layout and lighting paths are
/// incomplete, while the restored package already carries the original.
/// </summary>
public sealed class PackageShaderRemapPostExporter : IPostExporter
{
	private static readonly Regex ShaderNameRegex = new(@"\bShader\s+""([^""]+)""", RegexOptions.Compiled);
	private static readonly Regex YamlNameRegex = new(@"^\s*m_Name:\s*(.+?)\s*$", RegexOptions.Compiled | RegexOptions.Multiline);
	private static readonly Regex MetaGuidRegex = new(@"^guid:\s*([0-9a-fA-F]{32})", RegexOptions.Compiled | RegexOptions.Multiline);
	private static readonly Regex GuidRegex = new(@"guid:\s*([0-9a-fA-F]{32})", RegexOptions.Compiled);
	private static readonly string[] ReferenceExtensions = { ".mat", ".prefab", ".unity", ".asset", ".shadervariants" };

	public void DoPostExport(GameData gameData, FullConfiguration settings, FileSystem fileSystem)
	{
		if (!settings.ExportSettings.RestoreUnityPackages)
		{
			return;
		}

		string assets = Path.Combine(settings.ProjectRootPath, "Assets");
		if (!Directory.Exists(assets))
		{
			return;
		}

		string[] assemblyNames = gameData.AssemblyManager.GetAssemblies()
			.Select(static assembly => assembly.Name?.ToString())
			.Where(static name => !string.IsNullOrEmpty(name))
			.Select(static name => name!)
			.ToArray();
		HashSet<string> packages = PackageDetection.Detect(assemblyNames, settings.Version)
			.Keys.ToHashSet(StringComparer.Ordinal);

		Dictionary<string, ExportedShader> exported = new(StringComparer.OrdinalIgnoreCase);
		foreach (string shader in Directory.EnumerateFiles(assets, "*.shader", SearchOption.AllDirectories))
		{
			if (IsBackup(assets, shader))
			{
				continue;
			}

			string meta = shader + ".meta";
			if (!File.Exists(meta))
			{
				continue;
			}

			string? oldGuid = ReadMetaGuid(meta);
			string? name = ReadShaderName(shader);
			if (oldGuid is null || name is null)
			{
				continue;
			}

			if (!PackageShaderGuids.Shaders.TryGetValue(name, out PackageShaderGuids.PackageShader info))
			{
				if (PackageShaderGuids.Prefixes.Any(prefix => name.StartsWith(prefix.Prefix, StringComparison.Ordinal)))
				{
					Logger.Warning(LogCategory.Export,
						$"Shader '{name}' looks like a package shader but has no known GUID; left in Assets/.");
				}
				continue;
			}

			if (!packages.Contains(info.Package))
			{
				continue;
			}

			exported[oldGuid] = new ExportedShader(name, info, shader);
		}

		if (exported.Count == 0)
		{
			return;
		}

		int references = RewriteReferences(assets, exported);
		references += RewriteReferences(Path.Combine(settings.ProjectRootPath, "ProjectSettings"), exported);

		string backupRoot = Path.Combine(settings.ProjectRootPath, "_arfix_backup", "package_shaders");
		int moved = 0;
		foreach (ExportedShader shader in exported.Values)
		{
			string destination = Unique(Path.Combine(backupRoot, Path.GetRelativePath(assets, shader.Path)));
			Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
			File.Move(shader.Path, destination);
			moved++;

			string meta = shader.Path + ".meta";
			if (File.Exists(meta))
			{
				File.Move(meta, Unique(destination + ".meta"));
			}
		}

		Logger.Info(LogCategory.Export,
			$"Re-pointed {references} shader reference(s) to package shaders and moved {moved} decompiled copy(ies) to _arfix_backup/package_shaders.");
	}

	private static int RewriteReferences(string root, Dictionary<string, ExportedShader> exported)
	{
		if (!Directory.Exists(root))
		{
			return 0;
		}

		int count = 0;
		foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
		{
			if (!ReferenceExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
			{
				continue;
			}
			if (IsBackup(root, file))
			{
				continue;
			}

			string text = File.ReadAllText(file);
			if (!exported.Keys.Any(guid => text.Contains(guid, StringComparison.OrdinalIgnoreCase)))
			{
				continue;
			}

			string updated = GuidRegex.Replace(text, match =>
			{
				if (exported.TryGetValue(match.Groups[1].Value, out ExportedShader shader))
				{
					count++;
					return "guid: " + shader.Info.Guid;
				}
				return match.Value;
			});

			if (!string.Equals(updated, text, StringComparison.Ordinal))
			{
				File.WriteAllText(file, updated);
			}
		}
		return count;
	}

	private static string? ReadShaderName(string path)
	{
		string text = ReadStart(path, 8192);
		Match shader = ShaderNameRegex.Match(text);
		if (shader.Success)
		{
			return shader.Groups[1].Value;
		}
		Match yaml = YamlNameRegex.Match(text);
		return yaml.Success ? yaml.Groups[1].Value.Trim('"', '\'') : null;
	}

	private static string? ReadMetaGuid(string path)
	{
		Match match = MetaGuidRegex.Match(ReadStart(path, 4096));
		return match.Success ? match.Groups[1].Value : null;
	}

	private static string ReadStart(string path, int length)
	{
		using StreamReader reader = File.OpenText(path);
		char[] buffer = new char[length];
		int read = reader.Read(buffer, 0, buffer.Length);
		return new string(buffer, 0, read);
	}

	private static bool IsBackup(string root, string path)
	{
		string relative = Path.GetRelativePath(root, path);
		return relative.Equals("_arfix_backup", StringComparison.Ordinal)
			|| relative.StartsWith("_arfix_backup" + Path.DirectorySeparatorChar, StringComparison.Ordinal);
	}

	private static string Unique(string path)
	{
		if (!File.Exists(path))
		{
			return path;
		}
		for (int index = 1; index < 1000; index++)
		{
			string candidate = $"{path}.{index}";
			if (!File.Exists(candidate))
			{
				return candidate;
			}
		}
		return $"{path}.{Guid.NewGuid():N}";
	}

	private readonly record struct ExportedShader(string Name, PackageShaderGuids.PackageShader Info, string Path);
}
