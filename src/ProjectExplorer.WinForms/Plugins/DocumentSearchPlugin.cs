namespace ProjectExplorer.WinForms.Plugins;

/// <summary>
/// File ▸ Search Document Contents… — keyword search inside PDF and Office files.
/// </summary>
public sealed class DocumentSearchPlugin : INestPlugin
{
    private DocumentSearchForm? _form;

    public string Id => "search-document-contents";
    public string DisplayName => "Search Document Contents";

    public ToolStripMenuItem CreateMenuItem(NestPluginContext context)
    {
        var item = new ToolStripMenuItem("Search Document &Contents...");
        item.Click += (_, _) => Open(context);
        return item;
    }

    private void Open(NestPluginContext context)
    {
        if (_form == null || _form.IsDisposed)
        {
            _form = new DocumentSearchForm(context);
            _form.Show(context.Owner);
        }
        else
        {
            _form.Activate();
        }
    }
}
