# Changelog

All notable changes to Project Nest Explorer are documented here. Versions correspond to the
`<Version>` in `src/ProjectExplorer.WinForms/ProjectExplorer.WinForms.csproj` and to GitHub
Releases tagged `<version>` (no `v` prefix).

## [1.2.1] — 2026-12-26

- Update AutoUpdater.NET.Official to 1.10.1 and Microsoft.Web.WebView2 to 1.0.4443.33.
- Find Unsurfaced Folders: drag the bar on the top edge of the progress log to make the log taller or shorter. The right-hand tree lists folder references under each project and collection, and it reloads after a drag-and-drop assign so the new folder appears.
- **Find Duplicate Files.** File ▸ Find Duplicate Files… scans the folder references in a project or collection. True duplicates share a SHA-256 hash. Near-copies share a file name and size but not a hash. Each group lists every copy's path and whether the copies sit on more than one drive.
- **Mark Reviewed.** A folder reference can be marked reviewed from the main tree or the finder. Reviewed folders show a check mark and green text. The flag is stored on the folder reference in `projects.db`.
- **Search Document Contents.** File ▸ Search Document Contents… finds a keyword inside PDF, Word (.docx), Excel (.xlsx), and PowerPoint (.pptx) files under a project's folder references.
- **Find Unsurfaced Folders.** File ▸ Find Unsurfaced Folders… opens a File Explorer-style tree starting at This PC. Expand a drive or folder to drill in. Each folder shows a file and image count. Folders already in a project stay in the tree and are grey. A grey folder can still be assigned to a different project or collection. Drag a folder onto a project or collection on the right, or check folders and use Assign. The status line and a progress bar show when the window is loading folders, counting files, or assigning. A timestamped progress log sits between the two trees and the Assign button. Cancel stops loading, file counting, or assigning. After Cancel, expanding a folder works again. Assign, drag-and-drop, and right-click Assign this folder each store one folder reference for the chosen folder; subfolders are not added. The app stores references only; files stay where they are. Scanning `C:\` lists the drive root, not the process current folder.
- Fix dragging a project onto a collection (or onto another project) when the dragged project already contains folders, files, web links, or nested collections. Those items now move with it instead of the drop failing with a database error.
- **Nest Import.** File ▸ Nest Import… reads a `.nestegg.json` (or other `.json`) file and adds it as a new project. No share code. This version of the file is a tree of empty collections; chapter, section, and beat labels are optional. A second copy of the same name is `Name (2)`. When a file is rejected, the message names the file, the `nodes[n]` entry, and the field that failed. The shape is `docs/NEST_IMPORT.md`. The worked example is `docs/examples/video-chapter-outline.nestegg.json`.
- The sharing server writes each contact and each share request to its console: method, path, status, and caller address.
- GitHub Actions workflow **Deploy sharing server** publishes `ProjectNest.Server` to the SmarterASP.net site for project-nest.com. Run it after the Web Deploy and SQL connection secrets are set. The desktop app still defaults to the local server until that site's certificate is for project-nest.com.

## [1.2.0] — 2026-12-25

- **Find Unsurfaced Folders.** File ▸ Find Unsurfaced Folders… opens a File Explorer-style tree starting at This PC. Expand a drive or folder to drill in. Each folder shows a file and image count. Folders already in a project stay in the tree and are grey. A grey folder can still be assigned to a different project or collection. Drag a folder onto a project or collection on the right, or check folders and use Assign. The status line and a progress bar show when the window is loading folders, counting files, or assigning. A timestamped progress log sits between the two trees and the Assign button. Cancel stops loading, file counting, or assigning. After Cancel, expanding a folder works again. Assign, drag-and-drop, and right-click Assign this folder each store one folder reference for the chosen folder; subfolders are not added. The app stores references only; files stay where they are. Scanning `C:\` lists the drive root, not the process current folder.
- Fix dragging a project onto a collection (or onto another project) when the dragged project already contains folders, files, web links, or nested collections. Those items now move with it instead of the drop failing with a database error.
- **Nest Import.** File ▸ Nest Import… reads a `.nestegg.json` (or other `.json`) file and adds it as a new project. No share code. This version of the file is a tree of empty collections; chapter, section, and beat labels are optional. A second copy of the same name is `Name (2)`. When a file is rejected, the message names the file, the `nodes[n]` entry, and the field that failed. The shape is `docs/NEST_IMPORT.md`. The worked example is `docs/examples/video-chapter-outline.nestegg.json`.
- The sharing server writes each contact and each share request to its console: method, path, status, and caller address.
- GitHub Actions workflow **Deploy sharing server** publishes `ProjectNest.Server` to the SmarterASP.net site for project-nest.com. Run it after the Web Deploy and SQL connection secrets are set. The desktop app still defaults to the local server until that site's certificate is for project-nest.com.

## [1.1.0] — 2026-09-23

- **Share a project with another computer.** File ▸ Share Project… sends the selected project
  to a sharing server and shows a short code. File ▸ Receive Shared Project… on the other
  computer imports a copy. Folder and file paths are copied as stored, not uploaded. The
  sharing server and its database are described in `docs/SHARING_PHASE1.md`.

## [1.0.9] — 2026-09-19

- Redesign the dialogs to be attractive and spacious, on a shared visual language
  (`Helpers/DialogTheme`): a branded blue header band (logo + "PROJECT NEST" eyebrow + title),
  generous padding, clear field labels, comfortable inputs, a divider above the button bar, and
  modern flat buttons with an accent primary. Applies to the name/description prompt, Add/Edit Web
  Resource, Add/Edit File, About, and Registration dialogs.
- Fix badly-sized / clipped dialogs. The button bar is now docked to the bottom of each dialog
  (so OK/Cancel — and the Web Resource "open in external browser" checkbox — can never be clipped),
  the dialogs are wider and more comfortable, and each form's height is computed from its measured
  content at runtime. This replaces the old hardcoded pixel positions + fixed `Size`, which clipped
  the button row under the app's `PerMonitorV2` high-DPI mode at 125/150/175%. All dialogs set
  `AutoScaleMode.Font` for correct DPI scaling.
- The About box now shows the correct data-file path (`projects.db`, not the pre-1.1.0
  `projects.json`).
- Open the project tree at a sensible width. The left tree/content splitter now opens at ~32% of
  the window width (with a floor) instead of a fixed 250px sliver, and the tree pane has a larger
  minimum width, so it no longer comes up as a skinny column on wide or high-DPI displays.
- Add a **Tree** toolbar above the project tree: Expand All, Collapse All, Collapse to Top Level,
  Expand Selected Branch, and Collapse Selected Branch. Expanding All or a branch that has to walk
  the file system shows a cancellable "Expanding Folders" progress dialog so the UI stays
  responsive on a large nest.
- File References to `.html`/`.htm` now render in the inline preview via WebView2 (instead of as
  raw source). `.md`/`.markdown` files render as formatted HTML in the same preview.
- Web Resources can be marked **"Always open in an external browser (skip the inline preview)"**
  when adding or editing one. Selecting that resource then shows the external-browser prompt
  instead of loading the page in WebView2 — useful for sites that block embedded browsers or that
  you always want in a real browser.
- The Web Resource preview panel now has a **← Back** button that walks the embedded browser
  history (enabled only when there is somewhere to go back to).
- File References can now be dragged in the TreeView to reparent or reorder them, the same way
  Collections, Folder References, and Web Resources already could.

## [1.0.8] — 2026-07-19

- **SQLite is now the default storage backend**, replacing the JSON file store. The old store
  rewrote the *entire* `projects.json` — every project, not just the one being edited — on every
  single save; the new `projects.db` only touches the rows for the project actually being changed,
  which is the fix for the slowdown a large/deep project nest could cause. Existing installs
  migrate automatically and safely the first time you launch this version: your old
  `projects.json` is copied into the new database, then renamed to `projects.json.migrated` and
  kept as a backup (never read again). Migration writes to a temporary file first and only
  becomes `projects.db` via a single atomic rename once it's fully copied and verified — so even
  if the app is force-closed, crashes, or loses power mid-migration, nothing is ever left behind
  at the real `projects.db` path that could be mistaken for a completed migration; your original
  `projects.json` stays exactly where it is and migration just runs again cleanly next launch.
- Add **comprehensive search** (`File ▸ Search...`, `Ctrl+F`, or the new toolbar magnifier button):
  search every project at once — not just the one you have open — by name, description, folder/file
  path, URL, or metadata, live as you type. Double-click or press Enter on a result to jump straight
  to it in the tree.
- Add the remaining keyboard navigation: **Enter** now activates the selected TreeView/ListView
  item (expands/collapses a Project or Collection, opens a File Reference, navigates into a listed
  folder), and **Delete** removes the selected item from its project — both show the same
  confirmation dialogs the equivalent right-click menu items already did.
- Point Help ▸ Register / License…'s "Purchase a license" link at the live Gumroad product page
  (`https://bemusical.gumroad.com/l/project-nest`) instead of the `blaznaccess.com` landing-page
  placeholder.

