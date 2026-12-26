using System.Runtime.InteropServices;
using ProjectExplorer.Core.Models;
using ProjectExplorer.Core.Services;
using ProjectExplorer.Shell;
using ProjectExplorer.WinForms.Plugins;

namespace ProjectExplorer.WinForms;

/// <summary>
/// Modeless window that shows a File Explorer-style disk tree starting at This PC,
/// then assigns chosen folders to a project or collection.
/// Adding a folder stores a reference only; nothing on disk is moved or copied.
/// </summary>
public sealed class UnsurfacedFolderFinderForm : Form
{
    private readonly NestPluginContext _context;
    private readonly Button _btnAssign;
    private readonly Button _btnCancel;
    private readonly TreeView _diskTree;
    private readonly TreeView _nestTree;
    private readonly Label _lblStatus;
    private readonly ProgressBar _progress;
    private readonly TextBox _txtLog;
    private readonly ImageList _icons;
    private readonly SplitContainer _split;
    private readonly SplitContainer _logSplit;

    private const int LayoutGap = 12;
    private const int ControlHeight = 28;
    private const int DefaultLogHeight = 110;
    private const string ThisPcClsid = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";

    private bool _suppressCheck;
    private bool _loadingDisk;
    private CancellationTokenSource? _summaryCts;
    private CancellationTokenSource? _workCts;
    private readonly Dictionary<string, string> _summaries = new(StringComparer.OrdinalIgnoreCase);
    private int _pendingSummaries;
    private int _loadingOps;
    private int _assigningOps;

    public UnsurfacedFolderFinderForm(NestPluginContext context)
    {
        _context = context;

        Text = "Find Unsurfaced Folders";
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9F);
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        Size = new Size(980, 740);
        MinimumSize = new Size(760, 560);
        ShowIcon = false;
        ShowInTaskbar = false;
        Padding = new Padding(0);

