# Corner launcher (unreleased)

In **Settings**, enable **Corner launcher** to keep a small Aquarium icon above the taskbar while Aquarium is running. It is off by default. Clicking the icon restores the existing Aquarium window, including when minimized. Closing Aquarium closes its launcher. This does not enable startup with Windows or launch companion apps.

The icon is 40 logical pixels and scales with Windows DPI. Aquarium, FishBowl, FishNet and FishTank use separate vertical slots. Preferences are saved separately as `corner-launcher.json` in Aquarium's local profile using the versioned, atomic settings store. Unknown properties survive saves; corrupt, conflicting or unsupported preferences are preserved. Appearance, installed apps and app records are not reset.

The Aquarium and FishNet launchers use each program's own icon. FishBowl additionally supports local character PNG/GIF imports and an explicitly selected Dragon Quest Monsters slime download. Each app's launcher works independently. This Windows implementation does not establish Linux or Shoal desktop support.

Build validation is separate from native acceptance. Check enable/disable, minimize/restore, keyboard/screen-reader access, closing, DPI changes and monitor removal on the target desktop before release.
