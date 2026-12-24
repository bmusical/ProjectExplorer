using ProjectExplorer.Core.Models;
using ProjectExplorer.Core.Services;
using ProjectExplorer.Shell;

namespace ProjectExplorer.WinForms.Plugins;

/// <summary>
/// Services a built-in plugin may use. Plugins add references through
/// <see cref="ProjectManager"/> and never write the nest store themselves.
/// </summary>
public sealed class NestPluginContext
{
    public required Form Owner { get; init; }
    public required ProjectManager ProjectManager { get; init; }
    public required LicenseManager LicenseManager { get; init; }
    public required IShellIconProvider ShellIcons { get; init; }
    public required Func<Project?> GetCurrentProject { get; init; }
    public required Func<int, string, bool> TryReserveLeaves { get; init; }
    public required Action NotifyNestChanged { get; init; }
    public required Func<LicenseInfo> GetLicense { get; init; }
}
