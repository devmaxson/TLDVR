# TLDVR: Unofficial VR Mod for The Long Dark

The Long Dark, now in VR!

TLDVR is a free, unofficial PC VR mod for The Long Dark (Survival Mode) by **devmaxson**, with motion-controlled hands, physical item interactions, full-body presence and VR menus.

## Download

[Download TLDVR](https://github.com/devmaxson/TLDVR/releases)

## Installation

1. Download the latest setup `.exe` from the [Releases page](https://github.com/devmaxson/TLDVR/releases).
2. Run the setup and select your game folder.
3. Connect your headset and launch The Long Dark through Steam.
4. In **Survival → VR Options**, choose **Standing** or **Seated**. Look straight ahead in your usual playing position, select **Calibrate height**, then **Apply**.

On first install, setup downloads about 590 MB of tools, including portable Blender and Python. It uses them to build the VR body and clothing from your game files. You don’t need to install either tool yourself.

### Troubleshooting

**Having trouble picking things up from the floor?** While seated, click the right stick to crouch, then lower your hand and grip the item. If the floor feels too low while standing, check your VR floor level and calibrate again.

**Windows blocked access to a folder?** Open **Windows Security → Protection history**. If the alert says **Controlled folder access** and shows the TLDVR setup you downloaded here trying to write to your game folder, you can choose **Allow on device** for that setup and run it again. If a different app was blocked, include a screenshot of the alert in your report.

**Can’t write to the game folder?** If The Long Dark is under `Program Files` or `Program Files (x86)`, try moving it to a Steam library outside those folders, such as `C:\Games\SteamLibrary`. In **Steam → Settings → Storage**, add the library, select The Long Dark and click **Move**. Then run setup again and select the new game folder. If setup works, you can leave the game where it is. [Steam’s guide](https://help.steampowered.com/en/faqs/view/4BD4-4528-6B2E-8327)

<details>
<summary>Blender download failed with HTTP 403?</summary>

1. Close setup and download the [Blender 5.1.1 Windows ZIP](https://mirror.blender.org/release/Blender5.1/blender-5.1.1-windows-x64.zip) from Blender’s official mirror.
2. Press **Windows + R**, paste `%LOCALAPPDATA%\TLDVR\Installations` and press **Enter**. Open the most recently modified folder, then the `Generation-` folder matching your setup version and its `downloads` folder.
3. Copy `blender-5.1.1-windows-x64.zip` there as it is and run setup again. Setup checks the ZIP before using it.

</details>

You can repair or uninstall the mod through the same setup. When uninstalling, you can also remove your local VR settings.

## Requirements

- The Long Dark on Steam for Windows, version 2.61.
- WINTERMUTE and TALES FROM THE FAR TERRITORY installed and up to date.
- An OpenXR-compatible PC VR headset.
- Internet access for the initial installation.

## Bugs and feedback

If you run into any bugs or have feedback, use [GitHub Issues](https://github.com/devmaxson/TLDVR/issues) or the [feedback form](https://forms.gle/FPMnAEhFVU151SUn8).

### What to attach

**One attachment is enough.** Pick the line that matches your problem.

- **The game crashed or VR isn't working:** Attach `Latest.log` from that game session.
- **`Latest.log` is missing or from an older session:** Attach `Player.log` instead.
- **The setup failed:** Send a screenshot of the error or paste the error message into your report.

You can still report a bug if you can't find a log.

### Find your game log

1. Close the game and leave it closed so the log does not get replaced.
2. In your Steam Library, right-click **The Long Dark** and choose **Manage → Browse local files**.
3. Open the **MelonLoader** folder and attach **Latest.log** to your report.

**Can't find `Latest.log` for that session?** Press **Windows + R**, paste `%USERPROFILE%\AppData\LocalLow\Hinterland\TheLongDark`, and press **Enter**. Attach **Player.log** from that folder if it is there.

Extra VR diagnostics in `UserData\TLDVR\runs` are only needed if asked for.

Check logs for personal paths or usernames before posting them publicly.

Have fun and stay warm!

## AI Usage

This mod was made with the help of AI, but designed and tested by me. I still have worked on this mod for months, every decision and every change was made by me. AI took care of the implementation.
I know that AI usage is often associated with something negative, but please, do not underestimate the amount of work and time that went into this mod just because of vibecoding. There are no magic buttons. :)

## Source code

See [BUILDING.md](BUILDING.md) to build the mod. TLDVR is licensed under the [Mozilla Public License 2.0](LICENSE). See [third-party notices](THIRD_PARTY_NOTICES.md) for included dependencies.

TLDVR is an independent fan project and is free of charge. The Long Dark and its game content belong to their respective rights holders.
