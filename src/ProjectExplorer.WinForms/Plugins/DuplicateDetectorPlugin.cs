namespace ProjectExplorer.WinForms.Plugins;

/// <summary>
/// File ▸ Find Duplicate Files… — hashes files under folder references and
/// reports true duplicates and near-copies.
/// </summary>
public sealed class DuplicateDetectorPlugin : INestPlugin
{
    private DuplicateDetectorForm? _form;

    public string Id => "find-duplicate-files";
    public string DisplayName => "Find Duplicate Files";

    public ToolStripMenuItem CreateMenuItem(NestPluginContext context)
    {
        var item = new ToolStripMenuItem("Find &Duplicate Files...");
        item.Click += (_, _) => Open(context);
        return item;
    }

    private void Open(NestPluginContext context)
    {
        if (_form == null || _form.IsDisposed)
        {
            _form = new DuplicateDetectorForm(context);
            _form.Show(context.Owner);
        }
        else
        {
            _form.Activate();
        }
    }
}
