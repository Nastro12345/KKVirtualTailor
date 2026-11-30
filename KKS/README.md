# KKS Virtual Tailor 1.0.0 — experimental source port

Koikatsu Sunshine CharaStudio port of KK Virtual Tailor 1.0.0 (Review Edition). Free, MIT-licensed, AS IS. Original KK files are not changed. **Not compiled or tested in Sunshine by the packager.** A successful build is not proof of game compatibility.

## Requirements

- To run: Koikatsu Sunshine CharaStudio (Unity 2019.4), BepInEx 5 with Harmony, KKSAPI (1.42.1 or later recommended), and its usual dependencies.
- To build: .NET 8 SDK and internet access to restore public compile-time reference packages. The game itself is **not required to build**. No game files or dependency DLLs are distributed here.

## Build and installation

- Build without the game: in this `KKS` directory run `BUILD.cmd` (or `dotnet restore Source/KKSVirtualTailor.csproj --configfile NuGet.Config` followed by `dotnet build Source/KKSVirtualTailor.csproj -c Release --no-restore`). On success, the batch script creates `dist/KKS_VirtualTailor_v1.0.0_EXPERIMENTAL.zip` containing only the plugin DLL in its installation layout. See `build.log` on failure.
- Build and install on a tester's PC: close Studio, extract this folder anywhere, run `BUILD_INSTALL.cmd`, and enter the Sunshine root. It checks for KKS, BepInEx, Harmony and KKSAPI, builds and backs up the old plugin DLL before replacement. The path is stored locally in `game_path.txt`.
- Install a prebuilt release: close Studio, extract the release ZIP into the **Sunshine** root. Do not install it in original Koikatsu. Do not distribute or install the reference assemblies from NuGet.
- Select exactly one character and press **Left Ctrl + NumPad 3** (Num Lock on). Configuration: `BepInEx/config/local.kks.virtualtailor.cfg` (`[Hotkeys] ToggleWindowV2`).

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
- Harmony patches guard camera and guide-object input, with broad camera update methods disabled by default. They may conflict with camera, keybinding, object manipulation or other input plugins. Closing the window stops measurement and guarding according to the code, but patches remain installed until Studio exits. Auto refresh and complex meshes can affect performance. Close the window for animation playback and rendering; disable the DLL if conflicts persist. If the narrow input guard is insufficient, enable [Compatibility] LegacyCameraGuard in the config and restart Studio; this restores broad camera update hooks and may cause conflicts.
- No exhaustive compatibility testing, numerical accuracy certification, or guarantee against conflicts is provided. Back up important scenes and cards.

## Troubleshooting and removal

- No window: check the BepInEx log for `KKS Virtual Tailor`, confirm KKSAPI is installed and use the configured hotkey.
- No tape: select exactly one character, click Measure, enable Tape and select a row with a valid path.
- Input conflicts: disable Drag in scene and Lock camera, then close the window. If necessary disable the plugin and restart Studio.
- Build failure: inspect `build.log`; check the .NET SDK, access to the configured NuGet feeds and the restore/build output.
- To disable: exit Studio and rename `KKSVirtualTailor.dll` to `KKSVirtualTailor.dll.disabled`.
- To uninstall: exit Studio and remove the DLL from `BepInEx/plugins/KKSVirtualTailor/`. Optionally remove its config, backup DLL and exported reports. Do not remove shared dependencies.
- To roll back: with Studio closed, replace the current DLL with the saved `.dll.bak` (rename it to `.dll`).

Before sharing diagnostic logs, screenshots or reports, review them for private paths and character names.

## Developer notes

The separate SDK-style project `Source/KKSVirtualTailor.csproj` targets .NET Framework 4.6 and is attached to `KKSVirtualTailor.slnx` (Visual Studio 2022 17.14+ or compatible IDE). Build the project directly with .NET 8 SDK if the IDE does not support SLNX. NuGet.Config uses the public IllusionMods, BepInEx and NuGet.org feeds; direct dependency versions are fixed in the project. Package restore has not been executed in the packager environment. Third-party dependencies are not copied into the release ZIP.

- Direct character selection through `KKAPI.Studio.StudioAPI.GetSelectedCharacters()` and the documented `GetChaControl()` extension, compiled against KKSAPI; `KKAPI` is the shared namespace.
- Explicit BepInEx dependency on `KoikatuAPI.GUID`; separate plugin GUID and DLL name for KKS.
- Retains the original read-only mesh member discovery (`rendBody`, `objBody`, `objHead`) and bone-name heuristics. These require real Sunshine testing, including custom meshes.
- Harmony uses named input methods in `Studio.CameraControl` and `Studio.GuideMove` only. Broad Update/LateUpdate hooks are opt-in. The plugin removes only its own patches on destruction. Input hook coverage is not yet verified in KKS.
- Measurement mathematics, manual tape editing, calibration, UI and estimated EU size behavior are inherited from KK 1.0.0. The default 103.092781 cm/unit is also used for KKS in HeightBarX; actual model dimensions still need calibration. No new save or Timeline integration.

## Testing checklist before declaring KKS support

1. Verify restore and compilation; confirm only `KKSVirtualTailor.dll` is released.
2. Load Sunshine Studio with BepInEx/KKSAPI; check log for plugin load and input hook count.
3. Select one standard character, Measure; check body/head resolution, bone names and scale. Compare a known reference distance. Try a custom mesh and modified proportions.
4. Check tape overlay, tick spacing, translation/rotation length invariance, scaling, undo, window dragging, sliders, scene dragging and Help.
5. Close the window; test camera, object manipulation, Timeline, save/reload a copy of a scene and removal of the plugin. Do not assume compatibility until these tests pass.

## Reference sources

- https://github.com/IllusionMods/IllusionModdingAPI/blob/master/doc/KKAPI.Studio.md
- https://github.com/IllusionMods/IllusionLibs (reference packages and NuGet feeds)
- https://github.com/ManlyMarco/IllusionCheatTools/blob/master/KKS_CheatTools/KKS_CheatTools.csproj (KKS reference versions)
- https://github.com/starstormhun/StarPlugins/blob/master/src/MassShaderEditor.KoikatsuSunshine/MassShaderEditor.KoikatsuSunshine.csproj (Unity 2019.4 module references)
- https://github.com/ManlyMarco/Illusion_HeightBar/blob/master/Shared/HeightBar.cs (shared calibration)

Source is available under the MIT license. This is an unofficial third-party plugin provided AS IS, without guarantees or support promises.
