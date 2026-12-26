namespace ProjectExplorer.WinForms.Plugins;

/// <summary>
/// Loads the plugins that ship with Project Nest Explorer and adds their
/// File-menu commands. No external assemblies are loaded.
/// </summary>
public sealed class NestPluginHost
{
    private readonly IReadOnlyList<INestPlugin> _plugins;

    public NestPluginHost(IEnumerable<INestPlugin> plugins)
    {
        _plugins = plugins.ToList();
    }

    public static NestPluginHost CreateDefault() =>
        new([new FindUnsurfacedFoldersPlugin(), new DuplicateDetectorPlugin(), new DocumentSearchPlugin()]);

    public void InstallFileMenuItems(ToolStripMenuItem fileMenu, NestPluginContext context)
    {
        var insertAt = IndexAfterSearch(fileMenu);
        foreach (var plugin in _plugins)
        {
            fileMenu.DropDownItems.Insert(insertAt, plugin.CreateMenuItem(context));
            insertAt++;
        }

        if (_plugins.Count > 0)
            fileMenu.DropDownItems.Insert(insertAt, new ToolStripSeparator());
    }

    private static int IndexAfterSearch(ToolStripMenuItem fileMenu)
    {
        for (var i = 0; i < fileMenu.DropDownItems.Count; i++)
        {
            if (fileMenu.DropDownItems[i].Text?.Contains("Search", StringComparison.OrdinalIgnoreCase) == true)
                return i + 1;
        }

        return Math.Min(2, fileMenu.DropDownItems.Count);
    }
}
