# KK Virtual Tailor 1.0.0

A free, source-included measurement tool for Koikatsu CharaStudio. Measure the current character mesh, display virtual measuring tapes, and manually adjust their position and shape. This is the final **as-is** release of the 0.1.4 feature set, with English UI, in-app help and an updated installer.

## Requirements

- Windows, original Koikatsu / CharaStudio (Unity 5.6).
- BepInEx 5, Harmony (0Harmony.dll), and KKAPI (StudioAPI).
- Windows .NET Framework 4.x C# compiler (`csc.exe`, normally installed with the framework).
- A working modded CharaStudio installation. No game files or third-party DLLs are distributed here.

The 0.1.4 predecessor was reported working on Koikatsu BetterRepack RX22 with Unity 5.6.2, BepInEx 5.4.23.5 and KKAPI 1.48.1. The English 1.0.0 release has not been compiled or run in CharaStudio by the packager. Compatibility with Koikatsu Sunshine, other Illusion games, the character maker and other configurations is not established.

## Installation / update

1. Exit CharaStudio completely. Save your work first.
2. Extract the entire ZIP into any writable folder (not necessarily the game folder).
3. Run `BUILD_INSTALL.cmd`. Enter the game root directory containing `CharaStudio.exe`. A previously entered path can be reused with Enter.
4. The script checks for a running CharaStudio process and required libraries, compiles the source against your local game libraries, backs up an existing DLL as `.dll.bak`, and installs `BepInEx/plugins/KKVirtualTailor/KKVirtualTailor.dll`.
5. After `SUCCESS`, start CharaStudio. Select exactly one character in the Workspace and press **Left Ctrl + NumPad 3** (Num Lock on).

No network download or administrator privileges are required if the game folder is writable. The installer stores the game path locally in `game_path.txt` and creates `build.log` and `build/KKVirtualTailor.dll`. Do not redistribute those generated files or logs. If a DLL is locked, exit Studio and retry.

To change the hotkey, use BepInEx Configuration Manager if installed, or edit `BepInEx/config/local.kk.virtualtailor.cfg` while Studio is closed. The setting is `[Hotkeys] ToggleWindowV2`. Existing 0.1.4 settings are preserved. Avoid duplicate copies of the plugin in other folders.

## Quick start

1. Use a neutral standing pose with the arms away from the torso, feet level and no animation.
2. Open the window, click **Measure**, and select a measurement row to see its tape. Enable **Tape** and optionally **1 cm ticks**.
3. Inspect the tape from several camera angles. Automatic measurement levels are experimental.
4. For coarse correction, enable **Manual section levels** and adjust the corresponding slider. Levels are percentages of hip-to-neck height; negative values are below the hips. Changing a level rebuilds that section and discards its manual edits.
5. For fine correction, enable **Edit selected tape**. Use **Whole tape** or **Points**. The **Help** button opens the built-in guide; **Back** returns to measurements.

## Features and controls

| Feature | Behavior |
| --- | --- |
| Automatic measurements | Vertical height when the head mesh is found; torso and limb joint distances; available finger bone chains; bust, underbust, waist and hip circumferences. |
| Circumferences | Convex hull of a planar mesh section, intended to approximate a taut tape. Arm-weighted geometry is filtered heuristically. |
| Whole tape | Move on X/Y/Z; rotate on X/Y/Z; uniformly scale or change X width, Y height or Z depth separately. Step controls are in cm, percent and degrees. |
| Points | Select, insert, delete or move individual points. Coordinate fields use centimeters relative to the hip origin in character axes. |
| Drag in scene | Drag a tape segment in Whole tape mode or a point in Points mode. Movement follows the camera plane; use axis buttons for depth. Disable when manipulating other scene objects. |
| Undo | Toggles the last two states of the selected tape; not a multi-step undo history. |
| Auto contour | Discards edits to the selected measurement and recalculates it. Reset all edits discards all custom contours. |
| Auto refresh 1s | Re-measures the current pose approximately once per second when eligible; disabled while manual contours exist. |
| Lock camera | Manual input lock while the window is open; use only if needed. |
| Copy measurements / Export TXT | Copies the report to the clipboard or writes it to `BepInEx/VirtualTailor/`. |
| Log diagnostics | Writes mesh, camera and measurement information to `BepInEx/LogOutput.log`. |

Drag the title bar to reposition the fixed-size window. For whole-tape operations, X is lateral, Y vertical, and Z depth in character coordinates. Translation and rotation preserve 3D length (up to numerical rounding); scaling changes the length. Inserting a point at the midpoint of a segment preserves its length. The displayed circumference is the sum of the 3D segment lengths, not a screen-space distance.

## Units and bra-size estimate

The default conversion is **103.092781 cm per Unity unit**. This is a starting calibration, not a universal physical guarantee. Enter a positive calibration value and click Apply, or Reset to restore the default. Calibrate using a known world-space distance. Tape ticks are placed by cumulative path length at 1 cm intervals (maximum 2,000 ticks).

The EU bra size estimate uses the rounded underbust band and the difference between bust and underbust circumferences. It retains the original experimental lookup (AA–H, with out-of-range messages). Sizing conventions vary by brand and region. This is not a validated sizing standard, fitting recommendation, cup-volume calculator, or pattern-making tool. Correct both tapes before using the estimate. No cup shape, volume or physical compression is calculated.

