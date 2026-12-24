using ProjectExplorer.Core.Models;
using ProjectExplorer.Core.Services;
using ProjectExplorer.Shell;
using ProjectExplorer.WinForms.Plugins;

namespace ProjectExplorer.WinForms;

/// <summary>
/// Modeless window that scans a disk folder for directories not yet referenced
/// by any project, then assigns chosen folders to a project or collection.
/// Adding a folder stores a reference only; nothing on disk is moved or copied.
/// </summary>
public sealed class UnsurfacedFolderFinderForm : Form
{
    private readonly NestPluginContext _context;
    private readonly TextBox _txtRoot;
    private readonly ComboBox _cboMedia;
    private readonly CheckBox _chkIncludeCovered;
    private readonly Button _btnScan;
    private readonly Button _btnCancelScan;
    private readonly Button _btnAssign;
    private readonly TreeView _diskTree;
    private readonly TreeView _nestTree;
    private readonly Label _lblStatus;
    private readonly ImageList _icons;
    private readonly SplitContainer _split;

    private CancellationTokenSource? _scanCts;
    private bool _scanning;
    private bool _suppressCheck;

    public UnsurfacedFolderFinderForm(NestPluginContext context)
    {
        _context = context;

        Text = "Find Unsurfaced Folders";
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9F);
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        Size = new Size(980, 640);
        MinimumSize = new Size(720, 460);
        ShowIcon = false;
        ShowInTaskbar = false;

        _icons = new ImageList
        {
            ColorDepth = ColorDepth.Depth32Bit,
            ImageSize = new Size(16, 16)
        };
        _icons.Images.Add("Folder", context.ShellIcons.GetFolderIcon(IconSize.Small));
        _icons.Images.Add("FolderOpen", context.ShellIcons.GetFolderIcon(IconSize.Small, open: true));

