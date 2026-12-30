using AssetRipper.Export.Configuration;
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
/// Replaces AssetRipper's placeholder shaders with real ShaderLab sources when
/// they are available in the exported project, a sibling BuildChecks folder or
/// Library/PackageCache.  TMP SDF, Spine and project shaders are the common
/// cases: a placeholder renders as squares or red materials in Play mode even
/// though the editor preview often looks plausible.
/// </summary>
public sealed class ShaderSourceRestorePostExporter : IPostExporter
{
        private static readonly Regex ShaderNameRegex = new(@"\bShader\s+""([^""]+)""", RegexOptions.Compiled);
        private static readonly Regex IncludeRegex = new(@"(?m)^(\s*#include\s+"")([^""]+)("".*)$", RegexOptions.Compiled);
        private static readonly UTF8Encoding Utf8NoBom = new(false);
        private static readonly string[] PlaceholderMarkers = ["DummyShaderTextExporter", "// Compiled shader"];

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

                List<string> roots = CollectSourceRoots(settings.ProjectRootPath);
                Dictionary<string, ShaderSource> sources = CollectShaderSources(roots);
                if (sources.Count == 0)
                {
                        if (HasPlaceholderShaders(assets))
                        {
                                Logger.Warning(LogCategory.Export,
                                        "Placeholder shaders remain, but no shader source roots were found. " +
                                        "Pass a TMP/Spine/BuildChecks source folder or place it under Library/PackageCache.");
                        }
                        return;
                }

                string recoveredRoot = Path.Combine(assets, "Shader", "RecoveredIncludes");
                int restored = 0;
                int includes = 0;
                foreach (string shader in Directory.EnumerateFiles(assets, "*.shader", SearchOption.AllDirectories))
                {
                        if (IsBackup(assets, shader))
                        {
                                continue;
                        }

                        string text;
                        try
                        {
                                text = File.ReadAllText(shader);
                        }
                        catch (IOException)
                        {
                                continue;
                        }

                        if (!PlaceholderMarkers.Any(marker => text.Contains(marker, StringComparison.Ordinal)))
                        {
                                continue;
                        }

                        string? name = ReadShaderName(text);
                        if (name is null || !sources.TryGetValue(name, out ShaderSource? source))
                        {
                                continue;
                        }

                        string sourceText = File.ReadAllText(source.Path);
                        (string rewritten, int copied) = RewriteIncludes(sourceText, source, shader, assets, recoveredRoot);
                        File.WriteAllText(shader, rewritten, Utf8NoBom);
                        restored++;
                        includes += copied;
                }

                if (restored > 0)
                {
                        Logger.Info(LogCategory.Export,
                                $"Restored {restored} placeholder shader source(s) and {includes} include file(s).");
                }
        }

        private static List<string> CollectSourceRoots(string projectRoot)
        {
                List<string> roots = [];
                void Add(string path)
                {
                        if (Directory.Exists(path) && !roots.Contains(path, StringComparer.OrdinalIgnoreCase))
                        {
                                roots.Add(path);
                        }
                }

                Add(Path.Combine(projectRoot, "Library", "PackageCache"));
                Add(Path.Combine(projectRoot, "Assets", "TextMesh Pro", "Shaders"));
                Add(Path.Combine(projectRoot, "BuildChecks", "ShaderSources"));
                Add(Path.Combine(projectRoot, "..", "BuildChecks", "ShaderSources"));
                Add(Path.Combine(projectRoot, "..", "..", "BuildChecks", "ShaderSources"));

                string? configured = Environment.GetEnvironmentVariable("ARFIX_SHADER_SOURCES");
                if (!string.IsNullOrWhiteSpace(configured))
                {
                        foreach (string part in configured.Split(new[] { ';', Path.PathSeparator }, StringSplitOptions.RemoveEmptyEntries))
                        {
                                Add(part.Trim());
                        }
                }
                return roots;
        }

        private static Dictionary<string, ShaderSource> CollectShaderSources(List<string> roots)
        {
                Dictionary<string, ShaderSource> sources = new(StringComparer.Ordinal);
                foreach (string root in roots)
                {
                        foreach (string path in Directory.EnumerateFiles(root, "*.shader", SearchOption.AllDirectories))
                        {
                                string? name = ReadShaderName(File.ReadAllText(path));
                                if (name is not null && !sources.ContainsKey(name))
                                {
                                        sources[name] = new ShaderSource(path, root);
                                }
                        }
                }
                return sources;
        }

        private static (string Text, int Includes) RewriteIncludes(
                string text,
                ShaderSource source,
                string destination,
                string assets,
                string recoveredRoot)
        {
                int copied = 0;
                string updated = IncludeRegex.Replace(text, match =>
                {
                        string include = match.Groups[2].Value;
                        if (include.StartsWith("Packages/", StringComparison.Ordinal)
                                || include.StartsWith("Assets/", StringComparison.Ordinal))
                        {
                                return match.Value;
                        }

                        string? includePath = FindInclude(source, include);
                        if (includePath is null)
                        {
                                return match.Value;
                        }

                        string relative = Path.GetRelativePath(source.Root, includePath);
                        if (relative.StartsWith("..", StringComparison.Ordinal))
                        {
                                relative = Path.GetFileName(includePath);
                        }
                        string includeDestination = Path.Combine(recoveredRoot, SanitizeRootName(source.Root), relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(includeDestination)!);
                        if (!File.Exists(includeDestination)
                                || !File.ReadAllBytes(includeDestination).SequenceEqual(File.ReadAllBytes(includePath)))
                        {
                                File.Copy(includePath, includeDestination, true);
                        }

                        string relativeToShader = Path.GetRelativePath(Path.GetDirectoryName(destination)!, includeDestination)
                                .Replace('\\', '/');
                        copied++;
                        return match.Groups[1].Value + relativeToShader + match.Groups[3].Value;
                });
                return (updated, copied);
        }

        private static string? FindInclude(ShaderSource source, string include)
        {
                string candidate = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source.Path)!, include));
                if (File.Exists(candidate) && candidate.StartsWith(Path.GetFullPath(source.Root), StringComparison.OrdinalIgnoreCase))
                {
                        return candidate;
                }

                string fileName = Path.GetFileName(include);
                foreach (string path in Directory.EnumerateFiles(source.Root, fileName, SearchOption.AllDirectories))
                {
                        return path;
                }
                return null;
        }

        private static string SanitizeRootName(string root)
        {
                string name = new DirectoryInfo(root).Name;
                foreach (char invalid in Path.GetInvalidFileNameChars())
                {
                        name = name.Replace(invalid, '_');
                }
                return string.IsNullOrWhiteSpace(name) ? "Sources" : name;
        }

        private static bool HasPlaceholderShaders(string assets)
        {
                foreach (string shader in Directory.EnumerateFiles(assets, "*.shader", SearchOption.AllDirectories))
                {
                        if (IsBackup(assets, shader))
                        {
                                continue;
                        }
                        string text = File.ReadAllText(shader);
                        if (PlaceholderMarkers.Any(marker => text.Contains(marker, StringComparison.Ordinal)))
                        {
                                return true;
                        }
                }
                return false;
        }

        private static string? ReadShaderName(string text)
        {
                Match match = ShaderNameRegex.Match(text);
                return match.Success ? match.Groups[1].Value : null;
        }

        private static bool IsBackup(string assets, string path)
        {
                return path.Contains($"{Path.DirectorySeparatorChar}_arfix_backup{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                        || path.Contains($"{Path.AltDirectorySeparatorChar}_arfix_backup{Path.AltDirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
        }

        private sealed record ShaderSource(string Path, string Root);
}
