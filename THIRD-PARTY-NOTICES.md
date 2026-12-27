# Third-Party Notices

This project uses the following open source components. Versions are those referenced at the time of writing.

| Component | Used for | License |
|---|---|---|
| [Unicode CLDR](https://cldr.unicode.org/) | Turkish currency names | Unicode-3.0 |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) 12.2 (incl. Themes.Fluent, Fonts.Inter, Desktop) | UI framework | MIT |
| [Avalonia.Controls.DataGrid](https://github.com/AvaloniaUI/Avalonia.Controls.DataGrid) 12.1 | Grids | MIT |
| [ScottPlot](https://github.com/ScottPlot/ScottPlot) 5.1 | Charts | MIT |
| [OxyPlot](https://github.com/oxyplot/oxyplot-avalonia) 2.2 *(spike only, for comparison)* | Charts | MIT |
| [Microsoft.Data.Sqlite](https://github.com/dotnet/efcore) 11.0 | SQLite access | MIT |
| [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw) 3.0 | SQLite native bindings | Apache-2.0 |
| [SQLite](https://sqlite.org/) | Local database engine | Public domain |
| [NSec](https://github.com/ektrah/nsec) 26.4 | Cryptography | MIT |
| [libsodium](https://github.com/jedisct1/libsodium) 1.0.22 | Cryptography (native) | ISC |
| [Tmds.DBus.Protocol](https://github.com/tmds/Tmds.DBus) 0.95 | Linux notifications over D-Bus | MIT |
| [DesktopNotifications.Windows](https://github.com/pr8x/DesktopNotifications) 1.3 *(spike candidate)* | Windows toast notifications | MIT |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) 8.4 | MVVM helpers | MIT |
| [xUnit.net](https://github.com/xunit/xunit) v3 *(tests only)* | Testing | Apache-2.0 |
| [SkiaSharp](https://github.com/mono/SkiaSharp) / [HarfBuzzSharp](https://github.com/mono/SkiaSharp) | Rendering (via Avalonia), PDF export | MIT |

## Evaluated and rejected

| Component | Reason |
|---|---|
| Avalonia.Controls.TreeDataGrid 12.x | Requires `AvaloniaUI.Licensing` (commercial license). |
| DesktopNotifications.FreeDesktop 1.3.1 | Depends on Tmds.DBus 0.9.1, which has a known high-severity vulnerability (GHSA-xrw6-gwf8-vvr9). |
| LiveCharts2 2.2.0 | Built against Avalonia 11, not 12. |
| OxyPlot 2.2 | Works, but ScottPlot was preferred in the side-by-side test. Used only in the spike. |
| SQLitePCLRaw.bundle_e_sqlcipher 2.1.x | Not compatible with SQLitePCLRaw 3.x used by Microsoft.Data.Sqlite 11. |
