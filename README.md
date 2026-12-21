# Live Wallpaper

Animated wallpapers that run behind your desktop icons on Windows 10 and 11 (64-bit).

37 wallpapers are included: Emil flying over low-poly country, sheep you can throw into a pond, the solar system with
the planets where they really are today, a valley that follows the real time of day, a racing car, a koi pond, a black
hole and many more. You can also make your own from text and emojis, or use your own videos, pictures, GIFs and web pages.

![All 37 wallpapers](docs/preview.jpg)

## Install

- **LiveWallpaper-Setup.exe** installs for your user account; no administrator rights are needed.
- **LiveWallpaper-portable.zip** needs no installation: unpack it into a folder you can write to and start `LiveWallpaper.exe`.

Setup is not code-signed, so Windows may say "Windows protected your PC". Choose *More info*, then *Run anyway*.
You can compare the file with the checksum in SHA256SUMS.txt first.

If it says "An Application Control policy has blocked this file" (in Czech "Zásada řízení aplikací zablokovala tento
soubor"), the app cannot run on that PC for now. Usually this is Smart App Control in Windows 11, which blocks unsigned
apps that are not well known and has no exception for a single app; on a work or school PC it can be a rule set by the
administrator. The portable version will probably be blocked too. Please don't turn off your protection just for a
wallpaper. If Setup stopped with this message, you can remove what it copied in Settings > Apps > Live Wallpaper.

The Microsoft Edge WebView2 Runtime is required. Windows 11 and up-to-date Windows 10 already have it.

## Use

- Click the icon next to the clock to choose a wallpaper. Right-click it to pause, go to the next one, or exit.
- Many wallpapers react to the mouse. The *Interactive* switch on each card turns that off.
- *Start with Windows* is in the panel on the right.
- The wallpaper pauses while a fullscreen or maximised window covers it. Lower *Frame rate* or *Scene detail* on a slow PC.

"Your Real Day" and "Sheep and Pond" work out the Sun and Moon from your PC's clock and time zone, assuming you live at
about 50 degrees north. Elsewhere the times of sunrise and sunset, and the seasons, will be off.

## Privacy

The app collects nothing and has no accounts. The built-in wallpapers load nothing from the internet. Your settings stay
in the `Data` folder next to the app. A web page you add yourself may load whatever that page asks for.

## Remove

Settings > Apps > Live Wallpaper > Uninstall. This also deletes the settings. For the portable copy, switch off
*Start with Windows*, exit from the tray and delete the folder.

## Build it yourself

You need the .NET 11 SDK on Windows. In PowerShell:

- `.\build.ps1` builds the app into `App`.
- `.\build.ps1 -Package` also makes the installer and the portable zip in `dist`.

Each wallpaper is one file in `Web\scenes`, listed in `Web\scenes.json`.

## Licence

Copyright (C) 2026 Emil. Live Wallpaper is free software under the GNU General Public License, version 3 (see LICENSE).
It comes with no warranty. The source code is at https://github.com/hajjai-ek/live-wallpaper

## Other software inside

.NET and Microsoft Edge WebView2, both by Microsoft. Their licences are in the `licenses` folder.
