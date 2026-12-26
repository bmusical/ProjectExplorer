using ProjectExplorer.Core.Models;
using ProjectExplorer.Core.Services;
using ProjectExplorer.WinForms.Plugins;

namespace ProjectExplorer.WinForms;

/// <summary>
/// Scans folder references in a project or collection and lists true duplicates
/// (same SHA-256) and near-copies (same name and size, different hash).
/// </summary>
public sealed class DuplicateDetectorForm : Form
{
    private readonly NestPluginContext _context;
    private readonly ComboBox _cboProject;
    private readonly ComboBox _cboScope;
    private readonly Button _btnScan;
    private readonly Button _btnCancel;
    private readonly Label _lblStatus;
    private readonly TreeView _tree;
    private CancellationTokenSource? _cts;

    public DuplicateDetectorForm(NestPluginContext context)
    {
        _context = context;

        Text = "Find Duplicate Files";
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
        _btnScan = new Button { Text = "Scan", AutoSize = true };
        _btnCancel = new Button { Text = "Cancel", AutoSize = true, Enabled = false };
        _lblStatus = new Label
        {
            AutoSize = true,
            ForeColor = Color.FromArgb(104, 108, 116),
            Text = "Pick a project or collection, then Scan. True duplicates share a SHA-256 hash. Near-copies share a name and size but not a hash."
        };

        top.Controls.Add(new Label { Text = "Project", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        top.Controls.Add(_cboProject, 1, 0);
        top.Controls.Add(new Label { Text = "Scope", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 0);
        top.Controls.Add(_cboScope, 3, 0);
        top.Controls.Add(_btnScan, 1, 1);
        top.Controls.Add(_btnCancel, 2, 1);
        top.SetColumnSpan(_lblStatus, 4);
        top.Controls.Add(_lblStatus, 0, 2);

        _tree = new TreeView
        {
            Dock = DockStyle.Fill,
            HideSelection = false,
            ShowNodeToolTips = true
        };

        Controls.Add(_tree);
        Controls.Add(top);

        _cboProject.SelectedIndexChanged += (_, _) => FillScopes();
        _btnScan.Click += async (_, _) => await ScanAsync();
        _btnCancel.Click += (_, _) => _cts?.Cancel();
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

    private async Task ScanAsync()
    {
        if (_cboProject.SelectedItem is not ProjectItem projectItem)
            return;
        if (_cboScope.SelectedItem is not ScopeItem scope)
            return;

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _btnScan.Enabled = false;
        _btnCancel.Enabled = true;
        _tree.Nodes.Clear();
        _lblStatus.Text = "Scanning…";

        var progress = new Progress<string>(text =>
        {
            if (!IsDisposed)
                _lblStatus.Text = text;
        });

        try
        {
            var result = await Task.Run(
                () => DuplicateDetector.Scan(projectItem.Project, scope.CollectionId, progress, token),
                token);

            ShowResult(result, scope.Name);
        }
        catch (OperationCanceledException)
        {
            _lblStatus.Text = "Scan cancelled.";
        }
        catch (Exception ex)
        {
            _lblStatus.Text = "Scan failed.";
            MessageBox.Show(this, ex.Message, "Find Duplicate Files", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _btnScan.Enabled = true;
            _btnCancel.Enabled = false;
        }
    }

    private void ShowResult(DuplicateScanResult result, string scopeName)
    {
        _tree.BeginUpdate();
        _tree.Nodes.Clear();

        var dupRoot = new TreeNode($"True duplicates ({result.Duplicates.Count})");
        foreach (var group in result.Duplicates)
        {
            var driveNote = group.CrossesDrives ? "across drives" : "same drive";
            var node = new TreeNode($"{group.Copies.Count} copies, {FormatSize(group.Size)}, {driveNote}")
            {
                ToolTipText = group.Sha256
            };
            foreach (var copy in group.Copies)
                node.Nodes.Add(new TreeNode(copy.Path) { ToolTipText = copy.FolderReferencePath });
            dupRoot.Nodes.Add(node);
        }

        var nearRoot = new TreeNode($"Near-copies ({result.NearCopies.Count})");
        foreach (var group in result.NearCopies)
        {
            var driveNote = group.CrossesDrives ? "across drives" : "same drive";
            var node = new TreeNode($"{group.FileName}: {group.Copies.Count} copies, {FormatSize(group.Size)}, {driveNote}");
            foreach (var copy in group.Copies)
                node.Nodes.Add(new TreeNode($"{copy.Path}  [{copy.Sha256[..12]}]") { ToolTipText = copy.Sha256 });
            nearRoot.Nodes.Add(node);
        }

        _tree.Nodes.Add(dupRoot);
        _tree.Nodes.Add(nearRoot);
        dupRoot.Expand();
        _tree.EndUpdate();

        _lblStatus.Text =
            $"{scopeName}: scanned {result.FoldersScanned} folder reference(s), {result.FilesScanned} file(s), hashed {result.FilesHashed}. " +
            $"{result.Duplicates.Count} duplicate group(s), {result.NearCopies.Count} near-copy group(s).";
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.#} KB";
        return $"{bytes / (1024.0 * 1024.0):0.#} MB";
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
