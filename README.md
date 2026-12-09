# Johnny Bravo IAS Viewer

A small, fast viewer for **NPS / IAS RADIUS accounting logs** (`IN*.log`) on Windows Server.
Same look and feel as the other Johnny Bravo tools (LAN Scanner, Partition Manager): light and dark theme,
Dutch / English / German interface, and an online update button.

![Connects](docs/screenshot-connects.png)

## Features

- **Choose the log folder** (default `C:\Windows\System32\LogFiles`, or the folder from the NPS configuration in `ias.xml`)
  and a file mask (`IN*.log`, several masks with `;`).
- Reads all three NPS log formats, detected per line:
  - **DTS compliant** (XML `<Event>` lines, the NPS default)
  - **Database-compatible / ODBC** (quoted CSV with the fixed NPS field order)
  - **IAS (legacy)** (header + attribute-id/value pairs)
- Files are opened shared, so NPS can keep writing while you read.
- Three views:
  - **Records**: every RADIUS packet (Access-Request/Accept/Reject, Accounting Start/Stop/Interim) with user, client,
    client IP, calling station (MAC), user IP, authentication type, network policy, reason code, server and file:line.
  - **Connects**: request → accept/reject → accounting start … stop correlated into one row with start/stop time,
    duration, user IP, input/output octets, *Connect Request* (reason code) and *Connect Result* (Acct-Terminate-Cause).
  - **Rejected**: every failed attempt with the reason code, its name and a plain-language explanation.
- Period filter (today, 7 / 30 / 90 days, everything), instant search over all columns (`-word` excludes),
  sort by any column, resizable columns, **Live** mode (re-reads every 15 s).
- Double-click a row for all raw fields (with decoded values); right-click to filter on user, client or MAC.
- Export the current view to CSV (Excel-friendly, follows the regional list separator).
- **Update button**: checks the latest GitHub release, downloads the matching installer / MSI / portable zip,
  verifies it against `SHA256SUMS.txt` and installs it. Optional automatic check at start.

![Records](docs/screenshot-records.png)
![Rejected (dark)](docs/screenshot-rejected-dark.png)
![Details](docs/screenshot-details.png)

## Requirements

- Windows Server 2012, 2012 R2, 2016, 2019, 2022, 2025 (also Windows 8.1 / 10 / 11), x64 and ARM64 (x86 works too).
- .NET Framework 4.5 or newer — built into every supported Windows Server version, nothing to install.
- Reading `C:\Windows\System32\LogFiles` needs local administrator rights; the program asks for elevation when you are an admin.

## Install

Download from [Releases](https://github.com/johnverburg/IAS_VIEWER/releases/latest):

| File | Use |
|---|---|
| `JohnnyBravo-IASViewer-Setup-x.y.z.exe` | Interactive installer (Start menu, optional desktop shortcut). Silent: `/S` |
| `JohnnyBravo-IASViewer-x.y.z-x64.msi` / `-x86.msi` | Per-machine MSI for GPO / Intune / SCCM. Silent: `msiexec /i … /qn` |
| `JohnnyBravo-IASViewer-x.y.z-portable.zip` | Run without installing; settings stay next to the exe |
| `SHA256SUMS.txt` | Checksums (also used by the in-app updater) |

Command line: `--demo` (sample data), `--folder <path>`, `--lang nl|en|de`, `--theme auto|light|dark`.

## Build

Builds on Linux (no Windows needed):

```bash
sudo apt install mono-devel dotnet-sdk-8.0 nsis wixl zip   # Roslyn + .NET 4.5 reference assemblies + installers
./build.sh      # out/JohnnyBravo-IASViewer.exe
./package.sh    # release/: Setup.exe, MSIs, portable zip, source zip, SHA256SUMS.txt
./shot.sh docs/x.png light en 1   # screenshot of the demo under Xvfb + Mono
```

Tests for the three parsers and the connect correlation are in `tests/Tests.cs`.
