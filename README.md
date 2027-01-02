# TLDVR: Unofficial VR Mod for The Long Dark

The Long Dark, now in VR!

TLDVR is a free, unofficial PC VR mod for The Long Dark (Survival Mode) by **devmaxson**, with motion-controlled hands, physical item interactions, full-body presence and VR menus.

**[Join my Discord](https://discord.gg/KzWw8BFdrS)** for updates on TLDVR and my other VR mods.

## Download

[Download TLDVR](https://github.com/devmaxson/TLDVR/releases) · [Controls](#controls) · [Bugs and feedback](#bugs-and-feedback)

## Installation

1. Close the game and download the latest setup `.exe` under **Assets** on the [Releases page](https://github.com/devmaxson/TLDVR/releases).
2. Run the setup and select your game folder. To find it, right-click **The Long Dark** in your Steam Library and choose **Manage → Browse local files**. If you already have TLDVR installed, choose **Update**.
3. Connect your headset and launch The Long Dark through Steam.
4. In **Survival → VR Options**, choose **Standing** or **Seated**. Look straight ahead in your usual playing position, select **Calibrate height**, then **Apply**.

On first install, setup downloads about 590 MB of tools, including portable Blender and Python. It uses them to build the VR body and clothing from your game files. You don’t need to install either tool yourself.

### Troubleshooting

**Game starts in flatscreen?** Connect your headset before launching the game. If you use SteamVR, check that it is running and set as your OpenXR runtime. Remove `--no-mods` from Steam launch options if present. Run setup again, check the game folder and choose **Repair**. If it still starts flat, see [Bugs and feedback](#bugs-and-feedback).

**Grey screen with sound?** Check whether the game is visible on your monitor. Include that detail, your OpenXR runtime and the log from that launch in [your report](#bugs-and-feedback).

**Having trouble picking things up from the floor?** While seated, click the right stick to crouch, then lower your hand and grip the item. If the floor feels too low while standing, check your VR floor level and calibrate again. You can also add up to 15 cm of **Interaction reach** in **VR Options**.

**Windows blocked access to a folder?** Open **Windows Security → Protection history**. If the alert says **Controlled folder access** and shows the TLDVR setup you downloaded here trying to write to your game folder, you can choose **Allow on device** for that setup and run it again. If a different app was blocked, include a screenshot of the alert in your report.

**Can’t write to the game folder?** If The Long Dark is under `Program Files` or `Program Files (x86)`, try moving it to a Steam library outside those folders. In **Steam → Settings → Storage**, add the library, select The Long Dark and click **Move**. Then run setup again and select the new game folder. If setup works, you can leave the game where it is. [Steam’s guide](https://help.steampowered.com/en/faqs/view/4BD4-4528-6B2E-8327)

<details>
<summary>Blender download failed with HTTP 403?</summary>

1. Close setup and download the [Blender 5.1.1 Windows ZIP](https://mirror.blender.org/release/Blender5.1/blender-5.1.1-windows-x64.zip) from Blender’s official mirror.
2. Press **Windows + R**, paste `%LOCALAPPDATA%\TLDVR\Installations` and press **Enter**. Open the most recently modified folder, then the `Generation-` folder matching your setup version and its `downloads` folder.
3. Copy `blender-5.1.1-windows-x64.zip` there as it is and run setup again. Setup checks the ZIP before using it.

</details>

### Updating or removing TLDVR

Run the latest setup and choose **Update** or **Repair**. Updates can reuse verified VR models.

For a clean install, choose **Remove mod** even if an update is available. Tick **Remove personal VR settings** and confirm with **Remove mod**. Your game saves stay intact. Reopen setup and choose **Install**.

## Requirements

- The Long Dark on Steam for Windows, version 2.61.
- WINTERMUTE and TALES FROM THE FAR TERRITORY installed and up to date.
- An OpenXR-compatible PC VR headset.
- Internet access for the initial installation.

## Controls

The controls below use Quest button names. Your OpenXR bindings may be different. Check the button shown next to **Back** in **VR Options**.

- **Valve Index** - Use left **A** for **X** and left **B** for **Y**. No change on the right.
- **HP Reverb G2** - Same as Quest. **X/Y** on the left, **A/B** on the right.

| Action | Controls |
| --- | --- |
| Move / turn | Left stick to walk, right stick to turn. Hold the left stick in to sprint, or click it once if you have toggle sprint enabled. Click the right stick to crouch or stand up. |
| Inventory | Press **X** with your left hand free. If only your right hand is free, press **A** instead. Use **Left Grip** and **Right Grip** to switch tabs. |
| Radial menu | With your left hand free, hold **Y**, move your hand towards an option and release **Y** to select it. |
| Pick up / put away | Reach for an item and hold **Grip**. Move it just behind your shoulder. Release **Grip** when you feel the vibration to put it in your backpack. |
| Search a container | Bring your hand to it and hold **Trigger** until the circle fills. |
| Recalibrate | Empty both hands, stand or sit upright and look straight ahead. Hold **X + Y** on the left controller for just over a second (**A + B** on Valve Index). |
| Menus / map | Move the left stick to navigate. Point with your right hand and hold **Trigger** or **A** to drag a slider. Move the right stick up or down to scroll or zoom. |
| Save VR settings | Point at **Apply** and press **Trigger** or **A**. Press **B** or point at **Back** and press **Trigger** to leave without saving. |

**Learning the controls**

When you start a new Survival game, look at **Start tutorial** or **Skip tutorial**, or point the right stick towards your choice. Keep it selected for three seconds or press **A** on the right controller to confirm straight away.

Move the left stick to walk and the right stick to turn. Then open the radial menu and choose an option. The tutorial uses your **Radial menu controls** setting. It won't use an item.

- **Hand** - Hold the button shown, move your left hand towards an option and release the button
- **Stick** - Tap the button shown, point the left stick at an option and press the left trigger

Every new Survival tutorial includes pulling your backpack over your left shoulder. Depending on your starting gear, you can practise drawing and returning a shoulder weapon or a flashlight and moving a holster. Practice leaves your inventory and holster positions unchanged.

Complete each action to continue. To leave early, hold both triggers for a second and a half. Practice ends automatically after two minutes.

Once the world fades in, look at a nearby loose item to see how to pick it up. The hint disappears after your first pickup or two minutes of play.

**Distance grab and backpack**

Turn on **Distance grab** in **VR Options**. Point your free hand at a loose item and hold **Grip** when the ring appears. You can still pick things up directly. Use **Trigger** for containers.

Your backpack is a physical view of your inventory in both new and existing saves. Reach over your left shoulder with your left hand and hold **Grip** to pull it in front of you. A weapon previously on that shoulder stays in your inventory. Use the side slots on the backpack for long weapons and hatchets.

The weight display uses the game's current carry limit, including the **Technical Backpack** and any bonuses from worn gear. The pack adds pages as needed. Its slot count tells you how many entries are on those pages.

Use your free hand to take an item or release it in a slot. Grip the arrows at the bottom to turn pages. To browse by category, open the regular inventory. Let go of the pack to put it back.

**Bandages and wildlife**

Hold a bandage, leave your other hand empty and wrap the roll around your opposite forearm three times. If the game asks, choose which injury to treat.

Hold **Grip** on a stunned rabbit or ptarmigan. Release your grip to let it go. To keep it, hold its head and body with separate hands and twist.

**Food and drinks**

Hold **Grip** and bring the item to your mouth. Keep it there until you're done or move it away to stop.

**Gathering sticks**

Swing a hatchet or improvised hatchet at a branch that yields sticks. The game still decides which tools you can use and how much time the work takes.

**Wood matches and paper matches**

1. Keep holding the box with **Grip**. Press **Trigger** on that hand to open it.
2. Reach into the open box with your free hand. Hold **Trigger** to take one match. Release it before striking to put the match back.
3. Keep holding **Trigger**. Touch the match head to the strip and swipe along it in one quick motion. Either long side works on the wooden box.

Selecting **Use** in your inventory puts the closed wooden box in your hand. Press **Trigger** to open it.

**Bow**

Hold the bow with **Grip**. Reach over your shoulder with your free hand and hold **Trigger** to take an arrow. Keep holding **Trigger** as you bring the arrow to the string and draw the bow. Release **Trigger** to shoot.

**Rifle, revolver and flare gun**

Keep holding **Grip**. To aim, hold **X** if the gun is in your left hand or **A** if it's in your right. Press **Trigger** to fire.

**Rifle**

Hold **Grip** at the front of the rifle with your free hand to steady it. To work the bolt, let go of the front, hold **Grip** or **Trigger** on the bolt, pull it all the way back, push it forward and let go.

**Revolver**

Hold **B** on your right controller or **Y** on your left, using the hand holding the revolver. Move that hand about 8 cm to the gun’s left to swing the cylinder open. Release the button and point the barrel up for a quarter of a second to eject the empty casings.

With your free hand, hold **Trigger** at your ammo pouch to take a round. Guide it into an empty chamber from behind, then let go of **Trigger**. To close the cylinder, hold the same button and move the gun back to the right.

**Flare gun**

Hold **Trigger** on the barrel with your free hand and tilt it open. Let go, take a flare round from your pouch and put it in. Grab the barrel with **Trigger** again to close it.

**Pause and menus**

Press **Menu** on the left controller. If you don't have a **Menu** button or it opens the Steam Link dashboard, keep both hands empty and hold **A** on the right controller for about a second. Release it before choosing anything. Point with the right hand and press **Trigger** or **A** to select. Press **B** to go back. When you see **Cancel** while eating or drinking, press **B** or point at **Cancel** and press **Trigger**. Choose **Quit** in the pause menu to return to the main menu.

**Throwing stones**

Hold **Grip** and release as you swing forward. For a faster aimed throw, raise your empty hand in front of you and line it up with your target. Both hands ease into the aiming pose. You can draw your throwing hand back past your shoulder while aiming. Lower your empty hand to go back to a normal throw. This works with either hand.

**Fire and water**

Keep holding **Grip** on a lit torch when you open the fire menu. Pick **Water** to melt snow. Once the water has boiled, pick up the can and put it in your backpack to collect both the water and the can.

Select **Use** on an empty recycled can or cooking pot to hold it in a free hand. **Drop** places it at your feet as usual.

To scoop snow, tilt the container onto its side. Push the open rim through the snow and lift it upright. You can also dip the whole rim under the snow and lift it back up with the opening facing up. Place it on a lit cooking slot to start melting. To pour out snow or water, hold the container upright briefly, then turn it upside down for about half a second. You can do this at your side, too. Reaching over your shoulder cancels the pour.

**VR Options**

You can hide the interaction dot or change how far the stick moves before it responds. Progress rings still show a dot in the centre. New profiles start with **50%** hand smoothing. Raise it for steadier hands or set it to **0%** if you want your hands to respond right away. Choose **Apply** to save.

Hand selection is the default for the radial menu.

| Option | What it does |
| --- | --- |
| Radial menu controls | With **Stick** selected, tap **Y** to open the wheel. Point the left stick at an option and squeeze the **left Trigger** to select it. Tap **Y** again to close. |
| Menu stick sensitivity | Navigate menus with less thumbstick movement. Walking and turning stay the same. |
| Interaction reach | Add 2, 4, 7, 10 or 15 cm when reaching for nearby items and containers. You still need to bend down or crouch for low items. |
| Tap to open | Tap **Trigger** to search a container. Keep your hand nearby. Pull it away or tap again to stop. Keep holding **Grip** to carry an item. |
| Sprint and aim meters | Show sprint stamina on your right hand. When you draw a bow or steady a rifle with both hands, a second meter shows aiming stamina. It estimates the remaining time when the game isn’t tracking it. Revolvers have no aim meter. |

**Adjusting holsters**

Hold **Grip** on a holstered item and pull it out straight away. Release **Grip** over the matching slot to put it back. At the start of a new Survival game, your holsters fill once from the gear you already have. The right shoulder takes a rifle first, then a bow or hatchet. Your left shoulder is reserved for the backpack.

Your revolver goes on your right hip, your flare gun on your left hip, your knife on your left forearm and your flashlight on the left side of your chest. If you have more than one rifle or revolver, the one with the most rounds loaded takes priority.

To adjust a holster, empty both hands and hold **Grip** still on the holster for two seconds. Once you feel the vibration, move or rotate it and release **Grip** to save.

## Known issues

- Some new hand interactions still need headset testing, especially with thick gloves.
- Opening the journal can sometimes freeze the image in your headset while the game keeps running. I would avoid the journal for now. If it happens to you, please let me know which OpenXR runtime you're using.
- The first match can cause a brief hitch. With paper matches, the strike guide can pull your hand off course.
- Lighting a torch at a fire can turn your view. You may need to press **Trigger** to light it.

## Bugs and feedback

If you find a bug, please post it on [my Discord](https://discord.gg/KzWw8BFdrS) in `#help-and-bugs` if you can. It's easier for me to keep track of everything there. For ideas and feedback, use `#ideas-and-feedback`.

You can still use [GitHub Issues](https://github.com/devmaxson/TLDVR/issues) or the [feedback form](https://forms.gle/FPMnAEhFVU151SUn8). One report is enough. If someone already reported the same issue on Discord or GitHub, just add your info there.

### What to attach

**Setup failed?** Paste the error message or attach a screenshot of the error. You don't need a game log.

**Something went wrong in VR?** Which headset are you using and how are you connected to your PC? Please include your TLDVR and game versions and any other mods you use. Tell me what you did right before it happened, if you can reproduce it and whether you saw the same thing on your monitor and in your headset. A short video helps if it's something I need to see in VR.

Since 0.9.2, please use the TLDVR log even if the feedback form asks for `MelonLoader/Latest.log`. One log is enough.

1. Close the game after the problem and leave it closed.
2. In your Steam Library, right-click **The Long Dark** and choose **Manage → Browse local files**.
3. Open **UserData → TLDVR → Logs** and attach **TLDVR-Latest.log**. If you've restarted the game once since the problem, use **TLDVR-Previous.log** instead.

TLDVR automatically keeps the last minute of VR activity and saves extra context when it detects a problem. No key press is needed. The report stays on your PC. It contains no screenshots and is never uploaded automatically.

**Game crashed before TLDVR started, or no report for that session?** In the game folder, open **MelonLoader** and use **Latest.log** from that session. If that's missing too, press **Windows + R**, paste `%USERPROFILE%\AppData\LocalLow\Hinterland\TheLongDark` and press **Enter**. Look for **Player.log** there.

Please remove any personal info from logs and screenshots before sharing them publicly. If you can't find a log, you can still report the bug.

Have fun and stay warm!

## AI Usage

This mod was made with the help of AI, but designed and tested by me. I still have worked on this mod for months, every decision and every change was made by me. AI took care of the implementation.
I know that AI usage is often associated with something negative, but please, do not underestimate the amount of work and time that went into this mod just because of vibecoding. There are no magic buttons. :)

## Source code

See [BUILDING.md](BUILDING.md) to build the mod. TLDVR is licensed under the [Mozilla Public License 2.0](LICENSE). See [third-party notices](THIRD_PARTY_NOTICES.md) for included dependencies.

TLDVR is an independent fan project and is free of charge. The Long Dark and its game content belong to their respective rights holders.
