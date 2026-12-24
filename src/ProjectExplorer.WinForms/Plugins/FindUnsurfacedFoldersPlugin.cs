using ProjectExplorer.WinForms;

namespace ProjectExplorer.WinForms.Plugins;

/// <summary>
/// File ▸ Find Unsurfaced Folders… — lists disk folders that no project
/// currently references, and assigns chosen folders to a project or collection.
/// </summary>
public sealed class FindUnsurfacedFoldersPlugin : INestPlugin
{
    private UnsurfacedFolderFinderForm? _form;

    public string Id => "find-unsurfaced-folders";
    public string DisplayName => "Find Unsurfaced Folders";

    public ToolStripMenuItem CreateMenuItem(NestPluginContext context)
    {
        var item = new ToolStripMenuItem("&Find Unsurfaced Folders...");
        item.Click += (_, _) => Open(context);
        return item;
    }

    private void Open(NestPluginContext context)
    {
        if (_form == null || _form.IsDisposed)
        {
            _form = new UnsurfacedFolderFinderForm(context);
            _form.Show(context.Owner);
        }
        else
        {
            _form.Activate();
        }
    }
}
