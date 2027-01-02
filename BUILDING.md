# Building TLDVR

## Requirements

- Windows x64, The Long Dark Steam 2.61 (191146 S), WINTERMUTE including Episode 5, and TALES FROM THE FAR TERRITORY.
- MelonLoader 0.7.3 x64 initialized once in that game installation, providing local IL2CPP reference assemblies.
- A .NET SDK able to build a .NET 6 library with the matching reference assemblies. The release build uses deterministic compilation without PDBs.
- A licensed compatible Unity editor for the minimal shader and runtime projects under `assets/`.

The source directory excludes game binaries, Unity game assets, player saves and locally generated IL2CPP reference assemblies.

## Mod code

Open `assets/WindowLight` with Unity 2022.3.62f3, the editor used for the shader bundle. Run the provided `RoomLightBuild.Build` editor build entry for Windows x64, then set `TLDVRWindowLightBundle` to the resulting local `Light/cabinlight` file.

```powershell
dotnet build src/TLDVR.Core/TLDVR.Core.csproj -c Release -p:TLDVRGameDir="<your-game-folder>" -p:TLDVRWindowLightBundle="<local-shader-bundle>"
dotnet build src/TLDVR.Diagnostics/TLDVR.Diagnostics.csproj -c Release -p:TLDVRGameDir="<your-game-folder>"
```

The command index is populated from the game's native index on the first qualifying start and cached locally. An incomplete index falls back to the native scan.

Open `assets/Runtime` in a compatible Unity 6000 editor and run `TLDVR.Runtime.Editor.BuildRuntime.BuildWindowsRuntime`, using the pinned packages in its manifest. The player setup integrates the six resulting managed runtime components and the subsystem descriptor with the mod. For the native OpenXR libraries, setup retrieves the exact official Unity package separately.

## Local resources

`assets/local-generation/generate_assets.py` reconstructs 1,027 version-matched resources from the compatible, legitimately installed game and TLDVR's authored material, fit, mesh and selection recipes. It verifies all 189 texture pixel identities and 838 mesh/metadata byte identities, then writes a deterministic, locally generated archive. No generated game resource archive belongs in Git or a release attachment.

The installer prepares the exact Python 3.10.11 environment, the pinned wheels including UnityPy, NumPy, SciPy, Pillow and OpenCV, and Blender 5.1.1. See `installer/dependency-downloads.json` for the official archives and their SHA-256 identities. To run the generator manually from a matching isolated Python environment:

```powershell
python assets/local-generation/generate_assets.py --game "<your-game-folder>" --blender "<blender.exe>" --work "<new-empty-folder>" --out "<local-assets.zip>"
```

The verified 0.9.2 archive has SHA-256 `ef754178924c585663e16efe1747266aa2c9031ea3dc83639fd1af042cdf8a9a`. The archive contains only locally generated outputs for use on the player's machine.

## Setup

The installer and MelonLoader use version `0.9.5`. The Windows file version is `0.9.5.0`.

The verified 0.9.2 payload ZIP has SHA-256 `aa32af4250fe0ec8a442d0d87918b39659dc98347839b037ab533f4c5ebcf6a8`. The 0.9.5 setup reuses its unchanged SessionLog executable after checking both source files and the executable. Extract the embedded ZIP from the public 0.9.2 setup for a matching build.

Prepare the player payload from the local builds, then build the single setup executable. Keep the supplied build history so setup can recognise previous installations, including 0.9.4 and both withdrawn hotfixes.

```powershell
python installer/prepare_payload.py --core "<TLDVR.Core.dll>" --diagnostics "<TLDVR.Diagnostics.dll>" --runtime-data "<TLDVRRuntime_Data>" --version 0.9.5 --prior-payload "<verified-0.9.2-payload.zip>" --out "<player-payload.zip>"
python installer/build_setup.py --payload "<player-payload.zip>" --loader-archive "<official-MelonLoader.x64.zip>" --asset-hash ef754178924c585663e16efe1747266aa2c9031ea3dc83639fd1af042cdf8a9a --game-hash 508ceb989830e4d4dc38ece5c1167e18a0d6b600ce13af20d246f70802fcf0a5 --version 0.9.5 --history installer/verified-previous-builds.json --out "<output-directory>"
```

The installer embeds the mod binaries and authoring recipes. MelonLoader and the native OpenXR libraries are fetched from official upstream releases. Setup checks the game build, downloads, recipes and locally produced assets before modifying the game. Install and uninstall use an installation receipt and restore original files. The first Steam launch initializes MelonLoader.
