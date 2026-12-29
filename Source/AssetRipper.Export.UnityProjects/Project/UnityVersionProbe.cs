using AssetRipper.Import.Structure.Platforms;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using System.Text;
using System.Text.RegularExpressions;

namespace AssetRipper.Export.UnityProjects.Project;

/// <summary>
/// Reads the Unity version string embedded in the player's serialized files
/// (<c>globalgamemanagers</c>, <c>resources.assets</c>). AssetRipper already
/// extracts it into <see cref="GameData.ProjectVersion"/>; this lets the export
/// verify that value against the raw files.
/// </summary>
public static class UnityVersionProbe
{
	private static readonly Regex VersionRegex = new(
		@"(\d{1,4}\.\d+\.\d+[abfpx]\d+)",
		RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly string[] VersionFileNames = ["globalgamemanagers", "resources.assets"];

	public static UnityVersion? ProbeGameData(GameData gameData)
	{
		PlatformGameStructure? platform = gameData.PlatformStructure;
		if (platform is null)
		{
			return null;
		}
		foreach (string dataPath in platform.DataPaths)
		{
			UnityVersion? version = ProbeDataFolder(platform, dataPath);
			if (version is not null)
			{
				return version;
			}
		}
		if (!string.IsNullOrEmpty(platform.GameDataPath))
		{
			return ProbeDataFolder(platform, platform.GameDataPath!);
		}
		return null;
	}

	public static UnityVersion? ProbeDataFolder(PlatformGameStructure platform, string folder)
	{
		foreach (string name in VersionFileNames)
		{
			string path = platform.FileSystem.Path.Join(folder, name);
			UnityVersion? version = ProbeFile(platform.FileSystem, path);
			if (version is not null)
			{
				return version;
			}
		}
		return null;
	}

	public static UnityVersion? ProbeFile(FileSystem fileSystem, string path)
	{
		if (!fileSystem.File.Exists(path))
		{
			return null;
		}
		byte[] buffer = new byte[512];
		using Stream stream = fileSystem.File.OpenRead(path);
		int read = stream.Read(buffer, 0, buffer.Length);
		return Probe(buffer.AsSpan(0, read));
	}

	public static UnityVersion? Probe(ReadOnlySpan<byte> blob)
	{
		if (blob.IsEmpty)
		{
			return null;
		}
		string text = Encoding.ASCII.GetString(blob);
		Match match = VersionRegex.Match(text);
		if (!match.Success)
		{
			return null;
		}
		try
		{
			return UnityVersion.Parse(match.Groups[1].Value);
		}
		catch
		{
			return null;
		}
	}
}
