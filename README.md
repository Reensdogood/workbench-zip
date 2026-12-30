# myzip

## 1.0.11
- Registers `.z00`–`.z99` and `.a00`–`.a99` split parts for opening in myzip and adds Explorer commands to view an archive's list or extract it. Windows may require a user to confirm a protected existing default in Settings.
- Explorer's archive-list command opens the archive in the myzip window. It is not a Windows Preview pane extension. Compress commands operate on one selected file or folder; on Windows 11 they may appear under Show more options.
- Removes per-user split associations and owned context commands during uninstall, restoring previous per-user defaults where possible.

## 1.0.10
- Open and extract split ZIP archives from their `.zip`, `.z01`, `.z02`, etc. parts, and split ALZ archives from their `.alz`, `.a00`, `.a01`, etc. parts when the optional UnEGG module is installed.
- Keep all parts in the same folder. Missing parts cause an error; archive parts are protected against overwriting during extraction. File extensions may need to be associated with myzip in Windows before double-clicking individual parts.

## 1.0.9
- Fixed startup failure caused by applying the folder split-pane minimum widths before the form finished laying out.

## 1.0.8
- Added an Explorer context-menu command to open an archive's contents directly.
- Added a folder hierarchy with expand/collapse controls and folder-scoped entry listing.
- Added selectable archive-name and plain-text preview encodings, including UTF-8 and Korean CP949.
- Kept password validation tied to full entry-stream verification; listing metadata alone does not prove a password is correct.
- Fixed archive-test completion counts when no progress callback is attached, so a valid encrypted archive no longer reports zero verified entries.

myzip is an independent, ad-free Windows x64 archive utility. The source code written for this project is licensed under the MIT License in [`LICENSE`](LICENSE).

## Features

- Open, list, test, and extract ZIP, 7z, RAR, TAR, and other formats supported by SharpCompress.
- Create ZIP and 7z archives with fast, balanced, and smaller-size presets.
- Extract password-protected archives when supported by the format/library.
- Drag and drop archives into the window.
- Open an archive immediately when Windows launches myzip with a file path (including ZIP double-click associations).
- Block archive path traversal and refuse links that could redirect extraction outside the destination.
- Open archive entries in their Windows default applications; files stage in a private temporary folder, and EXE/MSI launches require confirmation.
- Preview images, PDF, text, Office Open XML, and HWPX entries from the archive. Office and HWPX previews extract readable text and do not reproduce original page layout.
- Check archive entries before extracting or deleting them; an empty check selection extracts the full archive.
- Add files or remove checked entries, then save the edited contents as a new ZIP or 7z archive.
- The Windows installer adds Explorer commands for compressing one selected file/folder and extracting a supported archive beside itself into a folder named after the archive.
- Optional ALZ/EGG extraction support through ESTsoft's unmodified UnEGG64 module. This module is not included in this repository or covered by the project's MIT license.

## License and third-party components

The MIT license applies to myzip's original source code and icon only. It does not relicense third-party components. SharpCompress is distributed under its own MIT license; its notice is in [`licenses/SharpCompress-MIT-LICENSE.txt`](licenses/SharpCompress-MIT-LICENSE.txt). Microsoft WebView2 and .NET runtime components keep their respective Microsoft notices; packaged notices are in `docs/licenses/`.

### Optional ALZ/EGG support: personal use only

The optional `UnEGG64.dll` is proprietary third-party software from ESTsoft and is deliberately excluded from this public repository and its MIT license. The project does not modify or redistribute this DLL here. If you choose to enable ALZ/EGG extraction, obtain the official module and follow its current license. This configuration is intended for your own personal, non-commercial use; commercial use or redistribution requires checking the current ESTsoft terms and obtaining any required permission. The app does not create ALZ/EGG archives.

Official ESTsoft information: https://altools.co.kr/service/FAQ?no=262

## Build

Install the .NET 8 SDK on Windows, then run:

```powershell
dotnet publish .\myzip.csproj -c Release -r win-x64 --self-contained true
```

The self-contained build emits a single `myzip.exe`. To enable optional ALZ/EGG support for personal use, obtain the official module and build with `-p:IncludeUnEggModule=true`; the module must be placed at `vendor/estsoft/UnEGG64.dll` and is copied separately next to `myzip.exe`. Without that module, other supported archive formats remain available.

To create the Windows setup program, publish the public build to `publish-public` and compile [`installer/myzip.iss`](installer/myzip.iss) with Inno Setup 7. The installer defaults to `{autopf}\myzip` (on x64 Windows, `C:\Program Files\myzip`) and creates a Start menu shortcut. A desktop shortcut is optional. During an interactive install, the user can register all supported archive formats, choose ZIP/7Z/RAR/TAR individually, or skip file associations. The installer opens Windows Default Apps for the user to confirm the selected defaults; Windows does not permit the installer to silently take over protected file associations. Silent updates leave existing file-association choices alone.

The Explorer commands are registered for one selected item at a time. On Windows 11 they may be listed under **Show more options** because the installer uses built-in registry verbs instead of an in-process Explorer extension.

Archive entry names honor UTF-8 markers and otherwise try common Korean, Japanese, Chinese, Cyrillic, Western, and DOS code pages so older archives with non-Unicode names remain readable. Text previews honor UTF-8/UTF-16/UTF-32 byte-order marks, prefer valid UTF-8, and detect common legacy encodings when UTF-8 is invalid or appears mojibaked. Decoding only changes the displayed text; archive and document bytes are left untouched. Text whose original bytes were already replaced with `�` or otherwise discarded cannot be reconstructed reliably.

To preview an item, open an archive, then select or check exactly one supported file and choose **미리보기** from the toolbar or the item's right-click menu. The preview opens in a separate window. Double-click continues to open the item with its Windows default application.

## GitHub releases and automatic updates

The app checks the latest public GitHub Release once per day at startup. If a newer version is available, myzip shows its release notes and asks before downloading the installer. It verifies the installer against the SHA-256 asset and then starts the setup program for the current install folder; Windows may request administrator approval. The app never installs an unverified file.

To publish a release, set the same version in `myzip.csproj` and `installer/myzip.iss`, commit the change, and push a matching version tag. The workflow in [`.github/workflows/release.yml`](.github/workflows/release.yml) builds the public installer and portable ZIP, generates the checksum, and uploads all three to GitHub Releases. Public releases exclude the proprietary UnEGG module. Existing personal installations retain a separately supplied module when updated; a fresh public install does not include ALZ/EGG support.

When myzip is selected as the `.zip` default app in Windows Settings, Windows passes the double-clicked archive path to the app. myzip reads that argument and opens the archive directly. Double-clicking a file inside an archive extracts it to a private temporary folder and opens it with its Windows default application. Files remain available in `%TEMP%\myzip-open` and folders older than seven days are cleaned up when myzip next opens. EXE/MSI entries require explicit confirmation; EXE packages and their archive contents are staged together, while MSI files are launched through Windows Installer in interactive mode. Installation elevation prompts are handled by Windows. Viewer and codec support depends on the applications installed on the PC.

## Folder layout

- `myzip.exe`: app and bundled .NET runtime.
- `UnEGG64.dll`: optional, separately licensed ALZ/EGG module; only present in personal builds where supplied.
- `docs/`: user and third-party license notices in packaged builds.
- `assets/`: source icon assets.

No database is required.
