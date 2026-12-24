namespace ProjectExplorer.WinForms.Plugins;

/// <summary>
/// First-party, in-process plugin. Version 2 ships only plugins that come with
/// the app; third-party loading stays out of scope.
/// </summary>
public interface INestPlugin
{
    string Id { get; }
    string DisplayName { get; }
    ToolStripMenuItem CreateMenuItem(NestPluginContext context);
}
