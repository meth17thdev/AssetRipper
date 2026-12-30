using System.Text;
using AssetRipper.Assets;
using AssetRipper.Export.Modules.Shaders.Exporters;
using AssetRipper.Export.Modules.Shaders.Exporters.DirectX;
using AssetRipper.Import.Logging;
using AssetRipper.IO.Files;
using AssetRipper.SourceGenerated.Classes.ClassID_48;
using AssetRipper.SourceGenerated.Extensions.Enums.Shader;
using ShaderRipper;

namespace AssetRipper.Export.UnityProjects.Shaders;

/// <summary>
/// Decompiles a shader asset with ShaderRipper: the serialized ShaderLab structure plus
/// the compiled programs, translated back to HLSL/GLSL. Falls back to a GLSL disassembly
/// when the translator declines a shader.
/// </summary>
public sealed class ShaderRipperExporter : ShaderExporterBase
{
	private static ShaderDisassemblyExporter? _fallbackExporter;
	private static int _reported;
	
	public override bool Export(IExportContainer container, IUnityObjectBase asset, string path, FileSystem fileSystem)
	{
		if (TryProduce(asset, out string? text))
		{
			using Stream stream = fileSystem.File.Create(path);
			using StreamWriter writer = new(stream, new UTF8Encoding(false));
			writer.Write(text);
			return true;
		}
		
		try
		{
			_fallbackExporter ??= new ShaderDisassemblyExporter();
			return _fallbackExporter.Export(container, asset, path, fileSystem);
		}
		catch (Exception e)
		{
			Logger.Warning(LogCategory.Export, $"[ShaderRipper] disassembly export failed: {e.GetType().Name}: {e.Message}");
			return false;
		}
	}
	
	public static string? TryDecompile(IUnityObjectBase asset)
	{
		return TryProduce(asset, out string? text) ? text : null;
	}
	
	private static bool TryProduce(IUnityObjectBase asset, out string? text)
	{
		text = null;
		if (asset is not IShader shader)
		{
			return false;
		}
		
		try
		{
			ShaderModel? model = ShaderModelBridge.From(shader, PlatformExporter);
			if (model is not null)
			{
				ShaderResult result = ShaderDecompiler.Translate(model);
				if (result.Ok && !string.IsNullOrEmpty(result.ShaderLab))
				{
					text = result.ShaderLab;
					return true;
				}
				if (result.Notes.Count > 0 && _reported++ < 10)
				{
					Logger.Info(LogCategory.Export, $"[ShaderRipper] {shader.Name}: {string.Join("; ", result.Notes)}");
				}
			}
		}
		catch (Exception e)
		{
			Logger.Warning(LogCategory.Export, $"[ShaderRipper] {shader.Name}: {e.GetType().Name}: {e.Message}");
		}
		
		try
		{
			using MemoryStream stream = new();
			new ShaderDisassemblyExporter().ExportRawText(shader, stream);
			string raw = Encoding.UTF8.GetString(stream.ToArray());
			if (string.IsNullOrWhiteSpace(raw))
			{
				return false;
			}
			text = raw;
			return true;
		}
		catch (Exception e)
		{
			Logger.Warning(LogCategory.Export, $"[ShaderRipper] disassembly failed for {shader.Name}: {e.GetType().Name}: {e.Message}");
			return false;
		}
	}
	
	private static ShaderTextExporter PlatformExporter(GPUPlatform platform) => platform switch
	{
		GPUPlatform.D3D9 or GPUPlatform.D3D11 or GPUPlatform.D3D11_9x => new ShaderDXExporter(platform),
		GPUPlatform.Vulkan => new ShaderUnknownExporter(platform),
		GPUPlatform.Gles3x or GPUPlatform.GlCore or GPUPlatform.None => new ShaderGLESExporter(),
		GPUPlatform.Metal => new ShaderMetalExporter(),
		_ => new ShaderUnknownExporter(platform),
	};
}