## [1.0.7] — 2026-07-15

- Fix Web Resources rendering grey + strikethrough far too often — the underlying availability
  check had two sources of false positives: (1) it sent no `User-Agent` header, which plenty of
  WAFs/anti-bot layers (Cloudflare, Akamai, etc.) treat as a bot signature and answer with a
  blanket 403 even though the page loads fine in a real browser; it now sends a browser-like
  `User-Agent`. (2) 401/403/429 responses were treated as a confirmed "broken" result exactly
  like a 404/500, but those three usually mean the automated check was blocked or rate-limited —
  or hit an auth wall the user's own logged-in browser would sail through — not that the resource
  is actually gone; they're now treated as inconclusive instead, same as a connection failure.
  The grey/strikethrough styling and "Locate..."-to-relink behavior are otherwise unchanged for
  all three reference types.
- Remove the "Allow multiple copies" option from Settings — single-instance enforcement (a
  second launch switches to the already-running window) is now always on. Two windows against
  the same `projects.json` could silently overwrite each other's changes, since each window only
  reads the file once at startup and never notices edits made by another window; this wasn't
  safe to leave as a user choice. File ▸ Settings… has been removed along with it, since it had
  no other options.
- Raise the free-tier limits from 3 projects / 25 leaf references to **5 projects / 50 leaf
  references** (`LicenseManager.FreeProjectLimit` / `FreeLeafNodeLimit`).