        var top = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 72,
            Padding = new Padding(8, 8, 8, 4),
            ColumnCount = 7,
            RowCount = 2
        };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 72));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 168));
        top.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        top.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));

        top.Controls.Add(new Label { Text = "Scan folder", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 0);
        _txtRoot = new TextBox { Dock = DockStyle.Fill, Text = DefaultScanRoot() };
        top.Controls.Add(_txtRoot, 1, 0);

        var btnBrowse = new Button { Text = "Browse…", Dock = DockStyle.Fill };
        btnBrowse.Click += (_, _) => BrowseRoot();
        top.Controls.Add(btnBrowse, 2, 0);

        _btnScan = new Button { Text = "Scan", Dock = DockStyle.Fill };
        _btnScan.Click += async (_, _) => await ScanAsync();
        top.Controls.Add(_btnScan, 3, 0);

        _btnCancelScan = new Button { Text = "Cancel", Dock = DockStyle.Fill, Enabled = false };
        _btnCancelScan.Click += (_, _) => _scanCts?.Cancel();
        top.Controls.Add(_btnCancelScan, 4, 0);

        _cboMedia = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        _cboMedia.Items.AddRange(["All folders", "Images", "Videos", "Images or videos"]);
        _cboMedia.SelectedIndex = 0;
        top.Controls.Add(_cboMedia, 5, 0);

        _chkIncludeCovered = new CheckBox
        {
            Text = "Show folders already in a project",
            Dock = DockStyle.Fill,
            AutoSize = false
        };
        top.Controls.Add(_chkIncludeCovered, 6, 0);

        var hint = new Label
        {
            Text = "Check folders that are not in any project, pick a project or collection on the right, then Assign. Files stay where they are.",
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(104, 108, 116),
            TextAlign = ContentAlignment.MiddleLeft
        };
        top.Controls.Add(hint, 0, 1);
        top.SetColumnSpan(hint, 7);

        // SplitterDistance and panel minimums are applied in OnShown, after the
        // form has a real width. Setting them here hits the default 150px
        // SplitContainer and throws: SplitterDistance must be between
        // Panel1MinSize and Width - Panel2MinSize.
        _split = new SplitContainer
        {
            Dock = DockStyle.Fill
        };

        _diskTree = new TreeView
        {
            Dock = DockStyle.Fill,
            CheckBoxes = true,
            HideSelection = false,
            ShowNodeToolTips = true,
            ImageList = _icons,
            ImageIndex = 0,
            SelectedImageIndex = 1
        };
        _diskTree.AfterCheck += DiskTree_AfterCheck;
        _diskTree.BeforeCheck += DiskTree_BeforeCheck;

        _nestTree = new TreeView
        {
            Dock = DockStyle.Fill,
            HideSelection = false,
            ImageList = _icons,
            ImageIndex = 0,
            SelectedImageIndex = 1
        };

        _split.Panel1.Controls.Add(_diskTree);
        _split.Panel1.Controls.Add(MakeHeader("Folders not in any project"));
        _split.Panel2.Controls.Add(_nestTree);
        _split.Panel2.Controls.Add(MakeHeader("Assign to project or collection"));

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(8, 8, 8, 8) };
        _btnAssign = new Button { Text = "Assign", Width = 100, Dock = DockStyle.Right };
        _btnAssign.Click += async (_, _) => await AssignAsync();
        _lblStatus = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.FromArgb(104, 108, 116)
        };
        bottom.Controls.Add(_lblStatus);
        bottom.Controls.Add(_btnAssign);

        Controls.Add(_split);
        Controls.Add(bottom);
        Controls.Add(top);

        Load += (_, _) =>
        {
            ReloadNestTree();
            UpdateStatus();
        };
        Activated += (_, _) => ReloadNestTree();
        FormClosing += (_, _) => _scanCts?.Cancel();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplySplitterLayout();
    }

    private void ApplySplitterLayout()
    {
        _split.Panel1MinSize = 240;
        _split.Panel2MinSize = 220;
        var minDistance = _split.Panel1MinSize;
        var maxDistance = _split.Width - _split.Panel2MinSize;
        if (maxDistance < minDistance)
            return;

        _split.SplitterDistance = Math.Clamp(520, minDistance, maxDistance);
    }

    public void ReloadNestTree()
    {
        var selected = _nestTree.SelectedNode?.Tag as NestTarget;
        _nestTree.BeginUpdate();
        _nestTree.Nodes.Clear();
        foreach (var project in _context.ProjectManager.Projects)
        {
            var node = new TreeNode(project.Name)
            {
                Tag = new NestTarget(project.Id, null),
                ImageKey = "Folder",
                SelectedImageKey = "FolderOpen"
            };
            AddCollectionNodes(node, project.Id, project.Children);
            _nestTree.Nodes.Add(node);
        }
        _nestTree.EndUpdate();
        _nestTree.ExpandAll();

        var current = _context.GetCurrentProject();
        TreeNode? toSelect = null;
        if (selected is not null)
            toSelect = FindNestNode(_nestTree.Nodes, selected);
        if (toSelect is null && current is not null)
            toSelect = FindNestNode(_nestTree.Nodes, new NestTarget(current.Id, null));
        if (toSelect is null && _nestTree.Nodes.Count > 0)
            toSelect = _nestTree.Nodes[0];
        if (toSelect is not null)
            _nestTree.SelectedNode = toSelect;
    }

    private static Label MakeHeader(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Top,
        Height = 24,
        Padding = new Padding(4, 4, 4, 0),
        Font = new Font("Segoe UI", 9F, FontStyle.Bold)
    };

    private static string DefaultScanRoot()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (!string.IsNullOrWhiteSpace(pictures) && Directory.Exists(pictures))
            return pictures;

        return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    private void BrowseRoot()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose the folder to scan",
            ShowNewFolderButton = false,
            SelectedPath = Directory.Exists(_txtRoot.Text) ? _txtRoot.Text : DefaultScanRoot()
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            _txtRoot.Text = dialog.SelectedPath;
    }

    private async Task ScanAsync()
    {
        if (_scanning) return;

        var root = _txtRoot.Text.Trim();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            MessageBox.Show(this, "Choose a folder that exists on this computer.", "Scan folder",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _scanning = true;
        _btnScan.Enabled = false;
        _btnCancelScan.Enabled = true;
        _btnAssign.Enabled = false;
        _lblStatus.Text = "Scanning…";
        _scanCts = new CancellationTokenSource();
        var token = _scanCts.Token;
        var options = CurrentOptions();
        var projects = _context.ProjectManager.Projects;

        try
        {
            var tree = await Task.Run(() => UnsurfacedFolderScanner.Scan(root, projects, options, token), token);
            if (IsDisposed) return;
            PopulateDiskTree(tree);
            ReloadNestTree();
            UpdateStatus();
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
                _lblStatus.Text = "Scan cancelled.";
        }
        catch (Exception ex) when (ex is ArgumentException or DirectoryNotFoundException or IOException or UnauthorizedAccessException)
        {
            if (!IsDisposed)
            {
                MessageBox.Show(this, ex.Message, "Scan failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _lblStatus.Text = "Scan failed.";
            }
        }
        finally
        {
            _scanning = false;
            _scanCts?.Dispose();
            _scanCts = null;
            if (!IsDisposed)
            {
                _btnScan.Enabled = true;
                _btnCancelScan.Enabled = false;
                _btnAssign.Enabled = true;
            }
        }
    }

    private UnsurfacedFolderScanOptions CurrentOptions() => new()
    {
        IncludeCoveredFolders = _chkIncludeCovered.Checked,
        MediaFilter = _cboMedia.SelectedIndex switch
        {
            1 => UnsurfacedMediaFilter.Images,
            2 => UnsurfacedMediaFilter.Videos,
            3 => UnsurfacedMediaFilter.ImagesOrVideos,
            _ => UnsurfacedMediaFilter.AllFolders
        }
    };

    private void PopulateDiskTree(UnsurfacedFolderNode root)
    {
        _suppressCheck = true;
        _diskTree.BeginUpdate();
        _diskTree.Nodes.Clear();
        var rootNode = CreateDiskNode(root);
        _diskTree.Nodes.Add(rootNode);
        rootNode.Expand();
        _diskTree.EndUpdate();
        _suppressCheck = false;
    }

    private static TreeNode CreateDiskNode(UnsurfacedFolderNode folder)
    {
        var assignable = folder.Coverage == FolderCoverageKind.Unsurfaced && folder.IsAccessible;
        var label = folder.Name;
        if (!folder.IsAccessible)
            label += " (unavailable)";
        else if (folder.Coverage == FolderCoverageKind.AlreadyReferenced)
            label += " (already in a project)";
        else if (folder.Coverage == FolderCoverageKind.CoveredByAncestor)
            label += " (inside a referenced folder)";

        var node = new TreeNode(label)
        {
            Tag = new DiskTarget(folder.Path, assignable),
            ImageKey = "Folder",
            SelectedImageKey = "FolderOpen",
            ForeColor = assignable ? SystemColors.WindowText : SystemColors.GrayText,
            ToolTipText = folder.Path
        };

        foreach (var child in folder.Children)
            node.Nodes.Add(CreateDiskNode(child));

        return node;
    }

    private void DiskTree_BeforeCheck(object? sender, TreeViewCancelEventArgs e)
    {
        if (e.Node?.Tag is DiskTarget target && !target.Assignable)
            e.Cancel = true;
    }

    private void DiskTree_AfterCheck(object? sender, TreeViewEventArgs e)
    {
        if (_suppressCheck) return;
        UpdateStatus();
    }

    private async Task AssignAsync()
    {
        if (_scanning) return;

        if (_nestTree.SelectedNode?.Tag is not NestTarget target)
        {
            MessageBox.Show(this, "Pick a project or collection on the right.", "Assign",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var project = _context.ProjectManager.GetProject(target.ProjectId);
        if (project is null)
        {
            MessageBox.Show(this, "That project is no longer in the nest.", "Assign",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            ReloadNestTree();
            return;
        }

        var paths = CheckedAssignablePaths();
        if (paths.Count == 0 && _diskTree.SelectedNode?.Tag is DiskTarget selected && selected.Assignable)
            paths.Add(selected.Path);

        if (paths.Count == 0)
        {
            MessageBox.Show(this, "Check one or more folders on the left, or select an unsurfaced folder.", "Assign",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var toAdd = paths
            .Where(path => !FolderPathCoverage.ProjectContainsPath(project, path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (toAdd.Count == 0)
        {
            MessageBox.Show(this, "Those folders are already in this project.", "Assign",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!_context.TryReserveLeaves(toAdd.Count, "Assign Folders"))
            return;

        foreach (var path in toAdd)
            await _context.ProjectManager.AddFolderReferenceAsync(target.ProjectId, path, target.CollectionId);

        _context.NotifyNestChanged();
        ReloadNestTree();
        await ScanAsync();
    }

    private List<string> CheckedAssignablePaths()
    {
        var paths = new List<string>();
        CollectChecked(_diskTree.Nodes, paths);
        return paths;
    }

    private static void CollectChecked(TreeNodeCollection nodes, List<string> paths)
    {
        foreach (TreeNode node in nodes)
        {
            if (node.Checked && node.Tag is DiskTarget target && target.Assignable)
                paths.Add(target.Path);
            CollectChecked(node.Nodes, paths);
        }
    }

    private void UpdateStatus()
    {
        var checkedCount = CheckedAssignablePaths().Count;
        var unsurfaced = CountAssignable(_diskTree.Nodes);
        var license = _context.GetLicense();
        var slots = license.State == LicenseState.Licensed
            ? "unlimited references"
            : $"{Math.Max(0, license.LeafNodeLimit - license.LeafNodeCount)} free reference slots left";

        _lblStatus.Text = _diskTree.Nodes.Count == 0
            ? $"Scan a folder to list directories that are not in any project. {slots}."
            : $"{unsurfaced} unsurfaced folder{(unsurfaced == 1 ? "" : "s")}, {checkedCount} checked. {slots}.";
    }

    private static int CountAssignable(TreeNodeCollection nodes)
    {
        var count = 0;
        foreach (TreeNode node in nodes)
        {
            if (node.Tag is DiskTarget target && target.Assignable)
                count++;
            count += CountAssignable(node.Nodes);
        }
        return count;
    }

    private static void AddCollectionNodes(TreeNode parent, Guid projectId, IEnumerable<ProjectChild> children)
    {
        foreach (var child in children)
        {
            if (child is not Collection collection)
                continue;

            var node = new TreeNode(collection.Name)
            {
                Tag = new NestTarget(projectId, collection.Id),
                ImageKey = "Folder",
                SelectedImageKey = "FolderOpen"
            };
            AddCollectionNodes(node, projectId, collection.Children);
            parent.Nodes.Add(node);
        }
    }

    private static TreeNode? FindNestNode(TreeNodeCollection nodes, NestTarget target)
    {
        foreach (TreeNode node in nodes)
        {
            if (node.Tag is NestTarget current
                && current.ProjectId == target.ProjectId
                && current.CollectionId == target.CollectionId)
                return node;

            var found = FindNestNode(node.Nodes, target);
            if (found is not null)
                return found;
        }

        return null;
    }

    private sealed record DiskTarget(string Path, bool Assignable);
    private sealed record NestTarget(Guid ProjectId, Guid? CollectionId);
}
