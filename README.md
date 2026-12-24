<img src="src/DarkMatterAtlas/Resources/AppIcon/appicon.png" width="96" alt="DarkMatter Atlas icon">

# DarkMatter Atlas

Find the files and folders taking up space on **Windows, macOS, Android, iPhone and Linux**. Choose a folder or use **All drives** for a drive. Scans stay on your device.

Atlas uses **async C# and .NET 11 MAUI** to keep the interface responsive while it measures folders. The scanner reads file metadata and keeps the results in memory so you can drill down, switch charts and filter without rescanning. **Avalonia** powers the experimental Linux desktop target and the alternative macOS desktop build. Mobile scans cover the folders you grant access to.

To find large files, choose **All drives** or **Choose folder**, scan the location, then select **Top 100**. Choose **File types** to narrow the list to videos, archives or other categories.

## Downloads

[Linux · v1.0.13](https://github.com/scottemick/DarkMatterAtlas/releases/tag/v1.0.13) · [Windows, macOS and Android · v1.0.12](https://github.com/scottemick/DarkMatterAtlas/releases/tag/v1.0.12)

Both Linux archives include .NET 11. Use `uname -m` to choose a build, extract it into a new folder and run `DarkMatterAtlas`.

| Linux desktop | Download | Test status |
| --- | --- | --- |
| ARM64 (`aarch64`) | [Linux ARM64](https://github.com/scottemick/DarkMatterAtlas/releases/download/v1.0.13/Atlas-Linux-arm64-1.0.13.tar.gz) | Tested on Ubuntu ARM64 |
| Intel or AMD (`x86_64`) | [Linux x64](https://github.com/scottemick/DarkMatterAtlas/releases/download/v1.0.13/Atlas-Linux-x64-1.0.13.tar.gz) | Package verified, **untested on x64 hardware** |

## Screenshots

<table>
  <tr>
    <th width="73%">Windows 11</th>
    <th width="27%">Android</th>
  </tr>
  <tr>
    <td align="center" valign="top"><a href="docs/screenshots/windows-11.png"><img src="docs/screenshots/windows-11.png" width="100%" alt="Windows folder scan with a free space bar and a donut chart showing Wallpaper uses 72% of the scanned folder"></a></td>
    <td align="center" valign="top"><a href="docs/screenshots/android.png"><img src="docs/screenshots/android.png" width="100%" alt="Android storage chart showing DCIM, Download, Movies and Pictures ranked by size"></a></td>
  </tr>
</table>

<table>
  <tr>
    <th width="77%">macOS</th>
    <th width="23%">iPhone</th>
  </tr>
  <tr>
    <td align="center" valign="top"><a href="docs/screenshots/macos.png"><img src="docs/screenshots/macos.png" width="100%" alt="Atlas on macOS with a recent locations menu and controls to choose a folder, view all drives or ignore cloud storage"></a></td>
    <td align="center" valign="top"><a href="docs/screenshots/iphone.png"><img src="docs/screenshots/iphone.png" width="100%" alt="Atlas on iPhone with options to scan photos and videos, choose a folder or check storage"></a></td>
  </tr>
</table>

<table>
  <tr>
    <th width="36%">Ubuntu ARM64 · Home</th>
    <th width="64%">Ubuntu ARM64 · Root scan</th>
  </tr>
  <tr>
    <td align="center" valign="top"><a href="docs/screenshots/ubuntu-home.png"><img src="docs/screenshots/ubuntu-home.png" width="100%" alt="DarkMatter Atlas v1.0.12 on Ubuntu ARM64 with the root folder selected and cloud storage excluded"></a></td>
    <td align="center" valign="top"><a href="docs/screenshots/ubuntu-scan.png"><img src="docs/screenshots/ubuntu-scan.png" width="100%" alt="Atlas v1.0.13 on Ubuntu showing 12.94 GiB of scanned files, 46.1 GiB free and /usr as the largest folder"></a></td>
  </tr>
</table>

Select a screenshot to see it at full size. The Ubuntu opening screen shows v1.0.12 and the root scan shows v1.0.13. The Windows 11, macOS and iPhone screenshots show v1.0.9 and Android shows v1.0.7.

<details>
<summary>macOS · Compare folders in a full drive scan</summary>

<a href="docs/screenshots/macos-contents.png"><img src="docs/screenshots/macos-contents.png" width="100%" alt="Atlas on macOS comparing System, Users, Library and Applications in a donut chart and ranked list"></a>

This v1.0.9 screenshot predates the Mac scan fix. On macOS, [`/Users` and `/System/Volumes/Data/Users` can point to the same folder](https://developer.apple.com/forums/thread/815285). Earlier scans could count both paths.

</details>

## Explore

On desktop, **All drives** lists used, free and total space without scanning files. Use the checkboxes to compare combined capacity, **Refresh** to recheck available space, or **Scan** on an individual drive. All measurable drives start selected. The cloud filter hides mapped network drives by default. Folder shortcuts are excluded from totals.

On Android, **Storage** shows internal storage usage. Choose how much access to give Atlas.

- **Scan phone storage** on Android 11 or newer scans shared internal storage, including nested folders, photos and downloads. On first use, tap **Open settings**, turn on **All files access** for DarkMatter Atlas and return to the app. Android grants read and write access to shared files. Scans read metadata locally and changes require confirmation. Android still protects other apps’ private files and system areas. You can turn off the permission in Android Settings.
- **Choose folder** scans just the folder you approve and its subfolders. Open a folder such as DCIM or Documents and confirm **Use this folder**. Android disables that option at the storage root even if All files access is on.
- **Scan Atlas app storage** covers only Atlas’s private files.

On iPhone, tap **Choose folder**, browse to **On My iPhone** in Files, then select a folder. Atlas scans that folder and its subfolders. **Storage** shows device space separately. **Scan Atlas app storage** measures only the files Atlas keeps in its own Library. iOS does not offer a whole-phone file scan.

### Photos and videos on iPhone

Tap **Scan photos & videos** on the home screen or in **Storage**. Choose selected items or your full library at the iOS prompt. With limited access, use **Manage selected photos** to change the selection. Atlas reads media through PhotoKit. It does not modify your library, upload media or save your photo list in recent scans.

- Compare photo and video totals, switch between **All**, **Photos** and **Videos**, or use **Top 100** to rank measured items within the selected category. Tap a row for a local still preview, dimensions and capture date. Tap **Refresh** to rescan.
- Sizes refer to original resources. A Live Photo includes its still and paired motion clip in one row. Original and alternate images count together. Edited renditions and thumbnails are excluded.
- On iOS 27 or later, the first scan uses available size metadata, which may include iCloud originals. Choose **Measure local originals only** to check local availability. Earlier versions use local measurement automatically. Reading local originals can take time, especially for videos. Atlas disables network access for media requests and previews.
- If an original or a required component cannot be measured, **Largest first** lists it as unavailable after measured items. Unavailable items are excluded from totals and **Top 100**. Original sizes can differ from the space used by optimized copies on the phone.

The free-space bar reports how much space you can use on the selected volume. Refresh after clearing files to see the updated value. File filters change the folder chart only. Some storage providers cannot report capacity. Select the version badge for platform and technology details.

- **Scan** starts a new scan of the selected location. On Windows, type or paste a drive, folder or UNC share into the combo box, or choose a recent location. Press Enter or click Scan. Turn off **Ignore cloud storage** for network shares.
- Atlas remembers the last 10 distinct scan roots on this device. A successful repeat scan moves its location to the top. Cancelling, encountering a failed scan or browsing subfolders leaves the order unchanged. Starting Atlas does not rescan saved locations. If mobile folder access expires, use **Choose folder** again.
- **Contents** compares immediate children. Each folder includes its descendants.
- **Files** ranks individual files from all levels. **Folders** compares immediate subfolders.
- **Top 100** shows the largest 100 files on the scanned drive or in the current folder, including subfolders. Each row shows its rank, size and path. The list shows their combined size, while the chart covers the whole selection. Change file types or hidden visibility to rank matching files without rescanning.
- **Show hidden** starts on. Atlas includes dotfiles, dot folders and entries marked hidden by the filesystem. Turn it off to exclude hidden entries and their descendants. The app can only show items the system or storage provider makes available.
- Open **File types** after scanning to see counts and sizes for each category. Select one or more types, enter extensions such as `.zip, .bak, tar.gz`, or combine both. **Apply filters** includes any match once, ignoring case. Types are based on file names. **Clear** resets the types and keeps the hidden setting.
- Filters update the list, folder totals and charts from the same scan. **Matching size** shows the selected files’ total alongside the full scanned size. A folder marked **Filtered** has contents outside the selection. Use **••• → Show all types and hidden items** before changing that whole folder.
- The chart shows up to five items from the current page. Other includes remaining matching bytes in the current folder, including direct files in the Folders view. The donut center is the largest displayed item’s share.
- Select a folder to drill down. Up returns to its parent. Refresh repeats the scan from the original root.
- **Ignore cloud storage** starts on. It filters known sync-folder names, offline/recall flags and Windows network drives and UNC paths. Turn it off before selecting a network share. Provider detection is best effort. Links, Windows reparse points and junctions are always skipped, including some hydrated cloud items. Skipped data is excluded from totals.
- The total is the sum of file lengths in binary units. Sparse, compressed and shared data can occupy different physical space.
- On Linux, a scan of `/` skips virtual system folders such as `/proc` and stops at nested mounts. This keeps kernel data and mounted Snap contents out of disk totals and **Top 100**. To scan a separate volume, select its mount point directly. Atlas counts each excluded entry as skipped.
- On local Windows NTFS drives, Atlas counts each file ID once per scan. If several names share an ID, Atlas prefers a visible path, then the shortest path, breaking ties in ordinal order. **Hard linked** marks the name shown in the results. Atlas reports extra names separately from skipped items and protects folders containing excluded names from bulk changes. Scan a folder directly to see its own names. Removing one name will not free the file’s space while other links remain. On other filesystems or when IDs are unavailable, Atlas counts each name separately.
- Starting in v1.0.11, a Mac startup disk scan (`/`) follows the ordinary paths such as `/Users` and skips their duplicate routes on the Data volume. The skipped count includes these excluded folders. Data-only entries remain visible. Select mounted drives separately under **All drives**. Scanning a folder directly still works through either path. Compare **Scanned file sizes** with **used on disk**, which comes from the filesystem.

## Open a folder or file

Use the button beside the current folder or choose **•••** on a result. Opening an item in another app leaves the scan and scroll position intact. Selecting a folder name still navigates inside Atlas.

| Platform | Folder | File |
| --- | --- | --- |
| Windows | Open in Explorer | Open, Open with… or Show in Explorer |
| Mac Catalyst | Open in Finder | Open, Open with… or Open containing folder |
| macOS desktop (experimental) | Open in Finder | Open with the default app or open the containing folder |
| Android | Open in file manager for supported document providers | Open or Open with… using a temporary read grant |
| iPhone | Browse in Files using the system browser | Open with… using the system document menu |
| Linux (experimental) | Open in file manager | Open with the desktop default or open the containing folder |

Available apps and folder access depend on the operating system and document provider. Opening a file can launch another application. Choose files you trust.

## Change an item

Open **•••**. Operations that change storage ask for confirmation. Try a disposable folder first.

| Action | Result |
| --- | --- |
| Move | Choose a destination. Existing names are protected. Cross-volume directory moves and cross-provider moves may be refused. |
| Compress .7z | Write a sibling archive and leave the original intact. |
| Move to Trash | Move into a sibling directory named `.Atlas Trash`. This does not free space. |
| Compress to Trash | Create `.Atlas Trash/<name>.atlas.7z`, compare decoded contents to the source and remove the original only if the archive is smaller and passes verification. Needs temporary free space. |
| Restore | Open `.Atlas Trash` from its parent, then choose Restore on an item. Existing names are never overwritten. A compressed archive is removed after successful extraction. |
| Delete permanently | Remove the selection. No undo. |

Trash is app-managed and does not expire. It stays within the selected storage, so synced locations may propagate changes. Keep an independent backup. Compressed trash preserves names, ordinary file contents and empty folders. It does not preserve permissions, filesystem-specific metadata, alternate streams, extended attributes or timestamps. Use ordinary Trash if those matter. Avoid acting on files that other processes are editing. Filesystem operations are not atomic across an entire tree. If removal is interrupted, check both the source and the retained archive before retrying.

## Build locally

Open `DarkMatterAtlas.slnx` in Visual Studio with .NET 11 and the MAUI workloads. The Windows project runs unpackaged.

```powershell
dotnet restore DarkMatterAtlas.slnx
dotnet test tests/DarkMatterAtlas.Tests
dotnet build src/DarkMatterAtlas -f net11.0-windows10.0.19041.0
dotnet build src/DarkMatterAtlas -f net11.0-android -p:RuntimeIdentifier=android-arm64
```

On a Mac with the matching Apple workloads and Xcode, build `net11.0-ios` and `net11.0-maccatalyst`. Windows can opt into Apple reference compilation with `-p:AtlasApple=true` during restore and compilation. This does not sign, package or run Apple apps.

For a self-contained Apple silicon test build using the Avalonia desktop host, run `dotnet publish src/DarkMatterAtlas -p:AtlasDesktop=true -f net11.0 -c Release -r osx-arm64 --self-contained true`. This produces a directory of Mac binaries under `bin/Release/net11.0/osx-arm64/publish` in the app project. On macOS 14 or later, run `./DarkMatterAtlas` from that directory. Creating a Finder app bundle and notarizing it are separate steps.

On a Linux desktop with the .NET 11 SDK and MAUI build tools, run `dotnet run --project src/DarkMatterAtlas -f net11.0`. This experimental target uses the Avalonia MAUI desktop release candidate and calls `xdg-open` for external apps. To cross-build the desktop target on Windows, use `dotnet build src/DarkMatterAtlas -f net11.0 -p:AtlasLinux=true`. The Avalonia packages are scoped to the desktop target.

Android uses the system directory picker for single folders and optional `MANAGE_EXTERNAL_STORAGE` access for shared internal storage. Provider views support ordinary trash and moves where supported, deletion and archive export. Compressed trash requires a filesystem path and is unavailable for Android document trees. Apple platforms use security-scoped folder access. Mobile systems limit which folders can be selected.

## Layout

- `src/DarkMatterAtlas.Core` contains the directory queue, hierarchy, filtering, file actions and 7z verification using SharpCompress.
- `src/DarkMatterAtlas` contains the MAUI page, controller, platform pickers and resources.
- `tests/DarkMatterAtlas.Tests` creates disposable trees and validates scan and recovery behavior. On Windows it also checks compatibility with the system tar reader.

© 2026 Scott Emick. See [Third-party notices](THIRD-PARTY-NOTICES.txt) for the bundled Open Sans fonts.
