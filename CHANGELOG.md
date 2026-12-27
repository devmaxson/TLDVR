# Changelog

## 0.9.2

- Added optional stick controls for the radial menu. Tap Y, choose with the left stick and confirm with the left Trigger. Hand selection is still the default.
- Added up to 15 cm of extra reach, menu stick sensitivity, tap to open and sprint and aim meters on your hands.
- Added page arrows and descriptions to VR Options.
- Improved the wrist connection on driving gloves and fleece mittens.
- Made branches and limbs easier to target by hand. You still need the right tool to break down a limb.
- Use an empty recycled can or cooking pot from your inventory to put it in a free hand.
- You can now remove the mod directly when an update is available. Updates reuse verified files. Uninstalling also removes older versions installed by setup.
- Added automatic local VR logs for bug reports. They keep the last minute of activity and save extra context around detected problems.
- Reduced repeated snow and breath messages in the game log.
- Improved menu clicks with Trigger and A. The pointer can recover if a previous click gets stuck.
- Added a Back button hint in VR Options. Controller hints use OpenXR button names when available.
- Adjusted the bare-hand grip when picking up a can of boiled water.
- Open a matchbox with Trigger. Hold the other Trigger to take one match and swipe along the strip. The flame follows the match head and the glow faces you.
- Adjusted the left bow grip. The optional aim meter now appears when drawing a bow or supporting a rifle with both hands.
- Moved item names closer to the interaction dot. Progress rings keep their centre dot when nearby dots are hidden.
- Hold Grip on a holster for two seconds to move it. Release to save.
- Fixed a missed grab when pulling matches quickly out of a chest pocket.
- Store and retrieve a bow over your left shoulder. The arrow counter follows the quiver when you switch hands.
- Moved the sprint meter to your right hand.
- Adjusted the stone grip on both hands. The stone stays in place as you aim.
- Use B or point at Cancel to stop drinking from the inventory.
- Restored physical cylinder controls for the revolver and its variants.
- Stowing a can of boiled water now collects the water before putting the can away.
- Push the open rim of a can or pot through snow and lift it upright. You can also dip the entire rim below the surface and lift the container upright. Sliding the base along the ground leaves it empty.
- You can scoop and pour repeatedly. Snow and water have separate pouring effects. A brief tilt or a reach over your shoulder keeps the contents inside.
- Kept the second item at the same viewing distance when inspecting a cattail harvest.
- Made backpack stowing more forgiving when your hand moves after the vibration.
- Made low items easier to reach when bending down or using seated crouch.
- Keep a gripped torch in hand when opening the fire menu. Bring the fire controls into view when looking down.
- Use the correct entrance at the Washed Out Trailers in Bleak Inlet.
- Setup now checks for disabled MelonLoader and a missing OpenXR manifest.
- Hold A with both hands empty to pause if your headset uses the Menu button. Reduced accidental pause toggles after tracking interruptions.
- Raise your empty hand to aim a stone with either hand and throw at the original game speed. Both hands ease into the aiming pose. Pulling your arm back while aiming no longer puts the stone away. Free throws still follow your swing and handle repeated tracking samples better.
- Moved the search progress ring forward to keep it visible on locker doors.
- Use each vehicle’s seat height and keep your head movement relative to the seat.
- Dragging a slider with the VR pointer now plays one click per press.
- You can hide the interaction dot on the second page of VR Options.
- Set a custom thumbstick dead zone in VR Options or keep the original settings.
- Hand smoothing starts at 50% for new players. Set it to 0% for direct tracking.

### Known issues in 0.9.2

- Opening the journal from the map or recipe book can still freeze the image while audio and input continue. I’ve seen this with Virtual Desktop. I’m still looking into the cause.
- A menu click can occasionally be missed. There have also been reports of frame drops during gameplay.
- Taking the first match can cause a hitch. The strike guide on paper matches can snap or slip.
- The stone grip can look off in some poses. Lighting a torch at a fire can turn your view and may require **Trigger**.

## 0.9.1

- Fixed a black screen that could hide the death menu after falling through thin ice.
- Made local clothing generation consistent across CPUs.
- Added an official Blender mirror for blocked downloads.
- Added more detail to setup errors.

## 0.9.0

- Initial release of TLDVR.
- PC VR support with motion-controlled hands, body presence, physical item interactions and VR menus.
- Windows installer with automatic setup, repair and uninstall.
