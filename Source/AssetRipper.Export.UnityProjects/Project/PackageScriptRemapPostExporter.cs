using AssetRipper.Export.Configuration;
using AssetRipper.Export.UnityProjects.Scripts;
using AssetRipper.Import.Logging;
using AssetRipper.IO.Files;
using AssetRipper.Processing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AssetRipper.Export.UnityProjects.Project;

/// <summary>
/// Re-points <c>m_Script</c> references at the stable GUIDs of scripts that
/// ship inside Unity packages.  AssetRipper represents skipped package scripts
/// with a hash file ID and an assembly GUID, which Unity cannot resolve.
/// </summary>
public sealed class PackageScriptRemapPostExporter : IPostExporter
{
        private static readonly Regex ScriptRegex = new(
                @"m_Script:\s*\{\s*fileID:\s*(?<id>-?\d+)\s*,\s*guid:\s*(?<guid>[0-9a-fA-F]{32})\s*,\s*type:\s*3\s*\}",
                RegexOptions.Compiled);
        private static readonly Regex NamespaceRegex = new(@"^\s*namespace\s+([\w.]+)", RegexOptions.Compiled | RegexOptions.Multiline);
        private static readonly Regex ClassRegex = new(@"\b(?:class|struct|enum|interface)\s+([A-Za-z_]\w*)", RegexOptions.Compiled | RegexOptions.Multiline);
        private static readonly Regex MetaGuidRegex = new(@"^guid:\s*([0-9a-fA-F]{32})", RegexOptions.Compiled | RegexOptions.Multiline);
        private static readonly string[] YamlExtensions = [".unity", ".prefab", ".asset"];
        private static readonly UTF8Encoding Utf8NoBom = new(false);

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

                var duplicateResult = FindDuplicateScripts(assets);
		Dictionary<string, string> duplicates = duplicateResult.Map;
                Dictionary<int, string> byFileId = BuildFileIdMap();

                int remapped = 0;
                foreach (string path in Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories))
                {
                        if (!YamlExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                        {
                                continue;
                        }

                        string text = File.ReadAllText(path);
                        if (!text.Contains("m_Script", StringComparison.Ordinal))
                        {
                                continue;
                        }

                        string updated = ScriptRegex.Replace(text, match =>
                        {
                                string oldGuid = match.Groups["guid"].Value;
                                string? packageGuid = null;
                                if (duplicates.TryGetValue(oldGuid, out string? duplicateGuid))
                                {
                                        packageGuid = duplicateGuid;
                                }
                                else if (int.TryParse(match.Groups["id"].Value, out int fileId)
                                        && byFileId.TryGetValue(fileId, out string? hashGuid))
                                {
                                        packageGuid = hashGuid;
                                }

                                if (packageGuid is null || string.Equals(oldGuid, packageGuid, StringComparison.OrdinalIgnoreCase))
                                {
                                        return match.Value;
                                }

                                remapped++;
                                return $"m_Script: {{fileID: 11500000, guid: {packageGuid}, type: 3}}";
                        });

                        if (!string.Equals(updated, text, StringComparison.Ordinal))
                        {
                                File.WriteAllText(path, updated, Utf8NoBom);
                        }
                }

                if (remapped > 0)
                {
                        Logger.Info(LogCategory.Export, $"Re-pointed {remapped} package script reference(s).");
                }

                MoveDuplicates(assets, settings.ProjectRootPath, duplicateResult.Files);
        }

        private static void MoveDuplicates(string assets, string projectRoot, IEnumerable<string> files)
        {
                foreach (string cs in files)
                {
                        string relative = Path.GetRelativePath(assets, cs);
                        string destination = UniquePath(Path.Combine(projectRoot, "_arfix_backup", "remapped_scripts", relative));
                        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                        File.Move(cs, destination);

                        string meta = cs + ".meta";
                        if (File.Exists(meta))
                        {
                                File.Move(meta, destination + ".meta");
                        }
                }
        }

        private static string UniquePath(string path)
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

        private static Dictionary<int, string> BuildFileIdMap()
        {
                Dictionary<int, string> result = [];
                foreach ((string fqcn, string guid) in PackageScriptGuids.Scripts)
                {
                        int separator = fqcn.LastIndexOf('.');
                        if (separator <= 0 || separator == fqcn.Length - 1)
                        {
                                continue;
                        }
                        string @namespace = fqcn[..separator];
                        string className = fqcn[(separator + 1)..];
                        result[ScriptHashing.CalculateScriptFileID(@namespace, className)] = guid;
                }
                return result;
        }

        private static (Dictionary<string, string> Map, List<string> Files) FindDuplicateScripts(string assets)
        {
                Dictionary<string, string> result = new(StringComparer.OrdinalIgnoreCase);
                List<string> files = [];
                foreach (string cs in Directory.EnumerateFiles(assets, "*.cs", SearchOption.AllDirectories))
                {
                        if (IsBackup(assets, cs))
                        {
                                continue;
                        }

                        string meta = cs + ".meta";
                        if (!File.Exists(meta))
                        {
                                continue;
                        }

                        string text = File.ReadAllText(cs);
                        Match namespaceMatch = NamespaceRegex.Match(text);
                        Match classMatch = ClassRegex.Match(text);
                        if (!namespaceMatch.Success || !classMatch.Success)
                        {
                                continue;
                        }

                        string fqcn = $"{namespaceMatch.Groups[1].Value}.{classMatch.Groups[1].Value}";
                        if (!PackageScriptGuids.Scripts.TryGetValue(fqcn, out string? packageGuid))
                        {
                                continue;
                        }

                        string? oldGuid = ReadMetaGuid(meta);
                        if (oldGuid is null || string.Equals(oldGuid, packageGuid, StringComparison.OrdinalIgnoreCase))
                        {
                                continue;
                        }

                        result[oldGuid] = packageGuid;
                        files.Add(cs);
                }
                return (result, files);
        }

        private static string? ReadMetaGuid(string meta)
        {
                Match match = MetaGuidRegex.Match(File.ReadAllText(meta));
                return match.Success ? match.Groups[1].Value : null;
        }

        private static bool IsBackup(string assets, string path)
        {
                return path.StartsWith(Path.Combine(assets, "_arfix_backup"), StringComparison.OrdinalIgnoreCase);
        }
}
