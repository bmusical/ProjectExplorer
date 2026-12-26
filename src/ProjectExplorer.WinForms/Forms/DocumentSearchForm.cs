using ProjectExplorer.Core.Models;
using ProjectExplorer.Core.Services;
using ProjectExplorer.WinForms.Plugins;

namespace ProjectExplorer.WinForms;

/// <summary>
/// Searches text inside PDF, Word, Excel, and PowerPoint files under folder references.
/// </summary>
public sealed class DocumentSearchForm : Form
{
    private readonly NestPluginContext _context;
    private readonly ComboBox _cboProject;
    private readonly ComboBox _cboScope;
    private readonly TextBox _txtQuery;
    private readonly Button _btnSearch;
    private readonly Button _btnCancel;
    private readonly Label _lblStatus;
    private readonly ListView _list;
    private CancellationTokenSource? _cts;

    public DocumentSearchForm(NestPluginContext context)
    {
        _context = context;

        Text = "Search Document Contents";
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9F);
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        Size = new Size(920, 640);
        MinimumSize = new Size(720, 480);
        ShowIcon = false;
        ShowInTaskbar = false;

        var top = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(12),
            ColumnCount = 4,
            RowCount = 3
        };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        _cboProject = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        _cboScope = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        _txtQuery = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Keyword or phrase" };
        _btnSearch = new Button { Text = "Search", AutoSize = true };
        _btnCancel = new Button { Text = "Cancel", AutoSize = true, Enabled = false };
        _lblStatus = new Label
        {
            AutoSize = true,
            ForeColor = Color.FromArgb(104, 108, 116),
            Text = "Searches PDF, Word (.docx), Excel (.xlsx), and PowerPoint (.pptx) files inside folder references."
        };

        top.Controls.Add(new Label { Text = "Project", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        top.Controls.Add(_cboProject, 1, 0);
        top.Controls.Add(new Label { Text = "Scope", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 0);
        top.Controls.Add(_cboScope, 3, 0);
        top.SetColumnSpan(_txtQuery, 2);
        top.Controls.Add(_txtQuery, 0, 1);
        top.Controls.Add(_btnSearch, 2, 1);
        top.Controls.Add(_btnCancel, 3, 1);
        top.SetColumnSpan(_lblStatus, 4);
        top.Controls.Add(_lblStatus, 0, 2);

        _list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            HideSelection = false
        };
        _list.Columns.Add("File", 420);
        _list.Columns.Add("Match", 440);

        Controls.Add(_list);
        Controls.Add(top);

        _cboProject.SelectedIndexChanged += (_, _) => FillScopes();
        _btnSearch.Click += async (_, _) => await SearchAsync();
        _btnCancel.Click += (_, _) => _cts?.Cancel();
        _txtQuery.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                await SearchAsync();
            }
        };
        _list.DoubleClick += (_, _) => OpenSelected();
        Load += (_, _) => FillProjects();
        FormClosing += (_, _) => _cts?.Cancel();
    }

    private void FillProjects()
    {
        _cboProject.Items.Clear();
        foreach (var project in _context.ProjectManager.Projects)
            _cboProject.Items.Add(new ProjectItem(project));

        var current = _context.GetCurrentProject();
        if (current is not null)
        {
            for (var i = 0; i < _cboProject.Items.Count; i++)
            {
                if (_cboProject.Items[i] is ProjectItem item && item.Project.Id == current.Id)
                {
                    _cboProject.SelectedIndex = i;
                    break;
                }
            }
        }

        if (_cboProject.SelectedIndex < 0 && _cboProject.Items.Count > 0)
            _cboProject.SelectedIndex = 0;
    }

    private void FillScopes()
    {
        _cboScope.Items.Clear();
        if (_cboProject.SelectedItem is not ProjectItem selected)
            return;

        _cboScope.Items.Add(new ScopeItem("Entire project", null));
        AddCollections(selected.Project.Children, "");
        _cboScope.SelectedIndex = 0;
    }

    private void AddCollections(IEnumerable<ProjectChild> children, string prefix)
    {
        foreach (var child in children.OfType<Collection>().OrderBy(c => c.SortOrder))
        {
            var label = string.IsNullOrEmpty(prefix) ? child.Name : $"{prefix} / {child.Name}";
            _cboScope.Items.Add(new ScopeItem(label, child.Id));
            AddCollections(child.Children, label);
        }
    }

    private async Task SearchAsync()
    {
        if (_cboProject.SelectedItem is not ProjectItem projectItem)
            return;
        if (_cboScope.SelectedItem is not ScopeItem scope)
            return;

        var query = _txtQuery.Text.Trim();
        if (query.Length == 0)
            return;

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _btnSearch.Enabled = false;
        _btnCancel.Enabled = true;
        _list.Items.Clear();
        _lblStatus.Text = "Searching…";

        var progress = new Progress<string>(text =>
        {
            if (!IsDisposed)
                _lblStatus.Text = text;
        });

        try
        {
            var hits = await Task.Run(
                () => DocumentContentSearch.Search(projectItem.Project, query, scope.CollectionId, progress, token),
                token);

            foreach (var hit in hits)
            {
                var item = new ListViewItem(hit.Path) { Tag = hit.Path, ToolTipText = hit.FolderReferencePath };
                item.SubItems.Add(hit.Snippet);
                _list.Items.Add(item);
            }

            _lblStatus.Text = $"{scope.Name}: {hits.Count} document(s) contain \"{query}\".";
        }
        catch (OperationCanceledException)
        {
            _lblStatus.Text = "Search cancelled.";
        }
        catch (Exception ex)
        {
            _lblStatus.Text = "Search failed.";
            MessageBox.Show(this, ex.Message, "Search Document Contents", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _btnSearch.Enabled = true;
            _btnCancel.Enabled = false;
        }
    }

    private void OpenSelected()
    {
        if (_list.SelectedItems.Count == 0)
            return;
        if (_list.SelectedItems[0].Tag is string path && File.Exists(path))
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
    }

    private sealed record ProjectItem(Project Project)
    {
        public override string ToString() => Project.Name;
    }

    private sealed record ScopeItem(string Name, Guid? CollectionId)
    {
        public override string ToString() => Name;
    }
}
