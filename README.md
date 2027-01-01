# VRiMS developer starter

This package provides Unity setup and exporters for VRiMS. Choose either a standard OpenXR project or an ORamaVR Creator/MAGES project. ORamaVR software and credentials are never bundled.

## Standard OpenXR projects (no MAGES)

1. Install Unity 6000.3.10f1 with Windows, WebGL and Android Build Support, including the Android SDK, NDK and OpenJDK. Install Git.
2. In a new or existing Unity project, choose **Window > Package Manager > + > Add package from git URL** and enter `https://github.com/the3miaphysite3engineer3/vrims-unity-sdk.git#v0.2.18`.
3. Choose **VRiMS > Setup Standard OpenXR Project**. If it adds packages, wait for Unity to finish importing and run it again. It configures Unity OpenXR, XR Interaction Toolkit, URP, WebXR Export, and the Windows/Android OpenXR and WebGL WebXR loaders. It does not install Creator or require an ORamaVR account. Existing vendor loaders are reported for review rather than replaced.
4. Author and save the scene, including the simulation, interactions, target-specific input and WebXR support. For a standalone headset player, choose the matching **VRiMS > OpenXR Profiles** command. Pico additionally needs the separately installed and enabled PICO OpenXR SDK. Quest and Pico share Android settings: resolve conflicting enabled vendor features before switching. SteamVR uses the Windows OpenXR player and DLC.
5. Select **VRiMS > Export Open Scene as Paired WebXR Quest Pico and Windows ZIP**. Upload this ZIP to the assigned VRiMS simulation request for review. Individual Windows, Quest, WebXR and paired WebXR/Pico export menus are also available.

| Delivery | Exported content | Additional runtime requirement |
| --- | --- | --- |
| WebXR | WebGL player and WebXR template | Browser input and tracking-origin alignment |
| Quest | Android asset bundle | Compatible Quest base player and Meta OpenXR configuration |
| Pico | Android asset bundle | Compatible Pico base player and PICO OpenXR configuration |
| Windows / SteamVR | Windows asset bundle | Compatible Windows player; SteamVR runtime and controllers for VR |

The paired exporter uses one saved scene and checks its source fingerprint across outputs. It does not create all platform players, convert a desktop/XR rig into WebXR, or automatically record and replay instruments or surgical actions. Build a compatible player containing the scene's managed code, wire any scene-specific recording and instrument replay, and test each target. Source fingerprints cannot prove identical binaries or runtime behavior. The standard OpenXR setup does not remove MAGES from a project that already has it.

## ORamaVR Creator/MAGES setup