- Add **File ▸ Export All My Data...**: bundles everything Project Nest Explorer has written to
  `%APPDATA%\ProjectExplorer\` (`projects.json`, `license.json`, `uisettings.json`,
  `appsettings.json` — whichever of these already exist) into a single zip file you choose where to
  save. This is a GDPR-style "give me all my data" export for backing up or handing off, not an
  operational backup/restore feature — there is deliberately no matching "Import".

## [1.0.5] — 2026-07-12

- Fix "Open in External Browser" (and the equivalent button in the Web Resource preview panel)
  launching a URL as a local file instead of opening it in the default browser, when the stored
  URL was typed without an "http://"/"https://" scheme (e.g. "example.com"). Such URLs are now
  resolved as "https://…" consistently everywhere a Web Resource is launched or checked.
- Fix Web Resource availability checks always reporting a scheme-less URL as unavailable
  (strikethrough) even though it opened fine, for the same missing-scheme reason as above.
- Web Resources are no longer polled in the background while unavailable — they're only checked
  when first shown or via the manual "Refresh" action, so "Stop/Resume Auto-Retry" no longer
  appears on their right-click menu (there's nothing to stop). Folder/File References on a
  network or removable drive are unaffected and still auto-retry every 20 seconds.
- Flag unavailable Folder/File References and Web Resources (disconnected network/removable
  drives, moved/deleted local files, web resources whose site returns an HTTP error): grey +
  strikethrough styling with a tooltip explaining local-disk vs. network vs. web unavailability,
  automatic background re-checking of unavailable network/removable resources every 20 seconds,
  and new right-click actions — "Check Availability Now", "Locate Folder…/Locate File…" to relink
  a moved item, and "Stop/Resume Auto-Retry" (network/removable only) to silence polling for a
  drive that's gone for good.
- Fix Web Resources showing the broken (grey/strikethrough) styling for links that were actually
  fine — a connection failure, DNS hiccup, or timeout no longer flags a link as unavailable, since
  those are just as likely a transient network blip as a dead link; only a confirmed HTTP error
  response from the site itself (a 404, a 500, etc.) does now, and it clears automatically the
  next time the site loads successfully.
- Fix a crash-on-exit (`Font.ToHfont()` / `ArgumentException` in `TreeView.CustomDraw`) that could
  happen after using the app long enough for an unavailable-resource strikethrough font to be
  created, then closing the app.
- F2 now also renames the selected Project/Collection from the ListView, not just the TreeView.
- Add a manual "Refresh" to every Web Resource's right-click menu regardless of its current
  status, not just when already flagged unavailable — useful both as a workaround for a site that
  keeps failing the automated check (e.g. one that blocks non-browser requests) even though it
  loads fine in a real browser, and simply as a normal, everyday way to double-check a link's
  status any time, for any reason.

## [1.0.4] — 2026-07-11

- Add drag-drop conversion between Projects and Collections in the TreeView, plus tree reordering
  with a live insertion-line indicator; fix gaps that could appear during drag-drop reordering.
- Add Project reordering and Move Up/Down context-menu commands.
- Add a "Focus on Run" setting.
- Add a Help ▸ Help Contents… dialog (`F1`) summarizing core concepts, everyday actions, keyboard
  shortcuts, licensing, and — up front — what the app does *not* do (it only manages references;
  the only file it ever writes is `projects.json`). Mirrors the new `docs/HELP.md`.
- Add an inline WebResource preview: selecting a WebResource tree node renders its URL via
  WebView2 in place of the ListView, and its ListView row now does the same on double-click
  (instead of launching the external browser directly). Both the tree/list context menus and the
  preview panel offer an explicit "Open in External Browser" action. Requires the WebView2
  Runtime; falls back to a message + external-browser button when it's not installed.
- Fix the ListView showing a stale folder listing when the TreeView selection moves to a
  FileReference; add an inline preview panel (image/text formats) with Open/Properties buttons.
- Allow Projects and Collections to have a description.
- Unify TreeView/ListView context menus and add a Properties verb.
- Windows 11 Fluent styling via DWM/UxTheme P/Invoke (rounded corners, Mica/dark titlebar).
- Add `LICENSE-EULA.txt` and wire it into the installer as an Accept/Decline page (`LicenseFile`
  in `installer/ProjectExplorer.iss`).

## [1.0.3] — 2026-07-08

- Add CMD/PowerShell context menu items to real-folder TreeView nodes.
- Add toolbar buttons for CMD/PowerShell/Copy Path with 3D-styled icons.
- Standardize release tags without a `v` prefix.

## [1.0.2] — 2026-07-04

- Fill in publisher, support, and updates URLs in the Inno Setup script.
- Fix icons missing in non-image views; add Extra Large Icons view.
- Add image viewing: thumbnails in the folder view and an in-app image viewer.
- Add "Option B" thumbnails (icons in compact views) and Open CMD/PowerShell here.
- Add UI polish and a new File resource type (`FileReference`), plus ListView context menu.
- Replace the development ECDSA public-key placeholder with a real generated key.
- Show the running version number in the main window title bar.
- Fix the updater URL (`/main/` → `/master/`) and unify support/URLs on `blaznaccess.com`.
- Add the launch checklist runbook (`docs/LAUNCH_CHECKLIST.md`) and banner/logo polish.

## [1.0.1] — 2026-07-01

- Rename app display name to **Project Nest Explorer**.
- Fill in publisher, support, and updates URLs in the Inno Setup script.

## [1.0.0] — 2026-06-29

Initial release.

- Rename app to **Project Nest**.
- Add license/registration system: usage-based free tier (3 projects / 25 leaf references) plus
  ECDSA-signed key activation, replacing an earlier time-based trial design.
- Add the `tools/KeyGen` console app for generating and verifying license keys.
- Add AutoUpdater.NET integration and a `updates/updates.xml`-based release pipeline.
- Add the Inno Setup installer script and a win-x64 self-contained publish profile.
- Add an About form and Help menu, including Help ▸ Check for Updates.
- Establish the core data model: Projects containing nestable Collections, FolderReferences, and
  WebResources, persisted to `%APPDATA%\ProjectExplorer\projects.json`.
