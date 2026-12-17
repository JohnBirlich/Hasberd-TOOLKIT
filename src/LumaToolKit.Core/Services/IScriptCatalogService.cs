using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>Enumerates script files stored inside Scripts on the active toolkit.</summary>
public interface IScriptCatalogService
{
    ScriptCatalogResult ListScripts();
}

public sealed record ScriptCatalogResult(IReadOnlyList<ScriptFileInfo> Files, IReadOnlyList<string> Warnings);