1. Install **Unity 6000.3.10f1** through Unity Hub with **Windows Build Support** and **WebGL Build Support** (add **Android Build Support** with Android SDK & NDK Tools and OpenJDK if you will use the Quest menu items).
2. Create a new Unity project (any template).
3. In Unity choose **Window > Package Manager > + > Add package from git URL**, and enter `https://github.com/the3miaphysite3engineer3/vrims-unity-sdk.git#v0.2.18`. Git must be installed. Alternatively, extract the downloadable ZIP outside the project, choose **Add package from disk**, and select `developer-sdk/package.json`.
4. Run **VRiMS > Setup Developer Project**. On the first run it writes the scoped registries (`npm-registry.oramavr.com`, `package.openupm.com`) and the Creator, OpenXR, WebXR and URP package versions into the manifest; Unity then downloads them. When the import finishes, run the menu item again — everything else is automatic: a Universal Render Pipeline asset is created and assigned, Linear colour space is set on empty projects, the WebXR WebGL templates are copied into the project and WebXRFullView2020 selected, TextMesh Pro essential resources are imported, XR Plug-in Management is initialized with the WebXR loader (WebGL) and OpenXR (Windows and Android) enabled, and the Empty Creator Scene sample is placed under `Assets/Samples`. The report lists anything that could not be done, with the exact menu path.
5. Sign in at **ORamaVR Creator > Panel** with your own ORamaVR account to activate the Creator licence — the only step that must stay manual, because it is account-bound. Open the Empty Creator Scene sample and export. See the [official installation guide](https://creator-docs.oramavr.com/en/latest/getting_started/installation_guide/) for account setup.

The ORamaVR registry serves packages without a registry token; the licence activation is what needs your account. The MAGES setup uses Unity OpenXR alongside Creator on Windows and Android. After setup, choose **VRiMS > OpenXR Profiles > Configure Quest**, **Configure Pico**, or **Configure Windows SteamVR** for the player you are preparing. Pico requires the PICO OpenXR SDK to be installed separately and enabled for the project. Quest and Pico share Unity's Android settings: conflicting enabled vendor features stop configuration and must be reviewed in Project Settings before switching targets. An existing competing XR loader is reported for review rather than replaced. Check the active loader, vendor build configuration and controller bindings on the target device. The separate standard OpenXR setup remains available for projects without Creator. WebXR uses its own WebGL loader; its MAGES bridge and runtime behavior still need project-specific validation.

## Exporting

Save the simulation scene and use **VRiMS > Export Open Scene as Paired WebXR Quest Pico and Windows ZIP** for a multi-platform delivery. An accepted VRiMS developer claims the request and uploads the ZIP under *Deliver the build*. Native-only packages cannot be delivered by themselves. The current upload limit is 5 GiB for the ZIP and for each native package inside it (10 GiB expanded). Browsers hold a WebXR build's whole data file in memory, so keep WebXR builds small and deliver heavy scenes as native DLC.

WebXR export disables Unity's IndexedDB data caching so protected build data is fetched through the live launch grant. The exporter restores your project's previous caching setting afterward.

The Windows exporter stops when the Unity build logs errors, and the WebXR exporter refuses when the WebGL template is not a WebXR template (a build without the template loads in a browser but has no XR glue). These checks do not prove a ZIP runnable — test in the target runtime.

Native DLC exports stop on captured error-level build messages or a missing, failed or mismatched latest Unity build report, and preserve an existing destination when the build fails. Version 0.2.8 could package an Android bundle even after error-level messages; inspect affected builds and re-export them. Unity 6000.3 has also emitted an internal `Build Finished, Result: Failure` line for a scene-bundle stage while its latest report says success. The SDK cannot reliably determine the meaning of that discrepancy from the report alone: review the complete Editor log and test the generated bundle in each target player before release.

On Windows, launch Unity with the full project path rather than an 8.3 alias such as `HPDRAG~1`. In a controlled test, the short alias caused TypeDB assembly-index errors; the same project exported its Android bundle when opened using the full path. The SDK blocks exports when an explicit `-projectPath` argument contains a short alias. This check cannot detect every way Unity may have been launched, so inspect paths and build logs if TypeDB errors occur.

## Meta Quest (Android)

Two further menu items target Meta Quest headsets:

- **VRiMS > Export Open Scene as Quest DLC (Android)** — builds the open scene into an Android asset bundle and packages it as `manifest.json` (platform `android-arm64`) plus `simulation.bundle`, checksum verified. Place this ZIP at the root of its matching WebXR delivery as `QuestSimulation.zip` (or use the paired exporter). A new delivery replaces the previous files and is peer reviewed again.
- **VRiMS > Build Open Scene as Quest APK (Preview)** — bakes the open scene directly into a sideloadable APK, with no player or DLC infrastructure, for on-headset testing. First switch Unity to Android, wait for reimport and activate Creator; then build. It configures XR Plug-in Management for Android (OpenXR loader, XR initialized on start, Quest/Oculus interaction profiles, Meta Quest feature), forces IL2CPP + ARM64, and restores player settings afterwards.

Quest notes: the first Android build switches the editor to Android and reimports all assets; the scripts switch the target back and report when to let the reimport finish. ORamaVR documents Android headsets among its supported targets, but this starter's verified status does not include any headset — run the APK on a device before relying on Quest results.

## Known limits

- The stock Empty Creator Scene can reference scripts from optional Creator modules you have not installed; the Unity Console lists them and Creator's red Panel items (TextMesh Pro, Avatar layer, Universal Render Pipeline) must be resolved before an export can succeed. The Windows exporter refuses such a build instead of handing you a broken ZIP.
- The Windows player must contain the compiled classes, matching assemblies and compatible MAGES runtime used by the scene. New scripts or incompatible package versions require a player update; installing these exporter tools alone does not make an arbitrary project compatible. The current player only reports results from compatible VRiMS exercise components.
- The WebXR exporter packages a WebGL build, but does not install the VRiMS-specific MAGES input bridge or configure a new scene automatically. The previously tested chest bridge resides in the original Unity project. Test exports end to end before release.

## Automated launches

If Unity is started by an automated Windows shell and Package Manager reports `The "path" argument must be of type string. Received undefined`, the shell omitted the standard `ALLUSERSPROFILE` variable. For that shell session only, set `$env:ALLUSERSPROFILE = $env:ProgramData` before launching Unity. A missing variable caused this error in the starter's clean-project test; this is not a general fix for all Package Manager errors. Setup reports the condition when it runs.

## Command-line use

The setup also runs headless, for CI or scripted project provisioning:

```
Unity.exe -batchmode -projectPath <project> -executeMethod VRiMS.Developer.Editor.DeveloperProjectSetup.SetupPackagesFromCommandLine -logFile packages.log   # pass 1: manifest
Unity.exe -batchmode -projectPath <project> -quit -logFile resolve.log                                                                                      # resolve packages
Unity.exe -batchmode -projectPath <project> -executeMethod VRiMS.Developer.Editor.DeveloperProjectSetup.SetupFromCommandLine -logFile config.log           # pass 2: configuration (exit 2 on [ERROR])
```

Combined Quest and WebXR delivery: export both from the same saved scene and unchanged dependencies with this starter, then place QuestSimulation.zip at the root of the WebXR ZIP. The uploader requires matching scene fingerprints for combined packages. Re-export both after any scene or dependency change. This detects accidental source mismatches; manifests are developer-supplied and platform-specific runtime differences still require review. Older combined packages without fingerprints must be re-exported. New native-only uploads are rejected. Existing releases do not establish parity and must be re-exported and reviewed to acquire it.

Use VRiMS > Export Open Scene as Paired WebXR Quest Pico and Windows ZIP to export all four targets from one saved scene and upload a single package. The export aborts if the tracked scene or dependency sources change during the two builds. Cross-platform shader, input and runtime differences still require review on both targets.

Windows/SteamVR and Quest packages included with WebXR must all declare the same scene fingerprint. SteamVR uses the Windows DLC. Pico deliveries can use `VRiMS > Export Open Scene as Paired WebXR and Pico ZIP` and must be uploaded with WebXR; Pico is a distinct `android-pico-arm64` platform. This is packaging infrastructure only: no general Pico player or recorder/replay adapter is provided yet, so these exports are not by themselves playable or replay-ready. Source fingerprints prevent accidental mismatches but cannot prove untrusted binaries or target-specific runtime behaviour match; review each target.

## Ghost replay in WebXR

Version 0.2.18 includes the Unity renderer, WebGL communication bridge, observer camera and template controls. The WebGL runtime loads only for a VRiMS replay launch with `?ghost=1`. It works independently of the Creator build define and needs no scene scripts, MAGES exercise, step list or final score. Normal launches do not request a recording. The player requests the sibling `ghost` endpoint using the current launch grant. The server controls which recording is accessible.

1. Install the package and run **VRiMS > Setup Developer Project** for your project type. Back up custom WebXR template changes before running setup. The exporter checks the selected template, renderer and WebGL plugin, then checks the built controls again. It checks the compiled bridge in gzip and uncompressed exports. For Brotli, verify it in the browser.
2. Use an active **VRiMS Replay Origin** object at the native tracking origin for precise alignment. Otherwise the renderer uses **Spawn**, the source camera's parent or world space, in that order. Verify alignment in each scene. Projects already supplying a custom receiver named **VRiMS ghost replay** should define `VRIMS_EXTERNAL_GHOST_REPLAY` for WebGL.
3. Re-export and test the paired build. Existing compiled builds do not acquire the renderer on package upgrade. A new release round can restrict access to earlier recordings.
4. Use a compatible capture player with motion sharing enabled. Open a motion-bearing attempt through the learner's replay page. Check pause, seek, speed, restart, visibility and observer controls. Desktop review uses a separate camera. Entering WebXR disables the observer.

The endpoint supplies `records`, `rateHz` and `motionB64` with optional `events`. Each little-endian 50-byte frame stores head and left/right poses at byte offsets 0, 16 and 32. Positions use signed shorts in 1/64 metre units, followed by four quaternion shorts. Zero quaternions hide untracked devices. The timeline ends at the last available sample, including for open or incomplete attempts. Named action events provide captions. Missing poses cannot be inferred from steps. Tool contacts, tissue changes and instrument motion require a scene-specific recorder and renderer.

For procedural scenes, the fingerprint also includes project C#, assembly definitions, Resources/StreamingAssets files, and the package manifest and lockfile, because generated models and dynamically loaded shaders may not be referenced by the scene asset. ORamaVR Creator rewrites `Assets/Resources/MAGES/config.bytes`, `MagesClientCredentials.asset` and `PathReferences.asset` while building, so these build outputs are left out of the fingerprint. Unity Performance Testing generates and cleans up `Assets/Resources/PerformanceTestRunInfo.json` and `Assets/Resources/PerformanceTestRunSettings.json` during player builds. SDK 0.2.13 excludes those exact paths. Same-named files elsewhere remain covered by the usual fingerprint rules. Starting in 0.2.14, the fingerprint normalizes CRLF line endings and wrapped module references in MAGES.Bundle YAML. Module GUIDs, file IDs, reference types and metadata remain part of the fingerprint. If an export still stops on a changed fingerprint, the error names the files that moved. This still does not establish target runtime equivalence, include all dynamically loaded content, or prove instrument replay. Integrate and test a compatible player, recorder, and WebXR replay adapter before release.

### XR Simulation staging conflicts

Before WebXR, paired exports and Quest APK previews, the SDK checks the two XR Simulation settings files that AR Foundation stages in Assets/XR/Temp. If the Resources and Temp copies match and Unity dependencies and ProjectSettings show no references to the temporary GUID, the SDK moves the temporary file and its .meta into VRiMS-XR-Backups under the project root. The Console reports the backup folder. The comparison permits line-ending differences and Unity's upgrade of an empty editor class label.

If settings differ or references are ambiguous, export stops before archiving either pair. Compare both files and their GUID references before resolving the conflict. Leave temporary files alone during a build. AR Foundation moves the active settings there while the player builds.