        _icons = new ImageList
        {
            ColorDepth = ColorDepth.Depth32Bit,
            ImageSize = new Size(16, 16)
        };
        _icons.Images.Add("Folder", context.ShellIcons.GetFolderIcon(IconSize.Small));
        _icons.Images.Add("FolderOpen", context.ShellIcons.GetFolderIcon(IconSize.Small, open: true));
        AddShellIcon("ThisPC", ThisPcClsid, isFolder: true);
        AddShellIcon("Drive", Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\", isFolder: true);

        var top = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(LayoutGap),
            ColumnCount = 1,
            RowCount = 1
        };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var hint = new Label
        {
            Text = "This PC lists every drive. Expand a drive or folder to drill in. Counts show files inside each folder. Grey folders are already in a project. Check folders and Assign, or drag a folder onto a project or collection on the right.",
            AutoSize = true,
            ForeColor = Color.FromArgb(104, 108, 116),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0)
        };
        top.Controls.Add(hint, 0, 0);
        top.Resize += (_, _) =>
        {
            var width = Math.Max(200, top.ClientSize.Width - top.Padding.Horizontal);
            hint.MaximumSize = new Size(width, 0);
        };

        // SplitterDistance and panel minimums are applied in OnShown, after the
        // form has a real width. Setting them here hits the default 150px
        // SplitContainer and throws: SplitterDistance must be between
        // Panel1MinSize and Width - Panel2MinSize.
        _split = new SplitContainer
        {
            Dock = DockStyle.Fill
        };

        // Horizontal splitter: Panel1 is the trees, Panel2 is the log.
        // The bar sits on the top edge of the log. Min sizes and distance
        // are applied in OnShown, after the form has a real height.
        _logSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            FixedPanel = FixedPanel.Panel2,
            SplitterWidth = 6
        };

        _diskTree = new TreeView
        {
            Dock = DockStyle.Fill,
            CheckBoxes = true,
            HideSelection = false,
            ShowLines = true,
            ShowPlusMinus = true,
            ShowRootLines = true,
            ShowNodeToolTips = true,
            FullRowSelect = false,
            ImageList = _icons,
            ImageIndex = 0,
            SelectedImageIndex = 1
        };
        _diskTree.AfterCheck += DiskTree_AfterCheck;
        _diskTree.BeforeCheck += DiskTree_BeforeCheck;
        _diskTree.BeforeExpand += DiskTree_BeforeExpand;
        _diskTree.ItemDrag += DiskTree_ItemDrag;
        _diskTree.MouseMove += (_, _) => ApplyTreeBusyCursor();
        _diskTree.MouseLeave += (_, _) => Cursor.Current = Cursors.Default;
        _diskTree.NodeMouseClick += DiskTree_NodeMouseClick;
        _diskTree.HandleCreated += (_, _) => HideThisPcCheckBox();

        _nestTree = new TreeView
        {
            Dock = DockStyle.Fill,
            HideSelection = false,
            ShowLines = true,
            ShowPlusMinus = true,
            ShowRootLines = false,
            ShowNodeToolTips = true,
            ImageList = _icons,
            ImageIndex = 0,
            SelectedImageIndex = 1
        };
        _nestTree.AfterSelect += (_, _) => UpdateStatus();
        _nestTree.AllowDrop = true;
        _nestTree.DragEnter += NestTree_DragEnter;
        _nestTree.DragOver += NestTree_DragOver;
        _nestTree.DragDrop += NestTree_DragDrop;
        _nestTree.NodeMouseClick += NestTree_NodeMouseClick;

        _split.Panel1.Padding = new Padding(LayoutGap, 0, LayoutGap / 2, LayoutGap);
        _split.Panel2.Padding = new Padding(LayoutGap / 2, 0, LayoutGap, LayoutGap);
        _split.Panel1.Controls.Add(_diskTree);
        _split.Panel1.Controls.Add(MakeHeader("Folders"));
        _split.Panel2.Controls.Add(_nestTree);
        _split.Panel2.Controls.Add(MakeHeader("Project or collection"));

        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(LayoutGap),
            ColumnCount = 4,
            RowCount = 1
        };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _lblStatus = new Label
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.FromArgb(104, 108, 116),
            Margin = new Padding(0, 6, LayoutGap, 6)
        };
        _progress = new ProgressBar
        {
            Style = ProgressBarStyle.Marquee,
            MarqueeAnimationSpeed = 30,
            Width = 120,
            Height = 16,
            Visible = false,
            Margin = new Padding(0, 8, LayoutGap, 8)
        };
        _btnAssign = MakeBarButton("Assign");
        _btnAssign.Click += async (_, _) => await AssignAsync();
        _btnCancel = MakeBarButton("Cancel");
        _btnCancel.Enabled = false;
        _btnCancel.Click += (_, _) => CancelWork();
        bottom.Controls.Add(_lblStatus, 0, 0);
        bottom.Controls.Add(_progress, 1, 0);
        bottom.Controls.Add(_btnCancel, 2, 0);
        bottom.Controls.Add(_btnAssign, 3, 0);

        var logHost = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(LayoutGap, 0, LayoutGap, 0)
        };
        _txtLog = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = false,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.WindowText,
            Font = new Font("Consolas", 8.5F)
        };
        logHost.Controls.Add(_txtLog);

        _logSplit.Panel1.Controls.Add(_split);
        _logSplit.Panel2.Controls.Add(logHost);

        Controls.Add(_logSplit);
        Controls.Add(bottom);
        Controls.Add(top);

        Load += async (_, _) =>
        {
            AppendLog("Finder opened.");
            await LoadComputerTreeAsync();
            ReloadNestTree();
            UpdateStatus();
        };
        Activated += (_, _) =>
        {
            ReloadNestTree();
            RefreshDiskCoverage();
        };
        FormClosing += (_, _) =>
        {
            _summaryCts?.Cancel();
            _workCts?.Cancel();
        };
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplySplitterLayout();
        ApplyLogSplitterLayout();
        HideThisPcCheckBox();
    }

    private void ApplySplitterLayout()
    {
        _split.Panel1MinSize = 240;
        _split.Panel2MinSize = 220;
        var minDistance = _split.Panel1MinSize;
        var maxDistance = _split.Width - _split.Panel2MinSize;
        if (maxDistance < minDistance)
            return;

        var preferred = (int)(_split.Width * 0.58);
        _split.SplitterDistance = Math.Clamp(preferred, minDistance, maxDistance);
    }

    private void ApplyLogSplitterLayout()
    {
        _logSplit.Panel1MinSize = 120;
        _logSplit.Panel2MinSize = 36;
        var minDistance = _logSplit.Panel1MinSize;
        var maxDistance = _logSplit.Height - _logSplit.Panel2MinSize - _logSplit.SplitterWidth;
        if (maxDistance < minDistance)
            return;

        var preferred = _logSplit.Height - DefaultLogHeight - _logSplit.SplitterWidth;
        _logSplit.SplitterDistance = Math.Clamp(preferred, minDistance, maxDistance);
    }

    public void ReloadNestTree()
    {
        var selected = NestTargetFrom(_nestTree.SelectedNode?.Tag);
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
            AddNestChildNodes(node, project.Id, null, project.Children);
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

        UpdateStatus();
    }

    private void AddShellIcon(string key, string path, bool isFolder)
    {
        try
        {
            using var icon = _context.ShellIcons.GetFileIcon(path, IconSize.Small, isFolder);
            _icons.Images.Add(key, _context.ShellIcons.IconToBitmap(icon, 16));
        }
        catch (Exception)
        {
            _icons.Images.Add(key, _icons.Images["Folder"]!);
        }
    }

    private static Button MakeBarButton(string text) => new()
    {
        Text = text,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        MinimumSize = new Size(80, ControlHeight),
        Margin = new Padding(4, 2, 4, 2),
        Padding = new Padding(10, 2, 10, 2)
    };

    private static Label MakeHeader(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Top,
        AutoSize = false,
        Height = 28,
        Padding = new Padding(0, 4, 0, 4),
        TextAlign = ContentAlignment.MiddleLeft,
        Font = new Font("Segoe UI", 9F, FontStyle.Bold)
    };

    private async Task LoadComputerTreeAsync()
    {
        BeginLoading();
        AppendLog("Scan started: listing This PC and drives.");
        var token = ResetWorkToken();
        try
        {
            _loadingDisk = true;
            _suppressCheck = true;
            _diskTree.BeginUpdate();
            _diskTree.Nodes.Clear();

            var thisPc = new TreeNode("This PC")
            {
                Tag = DiskTarget.Computer,
                ImageKey = "ThisPC",
                SelectedImageKey = "ThisPC",
                ToolTipText = "This PC"
            };

            var drives = await Task.Run(() => UnsurfacedFolderScanner.ListDrives(_context.ProjectManager.Projects), token);
            token.ThrowIfCancellationRequested();
            AppendLog($"Found {drives.Count} drives.");
            foreach (var drive in drives)
                thisPc.Nodes.Add(CreateDriveNode(drive));

            _diskTree.Nodes.Add(thisPc);
            thisPc.Expand();

            var systemRoot = Path.GetPathRoot(Environment.SystemDirectory);
            foreach (TreeNode driveNode in thisPc.Nodes)
            {
                if (driveNode.Tag is DiskTarget target
                    && systemRoot is not null
                    && string.Equals(target.Path, systemRoot, StringComparison.OrdinalIgnoreCase))
                {
                    await EnsureChildrenLoadedAsync(driveNode, token);
                    driveNode.Expand();
                    break;
                }
            }

            _diskTree.EndUpdate();
            HideThisPcCheckBox();
            QueueSummaries(thisPc.Nodes);
            foreach (TreeNode driveNode in thisPc.Nodes)
            {
                if (driveNode.IsExpanded)
                    QueueSummaries(driveNode.Nodes);
            }
            AppendLog("Drive listing finished.");
        }
        catch (OperationCanceledException)
        {
            AppendLog("Scan cancelled.");
        }
        finally
        {
            _diskTree.EndUpdate();
            _suppressCheck = false;
            _loadingDisk = false;
            EndLoading();
        }
    }

    private TreeNode CreateDriveNode(ComputerDriveEntry drive)
    {
        var node = CreatePathNode(drive.Name, drive.Path, drive.Coverage, drive.IsAccessible, drive.HasChildren);
        node.ImageKey = "Drive";
        node.SelectedImageKey = "Drive";
        return node;
    }

    private static TreeNode CreatePathNode(
        string name,
        string path,
        FolderCoverageKind coverage,
        bool accessible,
        bool hasChildren)
    {
        var inNest = coverage != FolderCoverageKind.Unsurfaced;
        var label = accessible ? name : name + " (unavailable)";
        var tooltip = path;
        if (!accessible)
            tooltip += "\nThis folder could not be read.";
        else if (coverage == FolderCoverageKind.AlreadyReferenced)
            tooltip += "\nAlready in a project. You can still add it to a different project.";
        else if (coverage == FolderCoverageKind.CoveredByAncestor)
            tooltip += "\nInside a folder that is already in a project. You can still add this folder to a project.";

        var node = new TreeNode(label)
        {
            Tag = new DiskTarget(path, coverage, accessible, IsComputer: false, BaseName: name),
            ImageKey = "Folder",
            SelectedImageKey = "FolderOpen",
            ForeColor = inNest || !accessible ? SystemColors.GrayText : SystemColors.WindowText,
            ToolTipText = tooltip
        };

        if (hasChildren)
            node.Nodes.Add(PlaceholderNode());

        return node;
    }

    private static TreeNode PlaceholderNode() => new("…") { Tag = Placeholder.Instance };

    private async void DiskTree_BeforeExpand(object? sender, TreeViewCancelEventArgs e)
    {
        if (e.Node is null || _loadingDisk)
            return;

        await EnsureChildrenLoadedAsync(e.Node, CurrentWorkToken());
    }

    private async Task EnsureChildrenLoadedAsync(TreeNode node, CancellationToken token)
    {
        if (node.Tag is not DiskTarget target || target.IsComputer || string.IsNullOrEmpty(target.Path))
            return;
        if (node.Nodes.Count != 1 || node.Nodes[0].Tag is not Placeholder)
            return;

        BeginLoading();
        AppendLog($"Loading folders in {target.Path}.");
        try
        {
            _suppressCheck = true;
            node.Nodes.Clear();
            try
            {
                var path = target.Path;
                var projects = _context.ProjectManager.Projects;
                var folders = await Task.Run(() => UnsurfacedFolderScanner.ListImmediateFolders(path, projects, token), token);
                token.ThrowIfCancellationRequested();
                foreach (var folder in folders)
                {
                    node.Nodes.Add(CreatePathNode(
                        folder.Name,
                        folder.Path,
                        folder.Coverage,
                        folder.IsAccessible,
                        folder.HasChildren));
                }
                AppendLog($"Found {folders.Count} folders in {path}.");
            }
            catch (OperationCanceledException)
            {
                node.Nodes.Add(PlaceholderNode());
                AppendLog($"Loading folders cancelled for {target.Path}.");
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException)
            {
                node.Nodes.Add(new TreeNode("(unavailable)")
                {
                    ForeColor = SystemColors.GrayText,
                    Tag = new DiskTarget(target.Path, target.Coverage, IsAccessible: false, IsComputer: false, BaseName: "(unavailable)")
                });
                AppendLog($"Could not read {target.Path}: {ex.Message}");
            }
            finally
            {
                _suppressCheck = false;
            }

            if (node.Nodes.Count != 1 || node.Nodes[0].Tag is not Placeholder)
                QueueSummaries(node.Nodes);
        }
        finally
        {
            EndLoading();
        }
    }

    private void RefreshDiskCoverage()
    {
        if (_diskTree.Nodes.Count == 0)
            return;

        var referenced = FolderPathCoverage.CollectReferencedPaths(_context.ProjectManager.Projects);
        _suppressCheck = true;
        RefreshCoverage(_diskTree.Nodes, referenced);
        _suppressCheck = false;
        UpdateStatus();
    }

    private static void RefreshCoverage(TreeNodeCollection nodes, IReadOnlyList<string> referenced)
    {
        foreach (TreeNode node in nodes)
        {
            if (node.Tag is DiskTarget { IsComputer: false, Path: { } path } target)
            {
                var coverage = FolderPathCoverage.Classify(path, referenced);
                node.Tag = target with { Coverage = coverage };
                var inNest = coverage != FolderCoverageKind.Unsurfaced;
                node.ForeColor = inNest || !target.IsAccessible ? SystemColors.GrayText : SystemColors.WindowText;
            }

            if (node.Nodes.Count == 1 && node.Nodes[0].Tag is Placeholder)
                continue;

            RefreshCoverage(node.Nodes, referenced);
        }
    }

    private void DiskTree_BeforeCheck(object? sender, TreeViewCancelEventArgs e)
    {
        if (e.Node?.Tag is DiskTarget target && (target.IsComputer || !target.IsAccessible))
            e.Cancel = true;
        if (e.Node?.Tag is Placeholder)
            e.Cancel = true;
    }

    private void DiskTree_AfterCheck(object? sender, TreeViewEventArgs e)
    {
        if (_suppressCheck) return;
        UpdateStatus();
    }

    private async Task AssignAsync()
    {
        if (NestTargetFrom(_nestTree.SelectedNode?.Tag) is not NestTarget target)
        {
            MessageBox.Show(this, "Pick a project or collection on the right.", "Assign",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var paths = SingleFolderReferences(CheckedAccessiblePaths());
        if (paths.Count == 0 && _diskTree.SelectedNode?.Tag is DiskTarget selected
            && selected.IsAccessible && !selected.IsComputer && selected.Path is not null)
            paths.Add(selected.Path);

        if (paths.Count == 0)
        {
            MessageBox.Show(this, "Check one or more folders on the left, or select a folder.", "Assign",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        await AssignPathsAsync(paths, target);
    }

    private async Task AssignPathsAsync(IReadOnlyList<string> paths, NestTarget target)
    {
        var project = _context.ProjectManager.GetProject(target.ProjectId);
        if (project is null)
        {
            AppendLog("Assign failed: the selected project is no longer in the nest.");
            MessageBox.Show(this, "That project is no longer in the nest.", "Assign",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            ReloadNestTree();
            return;
        }

        var toAdd = SingleFolderReferences(paths)
            .Where(path => !FolderPathCoverage.ProjectContainsPath(project, path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (toAdd.Count == 0)
        {
            AppendLog("Assign skipped: those folders are already in this project.");
            MessageBox.Show(this, "Those folders are already in this project.", "Assign",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!_context.TryReserveLeaves(toAdd.Count, "Assign Folders"))
        {
            AppendLog("Assign cancelled: not enough free reference slots.");
            return;
        }

        AppendLog($"Assign started: {toAdd.Count} folder reference(s) to {TargetLabel(target)}.");
        var token = ResetWorkToken();
        BeginAssigning();
        try
        {
            foreach (var path in toAdd)
            {
                token.ThrowIfCancellationRequested();
                await _context.ProjectManager.AddFolderReferenceAsync(target.ProjectId, path, target.CollectionId);
                AppendLog($"Assigned {path} as one folder reference.");
            }

            _context.NotifyNestChanged();
            ReloadNestTree();
            RefreshDiskCoverage();
            ClearChecks(_diskTree.Nodes);
            AppendLog("Assign completed.");
        }
        catch (OperationCanceledException)
        {
            AppendLog("Assign cancelled.");
        }
        catch (Exception ex)
        {
            AppendLog($"Assign failed: {ex.Message}");
            MessageBox.Show(this, ex.Message, "Assign failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            EndAssigning();
        }
    }

    private void DiskTree_ItemDrag(object? sender, ItemDragEventArgs e)
    {
        if (e.Item is not TreeNode node || node.Tag is not DiskTarget target)
            return;
        if (target.IsComputer || !target.IsAccessible || string.IsNullOrEmpty(target.Path))
            return;

        // One dragged folder becomes one FolderReference. Subfolders are not added.
        var paths = new List<string> { target.Path };
        _diskTree.DoDragDrop(paths, DragDropEffects.Copy);
    }

    private void NestTree_DragEnter(object? sender, DragEventArgs e)
    {
        e.Effect = HasDraggedPaths(e) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void NestTree_DragOver(object? sender, DragEventArgs e)
    {
        if (!HasDraggedPaths(e))
        {
            e.Effect = DragDropEffects.None;
            return;
        }

        e.Effect = DragDropEffects.Copy;
        var hit = _nestTree.GetNodeAt(_nestTree.PointToClient(new Point(e.X, e.Y)));
        if (hit is not null)
            _nestTree.SelectedNode = hit;
    }

    private async void NestTree_DragDrop(object? sender, DragEventArgs e)
    {
        var paths = GetDraggedPaths(e);
        if (paths.Count == 0)
            return;

        var hit = _nestTree.GetNodeAt(_nestTree.PointToClient(new Point(e.X, e.Y)));
        if (NestTargetFrom(hit?.Tag) is not null)
            _nestTree.SelectedNode = hit;

        if (NestTargetFrom(_nestTree.SelectedNode?.Tag) is not NestTarget target)
        {
            MessageBox.Show(this, "Drop onto a project or collection on the right.", "Assign",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        await AssignPathsAsync(paths, target);

        // OLE drop can swallow a TreeView rebuild that happens inside the
        // drop handler. Reload again on the next UI message so the new
        // folder reference appears on the right.
        if (!IsDisposed && IsHandleCreated)
        {
            BeginInvoke(() =>
            {
                ReloadNestTree();
                RefreshDiskCoverage();
            });
        }
    }

    private static bool HasDraggedPaths(DragEventArgs e) => GetDraggedPaths(e).Count > 0;

    private static List<string> GetDraggedPaths(DragEventArgs e)
    {
        if (e.Data?.GetData(typeof(List<string>)) is List<string> paths)
            return paths;
        return [];
    }

    private void QueueSummaries(TreeNodeCollection nodes)
    {
        _summaryCts ??= new CancellationTokenSource();
        var token = _summaryCts.Token;
        foreach (TreeNode node in nodes)
        {
            if (node.Tag is not DiskTarget { IsComputer: false, IsAccessible: true, Path: { } path })
                continue;
            if (_summaries.TryGetValue(path, out var cached))
            {
                ApplySummary(node, cached);
                continue;
            }

            _pendingSummaries++;
            RefreshBusyState();
            AppendLog($"Counting files in {path}.");
            _ = FillSummaryAsync(node, path, token);
        }
    }

    private async Task FillSummaryAsync(TreeNode node, string path, CancellationToken token)
    {
        try
        {
            FolderContentSummary summary;
            try
            {
                summary = await Task.Run(() => UnsurfacedFolderScanner.SummarizeFolder(path, token), token);
            }
            catch (OperationCanceledException)
            {
                AppendLog($"File count cancelled for {path}.");
                return;
            }
            catch (Exception ex)
            {
                AppendLog($"File count failed for {path}: {ex.Message}");
                return;
            }

            if (IsDisposed || token.IsCancellationRequested)
                return;

            var label = summary.ToShortLabel();
            _summaries[path] = label;
            if (node.TreeView is null)
                return;

            ApplySummary(node, label);
            AppendLog($"File count for {path}: {label}.");
        }
        finally
        {
            if (!IsDisposed)
            {
                _pendingSummaries = Math.Max(0, _pendingSummaries - 1);
                RefreshBusyState();
            }
        }
    }

    private void AppendLog(string message)
    {
        if (IsDisposed || _txtLog.IsDisposed)
            return;

        void Write()
        {
            var line = $"{DateTime.Now:HH:mm:ss}  {message}{Environment.NewLine}";
            _txtLog.AppendText(line);
            _txtLog.SelectionStart = _txtLog.TextLength;
            _txtLog.ScrollToCaret();
        }

        if (_txtLog.InvokeRequired)
            _txtLog.BeginInvoke(Write);
        else
            Write();
    }

    private void BeginLoading()
    {
        _loadingOps++;
        RefreshBusyState();
    }

    private void EndLoading()
    {
        _loadingOps = Math.Max(0, _loadingOps - 1);
        RefreshBusyState();
    }

    private void BeginAssigning()
    {
        _assigningOps++;
        RefreshBusyState();
    }

    private void EndAssigning()
    {
        _assigningOps = Math.Max(0, _assigningOps - 1);
        RefreshBusyState();
    }

    private bool IsBusy => _loadingOps > 0 || _assigningOps > 0 || _pendingSummaries > 0;

    private string? BusyText
    {
        get
        {
            if (_assigningOps > 0)
                return "Assigning…";
            if (_loadingOps > 0)
                return "Loading folders…";
            if (_pendingSummaries > 0)
                return "Counting files…";
            return null;
        }
    }

    private void RefreshBusyState()
    {
        var busy = IsBusy;
        UseWaitCursor = false;
        Cursor = Cursors.Default;
        _progress.Visible = busy;
        _btnAssign.Enabled = _assigningOps == 0;
        _btnCancel.Enabled = busy;
        ApplyTreeBusyCursor();
        UpdateStatus();
    }

    private CancellationToken CurrentWorkToken()
    {
        if (_workCts is null || _workCts.IsCancellationRequested)
        {
            _workCts?.Dispose();
            _workCts = new CancellationTokenSource();
        }

        return _workCts.Token;
    }

    private CancellationToken ResetWorkToken()
    {
        _workCts?.Cancel();
        _workCts?.Dispose();
        _workCts = new CancellationTokenSource();
        return _workCts.Token;
    }

    private void CancelWork()
    {
        if (!IsBusy)
            return;

        AppendLog("Cancel requested.");
        _workCts?.Cancel();
        _workCts?.Dispose();
        _workCts = new CancellationTokenSource();
        _summaryCts?.Cancel();
        _summaryCts?.Dispose();
        _summaryCts = null;
        _pendingSummaries = 0;
        RefreshBusyState();
        AppendLog("Cancelled in-flight loading, file counting, or assign work.");
    }

    private void DiskTree_NodeMouseClick(object? sender, TreeNodeMouseClickEventArgs e)
    {
        if (e.Button != MouseButtons.Right || e.Node?.Tag is not DiskTarget target)
            return;
        if (target.IsComputer || !target.IsAccessible || string.IsNullOrEmpty(target.Path))
            return;

        _diskTree.SelectedNode = e.Node;
        var menu = new ContextMenuStrip();
        var assign = new ToolStripMenuItem("Assign this folder");
        assign.Click += async (_, _) =>
        {
            if (NestTargetFrom(_nestTree.SelectedNode?.Tag) is not NestTarget nest)
            {
                MessageBox.Show(this, "Pick a project or collection on the right.", "Assign",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            await AssignPathsAsync([target.Path], nest);
        };
        menu.Items.Add(assign);
        menu.Show(_diskTree, e.Location);
    }

    private static List<string> SingleFolderReferences(IEnumerable<string> paths)
    {
        var normalized = paths
            .Select(FolderPathCoverage.Normalize)
            .Where(path => path is not null)
            .Cast<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return normalized
            .Where(path => !normalized.Any(other =>
                !string.Equals(other, path, StringComparison.OrdinalIgnoreCase)
                && FolderPathCoverage.IsDescendantOf(path, other)))
            .ToList();
    }

    private void ApplyTreeBusyCursor()
    {
        _diskTree.UseWaitCursor = false;
        _diskTree.Cursor = IsBusy ? Cursors.AppStarting : Cursors.Default;
        if (!_diskTree.IsHandleCreated)
            return;

        var overTree = _diskTree.ClientRectangle.Contains(_diskTree.PointToClient(Cursor.Position));
        Cursor.Current = IsBusy && overTree ? Cursors.AppStarting : Cursors.Default;
    }

    private static void ApplySummary(TreeNode node, string summary)
    {
        if (node.Tag is not DiskTarget target)
            return;

        var name = target.IsAccessible ? target.BaseName : target.BaseName + " (unavailable)";
        node.Text = string.IsNullOrWhiteSpace(summary) ? name : $"{name} ({summary})";
        if (!string.IsNullOrWhiteSpace(target.Path))
            node.ToolTipText = target.Path + "\n" + summary;
    }

    private List<string> CheckedAccessiblePaths()
    {
        var paths = new List<string>();
        CollectChecked(_diskTree.Nodes, paths);
        return paths;
    }

    private static void CollectChecked(TreeNodeCollection nodes, List<string> paths)
    {
        foreach (TreeNode node in nodes)
        {
            if (node.Checked && node.Tag is DiskTarget { IsAccessible: true, IsComputer: false, Path: { } path })
                paths.Add(path);
            CollectChecked(node.Nodes, paths);
        }
    }

    private void ClearChecks(TreeNodeCollection nodes)
    {
        _suppressCheck = true;
        ClearChecksCore(nodes);
        _suppressCheck = false;
    }

    private static void ClearChecksCore(TreeNodeCollection nodes)
    {
        foreach (TreeNode node in nodes)
        {
            node.Checked = false;
            ClearChecksCore(node.Nodes);
        }
    }

    private void UpdateStatus()
    {
        var checkedCount = CheckedAccessiblePaths().Count;
        var inNest = CountInNest(_diskTree.Nodes);
        var license = _context.GetLicense();
        var slots = license.State == LicenseState.Licensed
            ? "unlimited references"
            : $"{Math.Max(0, license.LeafNodeLimit - license.LeafNodeCount)} free reference slots left";
        var target = NestTargetFrom(_nestTree.SelectedNode?.Tag) is NestTarget nest
            ? $" Assigning to {TargetLabel(nest)}."
            : " Pick a project or collection on the right.";

        var summary = $"{inNest} already in a project, {checkedCount} checked.{target} {slots}.";
        _lblStatus.Text = BusyText is { } busy ? $"{busy} {summary}" : summary;
    }

    private string TargetLabel(NestTarget target)
    {
        var project = _context.ProjectManager.GetProject(target.ProjectId);
        if (project is null)
            return "the selected project";
        if (target.CollectionId is null)
            return project.Name;

        var collection = project.FindCollection(target.CollectionId.Value);
        return collection is null ? project.Name : $"{project.Name} / {collection.Name}";
    }

    private static int CountInNest(TreeNodeCollection nodes)
    {
        var count = 0;
        foreach (TreeNode node in nodes)
        {
            if (node.Tag is DiskTarget { IsInNest: true, IsComputer: false })
                count++;
            if (node.Nodes.Count == 1 && node.Nodes[0].Tag is Placeholder)
                continue;
            count += CountInNest(node.Nodes);
        }
        return count;
    }

    private static void AddNestChildNodes(TreeNode parent, Guid projectId, Guid? collectionId, IEnumerable<ProjectChild> children)
    {
        foreach (var child in children.OrderBy(c => c.SortOrder))
        {
            if (child is Collection collection)
            {
                var node = new TreeNode(collection.Name)
                {
                    Tag = new NestTarget(projectId, collection.Id),
                    ImageKey = "Folder",
                    SelectedImageKey = "FolderOpen"
                };
                AddNestChildNodes(node, projectId, collection.Id, collection.Children);
                parent.Nodes.Add(node);
            }
            else if (child is FolderReference folderRef)
            {
                var label = folderRef.Reviewed ? $"✓ {folderRef.EffectiveName}" : folderRef.EffectiveName;
                var node = new TreeNode(label)
                {
                    Tag = new NestFolderTarget(projectId, collectionId, folderRef.Id),
                    ToolTipText = folderRef.Reviewed ? $"{folderRef.RealPath} (reviewed)" : folderRef.RealPath,
                    ImageKey = "Folder",
                    SelectedImageKey = "FolderOpen",
                    ForeColor = folderRef.Reviewed ? Color.FromArgb(46, 125, 50) : Color.Empty
                };
                parent.Nodes.Add(node);
            }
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

    private void HideThisPcCheckBox()
    {
        if (!_diskTree.IsHandleCreated || _diskTree.Nodes.Count == 0)
            return;

        var thisPc = _diskTree.Nodes[0];
        if (thisPc.Tag is not DiskTarget { IsComputer: true } || thisPc.Handle == IntPtr.Zero)
            return;

        var item = new NativeMethods.TvItem
        {
            mask = NativeMethods.TvifState,
            hItem = thisPc.Handle,
            stateMask = NativeMethods.TvisStateImageMask,
            state = 0
        };
        NativeMethods.SendMessage(_diskTree.Handle, NativeMethods.TvmSetItem, IntPtr.Zero, ref item);
    }

    private sealed record DiskTarget(
        string? Path,
        FolderCoverageKind Coverage,
        bool IsAccessible,
        bool IsComputer,
        string BaseName = "")
    {
        public static DiskTarget Computer { get; } = new(null, FolderCoverageKind.Unsurfaced, true, true, "This PC");
        public bool IsInNest => Coverage != FolderCoverageKind.Unsurfaced;
    }

    private void NestTree_NodeMouseClick(object? sender, TreeNodeMouseClickEventArgs e)
    {
        if (e.Button != MouseButtons.Right || e.Node.Tag is not NestFolderTarget folder)
            return;

        _nestTree.SelectedNode = e.Node;
        var project = _context.ProjectManager.GetProject(folder.ProjectId);
        var folderRef = FindFolderReference(project, folder.FolderRefId);
        if (folderRef is null)
            return;

        var menu = new ContextMenuStrip();
        menu.Items.Add(folderRef.Reviewed ? "Mark Unreviewed" : "Mark Reviewed", null, async (_, _) =>
        {
            await _context.ProjectManager.SetFolderReferenceReviewedAsync(folder.ProjectId, folder.FolderRefId, !folderRef.Reviewed);
            _context.NotifyNestChanged();
            ReloadNestTree();
        });
        menu.Show(_nestTree, e.Location);
    }

    private static NestTarget? NestTargetFrom(object? tag) => tag switch
    {
        NestTarget nest => nest,
        NestFolderTarget folder => new NestTarget(folder.ProjectId, folder.CollectionId),
        _ => null
    };

    private static FolderReference? FindFolderReference(Project? project, Guid folderRefId)
    {
        if (project is null)
            return null;
        return FindFolderReference(project.Children, folderRefId);
    }

    private static FolderReference? FindFolderReference(IEnumerable<ProjectChild> children, Guid folderRefId)
    {
        foreach (var child in children)
        {
            if (child is FolderReference folder && folder.Id == folderRefId)
                return folder;
            if (child is Collection collection)
            {
                var found = FindFolderReference(collection.Children, folderRefId);
                if (found is not null)
                    return found;
            }
        }

        return null;
    }

    private sealed record NestTarget(Guid ProjectId, Guid? CollectionId);
    private sealed record NestFolderTarget(Guid ProjectId, Guid? CollectionId, Guid FolderRefId);

    private sealed class Placeholder
    {
        public static Placeholder Instance { get; } = new();
    }

    private static class NativeMethods
    {
        public const int TvifState = 0x0008;
        public const int TvisStateImageMask = 0xF000;
        public const int TvmSetItem = 0x1100 + 63;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref TvItem lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct TvItem
        {
            public int mask;
            public IntPtr hItem;
            public int state;
            public int stateMask;
            public IntPtr pszText;
            public int cchTextMax;
            public int iImage;
            public int iSelectedImage;
            public int cChildren;
            public IntPtr lParam;
        }
    }
}