## Limitations and compatibility

- Current-pose CPU-baked geometry is measured, not a reconstructed neutral body. Clothing/hair are intended to be excluded by selecting body/head renderers; unusual meshes may be missed or misidentified. GPU-only deformation is not captured.
- Body sections, anatomical levels, joint names and arm filtering are heuristic. Unusual body proportions, pose or mesh topology can produce inaccurate results. Finger chains may be incomplete or absent.
- Manual contours are not constrained to the body: they may pass through it or float above it. There is no collision solver, automatic tightening or tissue compression. The overlay is drawn on top of the scene rather than depth-tested.
- Manual edits are session-only. They reset when the selected character changes, do not automatically follow changes in pose or proportions, and are not written to character cards, poses or scene saves. Re-measure after editing the character. Auto section widths/depths are not updated by custom contour edits.
- The plugin reads body mesh and bone data and maintains its own temporary geometry. It does not intentionally modify character bones, render meshes, Timeline tracks or save data.
- Harmony patches guard camera and guide-object input, including some broad camera update methods. They may conflict with camera, keybinding, object manipulation or other input plugins. Closing the window stops measurement and guarding according to the code, but patches remain installed until Studio exits. Auto refresh and complex meshes can affect performance. Close the window for animation playback and rendering; disable the DLL if conflicts persist.
- No exhaustive compatibility testing, numerical accuracy certification, or guarantee against conflicts is provided. Back up important scenes and cards.

## Troubleshooting and removal

- No window: check the BepInEx log for `KK Virtual Tailor`, confirm KKAPI is installed and use the configured hotkey.
- No tape: select exactly one character, click Measure, enable Tape and select a row with a valid path.
- Input conflicts: disable Drag in scene and Lock camera, then close the window. If necessary disable the plugin and restart Studio.
- Build failure: inspect `build.log`; check that the framework compiler, BepInEx and game libraries exist and that Studio is closed.
- To disable: exit Studio and rename `KKVirtualTailor.dll` to `KKVirtualTailor.dll.disabled`.
- To uninstall: exit Studio and remove the DLL from `BepInEx/plugins/KKVirtualTailor/`. Optionally remove its config, backup DLL and exported reports. Do not remove shared dependencies.
- To roll back: with Studio closed, replace the current DLL with the saved `.dll.bak` (rename it to `.dll`).

Before sharing diagnostic logs, screenshots or reports, review them for private paths and character names.

## Developer setup (Visual Studio / MSBuild)

The solution `KKVirtualTailor.slnx` contains `Source/KKVirtualTailor.csproj`, which compiles the same source file as `BUILD_INSTALL.cmd`. Use Visual Studio 2022 17.14 or newer (or another IDE with SLNX support), with C# / .NET Framework development tools. The project targets the legacy .NET Framework 3.5 profile used by original Koikatsu; the necessary targeting tools may need to be installed separately.

1. Copy `Local.Build.props.example` to `Local.Build.props` in the repository root.
2. Edit `KoikatsuRoot` to point to your own Koikatsu folder containing `CharaStudio.exe`. XML-escape special characters if needed (e.g. `&amp;`). Alternatively, pass `/p:KoikatsuRoot="C:\Games\Koikatsu"` to MSBuild or set the `KoikatsuRoot` environment variable before launching the IDE.
3. Open `KKVirtualTailor.slnx`, choose **Release**, and build the project. Its output path is `Source/bin/Release/KKVirtualTailor.dll`.
4. Copy only the plugin DLL to the game plugin folder while Studio is closed, or use the existing `BUILD_INSTALL.cmd` for the established build-and-install workflow. The IDE build does not install automatically.

From a Visual Studio Developer Command Prompt, the project can also be built with:

```bat
msbuild Source\KKVirtualTailor.csproj /t:Build /p:Configuration=Release
```

References resolve to the original game's Managed folder and BepInEx core. No game assemblies are included or copied into the output by the project. KKAPI is used at runtime via reflection (`Selected`); it is not a compile-time reference. Other reflection is used for member discovery and Harmony input patches. This formatting revision deliberately retains those behaviors for review; it does not port to KKS or replace reflection with typed KKAPI calls.

The formatting revision changes whitespace only in the C# source. It was checked by comparing the original and revised non-whitespace lexical tokens, including strings and comments. The Visual Studio/MSBuild build and the reformatted version still need a Windows compilation and in-game check; the existing batch build remains unchanged.

Do not commit `Local.Build.props`, generated binaries, private logs, or local game paths. The `.gitignore` covers these files. Publish compiled plugin binaries separately through GitHub Releases.

## Source and redistribution

`Source/KKVirtualTailor.cs` contains the complete plugin source. `BUILD_INSTALL.cmd` is both the build script and installer. The archive is a source release, not a precompiled binary release. To build without installing, use the compiler command in the script and omit the installation steps.

The plugin source and accompanying release files are available under the MIT license (see `LICENSE.txt`). Free of charge; redistribution and modification are permitted under its terms. Koikatsu, Unity, BepInEx, Harmony and KKAPI are separate products/projects under their respective licenses. This is an unofficial third-party plugin, not affiliated with their developers.

Provided **AS IS**, without warranty or promise of updates or support.
