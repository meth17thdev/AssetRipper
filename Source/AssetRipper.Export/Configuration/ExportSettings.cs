using AssetRipper.Import.Logging;

namespace AssetRipper.Export.Configuration;

public sealed record class ExportSettings
{
	/// <summary>
	/// The file format that audio clips get exported in. Recommended: Ogg
	/// </summary>
	public AudioExportFormat AudioExportFormat { get; set; } = AudioExportFormat.Default;

	/// <summary>
	/// The file format that images (like textures) get exported in.
	/// </summary>
	public ImageExportFormat ImageExportFormat { get; set; } = ImageExportFormat.Png;

	/// <summary>
	/// The file format that images (like textures) get exported in.
	/// </summary>
	public LightmapTextureExportFormat LightmapTextureExportFormat { get; set; } = LightmapTextureExportFormat.Yaml;

	/// <summary>
	/// How are MonoScripts exported? Recommended: Decompiled
	/// </summary>
	public ScriptExportMode ScriptExportMode { get; set; } = ScriptExportMode.Hybrid;

	/// <summary>
	/// The C# language version of decompiled scripts.
	/// </summary>
	public ScriptLanguageVersion ScriptLanguageVersion { get; set; } = ScriptLanguageVersion.AutoSafe;

	/// <summary>
	/// If true, type references in scripts are fully qualified.
	/// </summary>
	public bool ScriptTypesFullyQualified { get; set; } = false;

	/// <summary>
	/// How to export shaders?
	/// </summary>
	public ShaderExportMode ShaderExportMode { get; set; } = ShaderExportMode.Decompile;

	/// <summary>
	/// Should sprites be exported as a texture? Recommended: Native
	/// </summary>
	public SpriteExportMode SpriteExportMode { get; set; } = SpriteExportMode.Yaml;

	/// <summary>
	/// How are text assets exported?
	/// </summary>
	public TextExportMode TextExportMode { get; set; } = TextExportMode.Parse;

	public bool ExportUnreadableAssets { get; set; } = false;

	/// <summary>
	/// If true, the original texture extension (when available) will be preferred over the selected <see cref="ImageExportFormat"/>.
	/// </summary>
	public bool PreferOriginalTextureExtension { get; set; } = true;

	public bool SaveSettingsToDisk { get; set; }

	/// <summary>Detect and restore the Unity packages the game used (URP, uGUI, TextMeshPro, ...).</summary>
	public bool RestoreUnityPackages { get; set; } = true;

	/// <summary>Move exported copies of package assemblies out of Assets/ so the package is used.</summary>
	public bool PruneExportedPackageAssemblies { get; set; } = true;

	/// <summary>Repair URP/HDRP pipeline asset script GUIDs and GraphicsSettings wiring.</summary>
	public bool RepairRenderPipeline { get; set; } = true;

	/// <summary>
	/// Export into a sibling staging directory and replace the existing
	/// ExportedProject only after every exporter/post-exporter succeeded.
	/// A failure leaves the previous project untouched and writes
	/// _arfix_backup/arfix_error.log.
	/// </summary>
	public bool TransactionalExport { get; set; } = false;

	/// <summary>
	/// CelSector preset: Unity 2022.3 URP 2D/TMP/Spine, Hybrid scripts and
	/// the package versions the game was built with. Renderer2DData is
	/// preserved independently of this flag.
	/// </summary>
	public bool CelSectorProfile { get; set; } = false;

	public string? LanguageCode { get; set; }

	public void Log()
	{
		Logger.Info(LogCategory.General, $"{nameof(AudioExportFormat)}: {AudioExportFormat}");
		Logger.Info(LogCategory.General, $"{nameof(ImageExportFormat)}: {ImageExportFormat}");
		Logger.Info(LogCategory.General, $"{nameof(LightmapTextureExportFormat)}: {LightmapTextureExportFormat}");
		Logger.Info(LogCategory.General, $"{nameof(ScriptExportMode)}: {ScriptExportMode}");
		Logger.Info(LogCategory.General, $"{nameof(ScriptLanguageVersion)}: {ScriptLanguageVersion}");
		Logger.Info(LogCategory.General, $"{nameof(ShaderExportMode)}: {ShaderExportMode}");
		Logger.Info(LogCategory.General, $"{nameof(SpriteExportMode)}: {SpriteExportMode}");
		Logger.Info(LogCategory.General, $"{nameof(TextExportMode)}: {TextExportMode}");
		Logger.Info(LogCategory.General, $"{nameof(ExportUnreadableAssets)}: {ExportUnreadableAssets}");
		Logger.Info(LogCategory.General, $"{nameof(PreferOriginalTextureExtension)}: {PreferOriginalTextureExtension}");
		Logger.Info(LogCategory.General, $"{nameof(RestoreUnityPackages)}: {RestoreUnityPackages}");
		Logger.Info(LogCategory.General, $"{nameof(PruneExportedPackageAssemblies)}: {PruneExportedPackageAssemblies}");
		Logger.Info(LogCategory.General, $"{nameof(RepairRenderPipeline)}: {RepairRenderPipeline}");
		Logger.Info(LogCategory.General, $"{nameof(TransactionalExport)}: {TransactionalExport}");
		Logger.Info(LogCategory.General, $"{nameof(CelSectorProfile)}: {CelSectorProfile}");
	}
}
