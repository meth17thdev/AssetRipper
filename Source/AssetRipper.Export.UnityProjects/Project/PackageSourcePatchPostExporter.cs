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
/// Applies the small package-source compatibility patches that Unity projects
/// rebuilt from a game need when game assemblies introduce global types such as
/// <c>Direction</c> or extension methods such as <c>GetUniversalAdditionalCameraData</c>.
/// Package sources are only patched when <c>Library/PackageCache</c> already
/// exists (i.e. the export target has been imported at least once).
/// </summary>
public sealed class PackageSourcePatchPostExporter : IPostExporter
{
        private static readonly UTF8Encoding Utf8NoBom = new(false);
        private static readonly Regex TmpExtensionRegex = new(
                @"(?<![\w.])(?<receiver>(?!TMPro_ExtensionMethods\b)[A-Za-z_]\w*(?:\.[A-Za-z_]\w*|\[[^\]\r\n]+\])*)\.(?<method>Compare|MinAlpha|Multiply)\((?<argument>[^\r\n()]*)\)",
                RegexOptions.Compiled);
        private static readonly Regex ExistingTmpStaticRegex = new(
                @"TMPro_ExtensionMethods\.(?:Compare|MinAlpha|Multiply)\(",
                RegexOptions.Compiled);

        public void DoPostExport(GameData gameData, FullConfiguration settings, FileSystem fileSystem)
        {
                if (!settings.ExportSettings.RestoreUnityPackages)
                {
                        return;
                }

                string cache = Path.Combine(settings.ProjectRootPath, "Library", "PackageCache");
                if (!Directory.Exists(cache))
                {
                        Logger.Info(LogCategory.Export,
                                "Library/PackageCache is not present yet; package-source patches will be applied by arfix after the first import.");
                        return;
                }

                int patched = 0;
                try
                {
                        patched += PatchBurst(cache);
                        patched += PatchCore(cache);
                        patched += PatchUrp(cache);
                        patched += PatchShaderGraph(cache);
                        patched += PatchTextMeshPro(cache);
                }
                catch (Exception exception)
                {
                        Logger.Warning(LogCategory.Export,
                                $"Package-source compatibility patches could not be applied: {exception.Message}");
                }
                if (patched > 0)
                {
                        Logger.Info(LogCategory.Export, $"Applied {patched} package-source compatibility patch(es).");
                }
        }

        private static int PatchBurst(string cache)
        {
                string? package = FindPackage(cache, "com.unity.burst");
                if (package is null)
                {
                        return 0;
                }
                return PatchFile(
                        Path.Combine(package, "Runtime", "BurstCompilerOptions.cs"),
                        "                // By default, burst is enabled as well as safety checks\n"
                        + "                EnableBurstCompilation = true;",
                        "                // Keep editor-only package jobs managed while reconstructing the project.\n"
                        + "                // This avoids a Burst metadata hash failure in the URP editor assembly.\n"
                        + "#if UNITY_EDITOR\n"
                        + "                EnableBurstCompilation = false;\n"
                        + "#else\n"
                        + "                EnableBurstCompilation = true;\n"
                        + "#endif",
                        1);
        }

        private static int PatchCore(string cache)
        {
                string? package = FindPackage(cache, "com.unity.render-pipelines.core");
                if (package is null)
                {
                        return 0;
                }
                string path = Path.Combine(package, "Runtime", "Common", "CoreUnsafeUtils.cs");
                return PatchFile(path, "supportArray.ResizeArray(arr.Length);", "ArrayExtensions.ResizeArray(ref supportArray, arr.Length);", 1)
                        + PatchFile(path, "supportArray.ResizeArray((int)supportSize);", "ArrayExtensions.ResizeArray(ref supportArray, (int)supportSize);", 1)
                        + PatchFile(path, "arr.CopyTo<int>(copy, arr.Length);", "CoreUnsafeUtils.CopyTo<int>(arr, copy, arr.Length);", 1);
        }

        private static int PatchUrp(string cache)
        {
                string? package = FindPackage(cache, "com.unity.render-pipelines.universal");
                if (package is null)
                {
                        return 0;
                }

                int count = 0;
                count += PatchFile(
                        Path.Combine(package, "Runtime", "UniversalAdditionalCameraData.cs"),
                        "camera.GetUniversalAdditionalCameraData()",
                        "CameraExtensions.GetUniversalAdditionalCameraData(camera)",
                        4);
                count += PatchFile(
                        Path.Combine(package, "Runtime", "UniversalRenderPipelineCore.cs"),
                        "light.GetUniversalAdditionalLightData()",
                        "LightExtensions.GetUniversalAdditionalLightData(light)",
                        1);
                string deferred = Path.Combine(package, "Runtime", "DeferredLights.cs");
                count += PatchFile(
                        deferred,
                        "lightData.visibleLights[lightData.mainLightIndex].light.GetUniversalAdditionalLightData()",
                        "LightExtensions.GetUniversalAdditionalLightData(lightData.visibleLights[lightData.mainLightIndex].light)",
                        1);
                count += PatchFile(
                        deferred,
                        "light.GetUniversalAdditionalLightData()",
                        "LightExtensions.GetUniversalAdditionalLightData(light)",
                        3);
                count += PatchFile(
                        Path.Combine(package, "Runtime", "ForwardLights.cs"),
                        "light.GetUniversalAdditionalLightData()",
                        "LightExtensions.GetUniversalAdditionalLightData(light)",
                        1);
                return count;
        }

