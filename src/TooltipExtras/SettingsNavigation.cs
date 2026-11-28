using Dalamud.Interface;
using MinasisUI.Workspace;
namespace TooltipExtras;

internal static class SettingsNavigation
{
    private static WorkspacePage[] Pages => [
        new("general",PluginText.Get("General"),FontAwesomeIcon.Cog,[]),
        new("display",PluginText.Get("Display"),FontAwesomeIcon.Eye,[]),
        new("providers",PluginText.Get("Features"),FontAwesomeIcon.Check,[new("plugins",PluginText.Get("Plugins")),new("details",PluginText.Get("Details"))]),
        new("diagnostics",PluginText.Get("Debug"),FontAwesomeIcon.InfoCircle,[new("status",PluginText.Get("Status")),new("rejected",PluginText.Get("UnseparatedText")),new("files",PluginText.Get("CollectAndSave"))])
    ];
    internal static WorkspaceDefinition Definition(string version)=>new("TooltipExtras.Settings","Tooltip Extras","Tooltip Extras",version,Pages);
    internal static string Title(WorkspaceDefinition definition, WorkspaceState state)
    {
        var page=definition.Pages.First(p=>p.Id==state.PageId);
        return page.Tabs.FirstOrDefault(t=>t.Id==state.TabId)?.Label??page.Label;
    }
}
