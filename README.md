# Beast Hub 0.6.0 · preview

**Mouse tests** measures motion report rates, effective DPI, rapid click repeats, five button states and wheel direction. Select an input device, run a test and compare saved results under History. Export local measurements to JSON or CSV. [Measurement notes](docs/MOUSE_TESTS.md).

![Live rate plot with simulated data](assets/MousePolling.png)

## Migration Center

Open **Migration Center** to pick a detected database, file or folder. The wizard checks each profile against the connected Beast X Max. Preview changes, exclude categories, choose alternatives for unsupported DPI or rates and save locally. Software macros and device writes require separate consent.

Back up a single profile, all profiles and macros, or parsed source settings to a `.bhprofile` file. Importing it on another computer repeats the target checks. Vendor support varies by format and version. See the [matrix and migration guide](docs/IMPORT.md) and [test results](docs/TESTING.md).

![Migration Center](assets/Migration.png)

## DPI editor

Drag any DPI card to rearrange levels in **Sensitivity**. Press Esc to cancel or Ctrl + Left / Right to move a focused card. The X/Y pair, color and active selection follow the level. Use **Apply** to update the device and **Save profile** to keep the order locally.

![Reordering DPI levels](assets/DpiReorder.png)

Opening **Sensitivity** from Overview or the sidebar selects the mouse’s active DPI level and allows immediate editing.

![Review mouse settings](assets/Apply.png)

[Device support](docs/DEVICES.md) · [Performance measurements](docs/PERFORMANCE.md) · [Test results](docs/TESTING.md)

This branch adds mouse recognition, cached artwork, RGB control for compatible Windows LampArray zones and six DPI indicator colors on Beast X Max. Select **Sensitivity → color → Colors only** to update the palette without changing sensitivity. The preview copies profiles and macros to its own data folder on first use.

![DPI indicator color control](assets/Sensitivity.png)

**Windows desktop software for the WLMOUSE Beast X Max** · [Русская версия](README.ru.md) · [Previous release v0.2.0](https://github.com/man1akmn/BeastHub/releases/tag/v0.2.0)

Configure sensitivity, switch mouse settings when a game opens and edit input macros from one desktop app. Profiles stay local. Optional artwork downloads contact manufacturer catalogs. The self-contained Windows x64 build includes the .NET runtime.

![Beast Hub dashboard showing the mouse, battery, DPI and polling rate in demo mode](assets/Overview.png)

## Try it without a mouse

Extract the portable ZIP, open PowerShell in the extracted folder and run the following command.

```powershell
.\BeastHub\BeastHub.exe --demo
```

Open **Sensitivity**, change a DPI stage and switch profiles. Demo mode uses a simulated device and separate settings. It makes no HID writes. Macro testing can still send real input to Windows. Use an empty text document and press **Ctrl+Shift+F11** to stop playback.

For a real device, exit the demo from the tray, connect the Beast Max 8K receiver, close other mouse configuration tools and launch BeastHub.exe normally. **Save profile** stores a local copy. **Apply** writes DPI-only edits immediately. Other manual changes open a review showing just the changed values. Selecting a profile from the tray still requires review before writing.

## What the app handles

| Workflow | Implementation |
| --- | --- |
| Device setup | Read battery, firmware, DPI and polling rate. Edit DPI stages, sensor settings and button mappings. |
| Application profiles | Associate a profile with an executable. Opt in to automatic switching when the foreground application changes. |
| Macro editing | Record in a dedicated window, reorder steps, adjust delays, undo edits and exchange validated JSON files. |
| Playback | Run once, repeat while held, toggle or repeat a fixed number of times. Bind the wheel click or either side button per profile. |
| Daily use | Switch between English and Russian, minimize to the tray and configure startup and battery alerts. |

![Three-pane macro editor with the library, action sequence and playback controls](assets/Macros.png)

## Engineering decisions

**Verifying device writes.** A successful USB transfer alone cannot tell the user whether a setting changed. Beast Hub serializes HID requests, takes a snapshot before writing and reads back the result. Unrecognized firmware and interfaces are blocked from writes.

**Keeping input under control.** The player allows one sequence at a time, tracks synthetic presses and attempts to release them on cancellation, loss of focus or disconnection. Recording ends when the dedicated window loses focus. Playback uses Windows SendInput and requires Beast Hub to stay open. The original button action remains active.

**Separating hardware from the UI.** The WPF application uses MVVM and dependency injection. Core owns domain rules, Devices implements the HID transport and Infrastructure provides storage and Windows integration. Tests can exercise the same logic without touching a physical device.

## Verification and limits

The 0.3.0 test run passed **165 xUnit tests** and **45 UI, integration and artwork checks**. On one Beast X Max with an 8K receiver and firmware 1.0.2.7, testing confirmed reads and reversible changes to DPI and polling rate. Physical macro triggers, real input delivery and disconnect behavior still require manual validation. The 1K mini receiver is unsupported.

The ZIP and per-user MSI are unsigned preview builds. Check the SHA-256 sums in the release before installation. Some games restrict automation. Review their rules before using macros.

## Build from source

Use Windows x64, PowerShell 7 and the .NET 10 SDK. Run from the repository root.

```powershell
.\scripts\build.ps1
.\scripts\test.ps1
.\scripts\publish.ps1
```

Publishing produces a self-contained folder, portable ZIP, WiX installer and checksums under `dist`. Use `-SkipInstaller` to omit the MSI.

## Documentation

Technical notes are available in Russian.

[Architecture](docs/ARCHITECTURE.md) · [HID protocol](docs/PROTOCOL.md) · [Feature support](docs/SUPPORTED_FEATURES.md) · [Macro guide](docs/MACROS.md) · [Testing](docs/TESTING.md) · [Known issues](docs/KNOWN_ISSUES.md) · [Changelog](CHANGELOG.md)

[MIT license](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.md) · [Developer profile](https://github.com/man1akmn)

Independent project. WLMOUSE and Beast X Max are trademarks of their respective owners.
