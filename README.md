# LXQuireCove

**0.1.1**  Updated window colors. Your files and saved preferences keep their existing format. Fixed rounding at narrow window sizes.


Browse local EPUBs across folders without importing them into another library.
Find an author, check a series in volume order and select the original file in Windows Explorer.

[简体中文](README.zh-CN.md) · [Build and tests](docs/testing.md) · [Rights](RIGHTS.md)

![The English bookshelf showing a selected series and its volumes](docs/preview.png)

## Run on Windows

1. Choose **LXQuireCove-Windows-x64.zip** from the release files. Windows x64 with .NET Framework 4.8 or later is required. Check the download against `SHA256SUMS.txt`. The executable is unsigned.
2. Right-click the ZIP, choose **Extract All** and double-click **LXQuireCove.exe**. No installer, account or network service is required. For a source checkout, follow [the build instructions](docs/testing.md).
3. Choose **Add folder** or drop several folders onto the window. Include only local, unprotected EPUBs that you have permission to process. The scan includes subfolders.

English is the initial language. Select **简体中文** or **English** at the top to switch in place. Windows controls some system dialogs.

## Find a book

- Select **Series** or **Authors**, choose a group and search within it. Each listed creator has a group. Results sort by series, numeric volume and title. An overlapping folder does not add the same path twice.
- **Missing info** filters by title, author, series or volume. A standalone book can legitimately have no series. A volume is missing only for a named series with no usable index. Those entries sort last in that series. The app does not infer missing books from number gaps.
- **Show path** displays the source. **Show in Explorer** selects the file without opening the book. If the book has moved, rescan. **Skipped** lists reasons for unavailable or unsupported items.
- **Reset** returns to all books. **Clear shelf** forgets all sources for this session. **Export CSV** saves the visible records with full paths in a new UTF-8 file. Choose a fresh filename and review it before sharing. Formula-like cells receive a leading apostrophe.

Use **Ctrl+O** to add a folder, **Ctrl+F** to search and **F5** to rescan. **Esc** cancels a scan or resets filters. Press **Enter** in the results to locate the selection. **F1** opens help.

## What stays on disk

Books are opened read-only. The catalog lives in memory and starts empty on every launch. The only application preference is an explicit language choice in `%LOCALAPPDATA%\LXQuireCove\language`. If storage fails the choice lasts for the session. Delete that preference to restore the English default. To remove the app, close it and delete the extracted files. Keep any exported CSVs you need.

The shelf uses the first OPF package and first usable series. It reads EPUB 2/3 creator fields, EPUB 3 collection refinements and the `calibre:series` and `calibre:series_index` extensions. Covers are typographic designs generated locally. The app does not read chapter text, fetch covers or remove protection. It conservatively skips encryption indicators, including possible font obfuscation, and unsupported packages. See [limits and verification](docs/testing.md).

## License

[MIT](LICENSE) · Version 0.1.1
