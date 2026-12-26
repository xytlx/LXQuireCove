# Build and verification

Use x64 Windows PowerShell 5.1 on Windows with .NET Framework 4.8 or later.
Run these commands from the source root. The build uses the system C# compiler,
local WPF assemblies and the paths in `icon.svg`. It does not download packages.

```powershell
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File .\build.ps1
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File .\tests\verify.ps1 -Exe .\bin\LXQuireCove.exe
```

To check a binary from the Windows ZIP, supply its extracted path to `-Exe`.
Use a trusted build only. The verifier loads the indicated assembly directly.
The build creates a single executable. Compilation identifiers and timestamps
can differ between builds.

## Coverage

- Generate 100 original EPUB fixtures with both OPF versions in four directories. Use overlapping roots to check path deduplication. Expect 10 series, multilingual creators, 10 contributions from one coauthor, 22 distinct incomplete records and 20 missing volumes. Check the order of 2, 2.5 and 10. Include deliberately incomplete metadata rather than requiring full EPUB conformance.
- Exercise 16 rejected inputs including both ZIP encryption flags, rights and encryption markers, unsafe paths, a remote manifest item, duplicate names, an unsafe secondary package path, DTDs, invalid containers and size limits. Test a non-series set, an invalid volume, a long title and an unavailable directory separately.
- Check original paths, SHA-256 and modification times, cancellation, filtering, missing-file recovery, CSV headers, quoting, formula protection and refusal to overwrite.
- Render the actual WPF content offscreen. Exercise the controls in English and Simplified Chinese under a Chinese UI culture. Check manual switching during scanning, selection, scroll, query, group, field, saved choice, bad preference and unavailable storage. Intercept the final Explorer launch and inspect the command. The test does not open Explorer or drive native file dialogs.
- The verifier works in a new temporary directory, then removes it. To inspect the rendered states, append `-Screens .\bin\shots` to the test command. Use a fresh output folder as the PNG names are fixed.

The release target is Windows x64. Verification was performed on Windows 11 x64
with .NET Framework 4.8.1. No macOS or browser build is included.

## Input boundaries

The program reads the ZIP directory, local headers, mimetype, container and first
package document. It never extracts the archive. It is a metadata tool, not a
full EPUB validator. A syntactically acceptable package can still contain
unreadable chapters. Use trusted files you have permission to process.

| Resource | Limit or policy |
| --- | --- |
| Archive | 128 MiB, 4,096 entries, 512 MiB declared total, 4 MiB central directory |
| ZIP layout | Single disk, standard ZIP, stored or deflated, no protected entries |
| Container and OPF | 64 KiB and 1 MiB respectively, XML depth below 64, DTDs prohibited |
| Text | 2,048 characters per field, 32 creators, 4,096 creator characters in total |
| Scan | Up to 10,000 results or 200,000 visited entries, then a limit notice in Skipped |

Only regular local files and directories are intended. Network paths, reparse
points and offline placeholders are excluded. Uncommon encodings, unusual
references, multiple renditions, very long paths and unsupported volume
notations may be skipped or produce incomplete results. The volume field
accepts nonnegative decimal values with a period. Matching uses creator names
as written, without inferring identities or splitting a single name field.
The scanner cannot establish whether a user has rights to a book.
