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

**Game starts in flatscreen?** Connect your headset before launching the game. If you use SteamVR, check that it is running and set as your OpenXR runtime. Remove `--no-mods` from Steam launch options if present. Run setup again, check the game folder and choose **Repair**. If it still starts flat, see **Bugs and feedback** below.

**Having trouble picking things up from the floor?** While seated, click the right stick to crouch, then lower your hand and grip the item. If the floor feels too low while standing, check your VR floor level and calibrate again.

**Windows blocked access to a folder?** Open **Windows Security → Protection history**. If the alert says **Controlled folder access** and shows the TLDVR setup you downloaded here trying to write to your game folder, you can choose **Allow on device** for that setup and run it again. If a different app was blocked, include a screenshot of the alert in your report.

**Can’t write to the game folder?** If The Long Dark is under `Program Files` or `Program Files (x86)`, try moving it to a Steam library outside those folders. In **Steam → Settings → Storage**, add the library, select The Long Dark and click **Move**. Then run setup again and select the new game folder. If setup works, you can leave the game where it is. [Steam’s guide](https://help.steampowered.com/en/faqs/view/4BD4-4528-6B2E-8327)

<details>
<summary>Blender download failed with HTTP 403?</summary>

1. Close setup and download the [Blender 5.1.1 Windows ZIP](https://mirror.blender.org/release/Blender5.1/blender-5.1.1-windows-x64.zip) from Blender’s official mirror.
2. Press **Windows + R**, paste `%LOCALAPPDATA%\TLDVR\Installations` and press **Enter**. Open the most recently modified folder, then the `Generation-` folder matching your setup version and its `downloads` folder.
3. Copy `blender-5.1.1-windows-x64.zip` there as it is and run setup again. Setup checks the ZIP before using it.

</details>

Run the latest setup and choose **Update** or **Repair**. Updates can reuse verified VR models.

For a clean install, choose **Remove mod** even if an update is available. Tick **Remove personal VR settings** and confirm with **Remove mod**. Your game saves stay intact. Reopen setup and choose **Install**.

## Requirements

- The Long Dark on Steam for Windows, version 2.61.
- WINTERMUTE and TALES FROM THE FAR TERRITORY installed and up to date.
- An OpenXR-compatible PC VR headset.
- Internet access for the initial installation.

## Controls

The controls below use Quest button names. VR Options shows the button reported by OpenXR when available. Start with empty hands.

| Action | Controls |
| --- | --- |
| Move / turn | Left stick to walk, right stick to turn. Click the left stick to sprint and the right stick to crouch. |
| Inventory | Press **X**. Use **Left Grip** and **Right Grip** to switch tabs. |
| Radial menu | Hold **Y**, move your left hand towards an option, then release **Y** to select it. |
| Pick up / put away | Reach for an item and hold **Grip**. Move it just behind your shoulder and release **Grip** to put it in your backpack. |
| Search a container | Bring your hand to it and hold **Trigger** until the circle fills. |
| Recalibrate | Stand or sit upright, look straight ahead and hold **X + Y** together for about a second. |
| Save VR settings | Point at **Apply** and press **Trigger** or **A**. Press **B** or point at **Back** and press **Trigger** to leave without saving. |

**Wood matches and paper matches**

1. Keep holding the box with **Grip**. Press **Trigger** on that hand to open it.
2. Reach into the open box with your free hand. Hold **Trigger** to take one match. Release it before striking to put the match back.
3. Keep holding **Trigger**. Touch the match head to the strip and swipe along it in one quick motion. Either long side works on the wooden box.

Selecting **Use** in your inventory puts the closed wooden box in your hand. Press **Trigger** to open it.

**Revolver**

Hold **B** on your right controller or **Y** on your left, using the hand holding the revolver. Move that hand about 8 cm to the gun’s left to swing the cylinder open. Release the button. With your free hand, hold **Trigger** at your ammo pouch to take a round. Guide it into an empty chamber from behind, then let go of **Trigger**. To close the cylinder, hold the same button and move the gun back to the right.

**Pause and menus**

Press **Menu** on the left controller. If Steam Link opens its dashboard, keep both hands empty and hold **A** on the right controller for about a second. Release it before choosing anything. Point with the right hand and press **Trigger** or **A** to select. Press **B** to go back. When you see **Cancel** while eating or drinking, press **B** or point at **Cancel** and press **Trigger**. Choose **Quit** in the pause menu to return to the main menu.

**Throwing stones**

Hold **Grip** and release as you swing forward. For a faster aimed throw, raise your empty hand in front of you and line it up with your target. Both hands ease into the aiming pose. You can draw your throwing hand back past your shoulder while aiming. Lower your empty hand to go back to a normal throw. This works with either hand.

**Fire and water**

Keep holding **Grip** on a lit torch when you open the fire menu. Pick **Water** to melt snow. Once the water has boiled, pick up the can and put it in your backpack to collect both the water and the can.

Select **Use** on an empty recycled can or cooking pot to hold it in a free hand. **Drop** places it at your feet as usual.

To scoop snow, tilt the container onto its side. Push the open rim through the snow and lift it upright. You can also dip the whole rim under the snow and lift it back up with the opening facing up. Place it on a lit cooking slot to start melting. To pour out snow or water, hold the container upright briefly, then turn it upside down for about half a second. You can do this at your side, too. Reaching over your shoulder cancels the pour.

**VR Options**

Use the arrows at the top to switch pages. You can hide the interaction dot or change how far the stick moves before it responds. Progress rings still show a dot in the centre. New profiles start with **50%** hand smoothing. Lower it for a faster response, or raise it for steadier hands. Choose **Apply** to save.

These controls are on the second page. Hand selection is the default for the radial menu.

| Option | What it does |
| --- | --- |
| Radial menu controls | With **Stick** selected, tap **Y** to open the wheel. Point the left stick at an option and squeeze the **left Trigger** to select it. Tap **Y** again to close. |
| Menu stick sensitivity | Navigate menus with less thumbstick movement. Walking and turning stay the same. |
| Interaction reach | Add 2, 4, 7, 10 or 15 cm when reaching for nearby items and containers. You still need to bend down or crouch for low items. |
| Tap to open | Tap **Trigger** to search a container. Keep your hand nearby. Pull it away or tap again to stop. Keep holding **Grip** to carry an item. |
| Sprint and aim meters | Show sprint stamina on your right hand. When you draw a bow or steady a rifle with both hands, a second meter shows aiming stamina. It estimates the remaining time when the game isn’t tracking it. Revolvers have no aim meter. |

**Adjusting holsters**

With both hands empty, hold **Grip** still on a holster for two seconds. After the pulse, move it and release **Grip** to save. To draw an item, pull it out straight away. You can store your bow over your left shoulder.

## Known issues

- Opening the journal from the map or recipe book can freeze the VR image while the game keeps running. This has happened with Virtual Desktop. If you run into it, please include your OpenXR runtime in your report.
- The first match can cause a brief hitch. With paper matches, the strike guide can pull your hand off course.
- Lighting a torch at a fire can turn your view. You may need to press **Trigger** to light it.

## Bugs and feedback

If you run into any bugs or have feedback, use [GitHub Issues](https://github.com/devmaxson/TLDVR/issues) or the [feedback form](https://forms.gle/FPMnAEhFVU151SUn8).

### What to attach

**Setup failed?** Paste the error message or attach a screenshot of the error. You don't need a game log.

**Something went wrong in VR?** Tell me what you were doing and whether the headset and monitor showed the same thing. One log is enough.

1. Close the game after the problem and leave it closed.
2. In your Steam Library, right-click **The Long Dark** and choose **Manage → Browse local files**.
3. Open **UserData → TLDVR → Logs** and attach **TLDVR-Latest.log**. If you've restarted the game once since the problem, use **TLDVR-Previous.log** instead.

TLDVR automatically keeps the last minute of VR activity and saves extra context when it detects a problem. No key press is needed. The report stays on your PC. It contains no screenshots and is never uploaded automatically.

**Game crashed before TLDVR started, or no report for that session?** In the game folder, open **MelonLoader** and use **Latest.log** from that session. If that's missing too, press **Windows + R**, paste `%USERPROFILE%\AppData\LocalLow\Hinterland\TheLongDark` and press **Enter**. Look for **Player.log** there.

Check files for personal details before sharing them. If you can't find a log, you can still report the bug.

Have fun and stay warm!

## AI Usage

This mod was made with the help of AI, but designed and tested by me. I still have worked on this mod for months, every decision and every change was made by me. AI took care of the implementation.
I know that AI usage is often associated with something negative, but please, do not underestimate the amount of work and time that went into this mod just because of vibecoding. There are no magic buttons. :)

## Source code

See [BUILDING.md](BUILDING.md) to build the mod. TLDVR is licensed under the [Mozilla Public License 2.0](LICENSE). See [third-party notices](THIRD_PARTY_NOTICES.md) for included dependencies.

TLDVR is an independent fan project and is free of charge. The Long Dark and its game content belong to their respective rights holders.
