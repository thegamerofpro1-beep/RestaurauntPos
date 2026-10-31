# Setup blocked by an open application or old uninstaller

Use the 14.1.5.18 combined installer for this issue. It retains the 14.1.5.16 billing-button GDI+ fixes.

## On the customer PC

1. Cancel the failed setup and close its windows. Finish/save pending work in the POS and exit normally.
2. Press **Ctrl+Shift+Esc**, open **Details**, and look for **RestaurantPOS14.exe**. The front office, back office or customer display can leave the process running even when the expected window is not visible. After saving/exiting the POS, end any remaining instance. Setup 14.1.5.17 identifies remaining instances by PID so they can be matched in that list.
3. Alternatively, restart Windows and run setup before opening the POS. Close any POS instance that starts automatically at login.
4. Run `Hitech_RestaurantPOS14_Setup_14.1.5.18.exe`. If Windows lists another application using its files, close that application normally and allow setup to retry. Do not run two setup versions together. Leave the desktop shortcut selected and use that new shortcut afterward.

Current-product updates in the same folder no longer run the previous uninstaller. Very old/different-folder migrations still need their legacy uninstaller. If that fails, the persistent log is `%ProgramData%\RestaurantPOS14\InstallLogs\legacy_uninstall.log`; keep its exact error and the setup log for diagnosis. Do not delete the application/database folders to bypass an error.

**If the locked file is IDAutomationHC39M.ttf, leave it and its folder in place.** Setup 14.1.5.18 backs up and retains verified old POS folders containing this font instead of calling their uninstaller. It reuses an existing barcode font; fresh copies go into Windows' Fonts folder and are never removed by the POS uninstaller. It does not unregister a loaded font, clear the font cache or stop services. An old entry/folder can intentionally remain, so use the new Hitech Computers shortcut and do not invoke the retained old uninstaller manually. Retained locations are recorded under UpgradeBackups and shown at the end of setup.

A verified different-folder POS with a missing uninstaller can also be retained after successful backups. Invalid commands, unknown folders, security/access errors and failures from uninstallers that actually ran are not silently ignored. Launch errors now include the exact executable, Windows error number and system message. Unquoted paths containing spaces are parsed correctly.

The customer database is not uninstalled, restored or replaced by this update. Keep using the latest live database and retain the normal pre-upgrade backup and external image folders.

## Setup implementation

`UpgradePolicy.iss` recognizes the current product key plus matching normalized destination folder. When InstallLocation is absent, the uninstaller's folder can identify an in-place update. A legacy malformed key or a genuinely different folder is not treated as an in-place update.

Prerequisite checks and backups remain in PrepareToInstall. That callback runs before the setup engine checks for open files, so executing the old uninstaller there bypassed normal close-applications handling. Actual legacy uninstalls now run at ssInstall, after that stage. The current product uses the engine's normal in-place update behavior.

Restart Manager checks EXE/DLL file users in the destination and registered old locations. A read-only WMI check lists remaining POS process names/PIDs and stops before removal/replacement if found. It never force-kills them. WMI failure is logged; native file-user detection remains available. The setup does not stop SQL services. Legacy uninstall flags retain no-restart behavior even when an existing quiet command is already present.

## Validation

- `InstallerUpgradeSmoke.iss` runs 14 decision checks and aborts before installation/registry/process changes.
- `InstallerProcessFixture.cs` creates a harmless hidden process named RestaurantPOS14.exe in the ignored test output. The read-only check found its exact PID and left it running; its own stop marker ended it afterward.
- `InstallerInPlaceFixture.iss` performs an actual isolated version-1-to-version-2 setup upgrade using the shared decision code and a unique test AppId. Its old uninstaller deliberately refuses to run. The upgrade succeeded without invoking it, replaced the test payload and preserved the user-data marker. The new synthetic uninstaller removed its temporary uninstall registration afterward.
- Full product setup is compiled/inspected, not installed over the live POS or customer database for testing.

References: [Inno event order](https://jrsoftware.org/ishelp/topic_scriptevents.htm), [close-applications behavior](https://jrsoftware.org/ishelp/topic_setup_closeapplications.htm), [EXE/DLL file filter](https://jrsoftware.org/ishelp/topic_setup_closeapplicationsfilter.htm), [same-application updates](https://jrsoftware.org/isfaq.php#update).

Font references: [Microsoft font installation/deletion](https://learn.microsoft.com/en-us/windows/win32/gdi/font-installation-and-deletion), [outstanding font references can prevent deletion](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/nf-wingdi-removefontresourcew), [Inno FontInstall and persistent font flags](https://jrsoftware.org/ishelp/topic_filessection.htm).
