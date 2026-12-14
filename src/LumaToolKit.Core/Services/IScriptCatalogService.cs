using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Enumerates script files stored inside ../Scripts/ on the USB toolkit.
/// </summary>
public interface IScriptCatalogService
{
    IReadOnlyList<ScriptFileInfo> ListScripts();
}