        private static int PatchShaderGraph(string cache)
        {
                string? package = FindPackage(cache, "com.unity.shadergraph");
                if (package is null)
                {
                        return 0;
                }

                int count = 0;
                string views = Path.Combine(package, "Editor", "Drawing", "Views");
                foreach (string file in new[] { "ShaderPort.cs", "GraphEditorView.cs", "ContextView.cs" })
                {
                        count += PatchDirectionAlias(Path.Combine(views, file));
                }
                return count;
        }

        private static int PatchTextMeshPro(string cache)
        {
                string? package = FindPackage(cache, "com.unity.textmeshpro");
                if (package is null)
                {
                        return 0;
                }

                string runtime = Path.Combine(package, "Scripts", "Runtime");
                int count = 0;
                count += PatchTmpExtensions(Path.Combine(runtime, "TMP_CharacterInfo.cs"), 1);
                count += PatchTmpExtensions(Path.Combine(runtime, "TMP_Text.cs"), 19);
                count += PatchTmpExtensions(Path.Combine(runtime, "TMPro_Private.cs"), 1);
                count += PatchTmpExtensions(Path.Combine(runtime, "TMPro_UGUI_Private.cs"), 1);
                return count;
        }

        private static int PatchTmpExtensions(string path, int expected)
        {
                if (!File.Exists(path))
                {
                        return 0;
                }
                string text = File.ReadAllText(path);
                if (ExistingTmpStaticRegex.Matches(text).Count >= expected)
                {
                        return 0;
                }

                MatchCollection matches = TmpExtensionRegex.Matches(text);
                if (matches.Count != expected)
                {
                        Logger.Warning(LogCategory.Export,
                                $"TMP compatibility patch expected {expected} extension call(s) in '{Path.GetFileName(path)}', found {matches.Count}; left unchanged.");
                        return 0;
                }

                string updated = TmpExtensionRegex.Replace(text, static match =>
                        $"TMPro_ExtensionMethods.{match.Groups["method"].Value}({match.Groups["receiver"].Value}, {match.Groups["argument"].Value})");
                File.WriteAllText(path, updated, Utf8NoBom);
                return 1;
        }

        private static int PatchDirectionAlias(string path)
        {
                if (!File.Exists(path))
                {
                        return 0;
                }
                string text = File.ReadAllText(path);
                const string alias = "using GraphViewDirection = UnityEditor.Experimental.GraphView.Direction;";
                if (text.Contains(alias, StringComparison.Ordinal))
                {
                        return 0;
                }

                Match ns = Regex.Match(text, @"(?m)^namespace\s");
                if (!ns.Success)
                {
                        return 0;
                }

                string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
                string updated = Regex.Replace(text, @"(?<![\w.])Direction\b", "GraphViewDirection");
                updated = updated.Insert(ns.Index, alias + newline);
                File.WriteAllText(path, updated, Utf8NoBom);
                return 1;
        }

        private static int PatchFile(string path, string original, string replacement, int expected)
        {
                if (!File.Exists(path))
                {
                        return 0;
                }

                string text = File.ReadAllText(path);
                string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
                string normalized = text.Replace("\r\n", "\n");
                if (normalized.Contains(replacement, StringComparison.Ordinal))
                {
                        return 0;
                }

                int occurrences = CountOccurrences(normalized, original);
                if (occurrences != expected)
                {
                        Logger.Warning(LogCategory.Export,
                                $"Package compatibility patch expected {expected} occurrence(s) in '{Path.GetFileName(path)}', found {occurrences}; left unchanged.");
                        return 0;
                }

                string patched = normalized.Replace(original, replacement, StringComparison.Ordinal);
                if (newline != "\n")
                {
                        patched = patched.Replace("\n", newline);
                }
                File.WriteAllText(path, patched, Utf8NoBom);
                return 1;
        }

        private static int CountOccurrences(string text, string value)
        {
                int count = 0;
                int index = 0;
                while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
                {
                        count++;
                        index += value.Length;
                }
                return count;
        }

        private static string? FindPackage(string cache, string name)
        {
                if (!Directory.Exists(cache))
                {
                        return null;
                }
                return Directory.EnumerateDirectories(cache, name + "@*")
                        .OrderByDescending(static path => path, StringComparer.OrdinalIgnoreCase)
                        .FirstOrDefault();
        }
}
