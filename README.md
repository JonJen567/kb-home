# KB.Home

A home screen for Windows 11 that feels like a game console. It takes the place of the desktop icons and the taskbar, works with a controller, and puts everything back when you remove it.

![The Widgets page in the Ocean theme](docs/widgets.png)

## What it does

- **Games** from Steam, Epic, GOG, EA, Ubisoft, Battle.net, Riot and Xbox, with what you played last in front.
- **Apps** in a row, an app menu on the Windows key with search, and a slim bar instead of the taskbar.
- **Controllers**: DualSense, DualShock 4 and Xbox, with their battery.
- **Widgets**: 20 of them, such as weather, music, calendar, processor, graphics card, network, notes, timer and photos. Drag them where you want, change their size, and put them on the home page, on a page of their own or on every other screen, each with its own set.
- **Looks**: 22 themes, some with an accent of their own, that colour every screen as softly or strongly as you like, accent colours, 13 layouts with other screens to match, small pictures of every theme and layout before you choose, another theme at night, undo with Ctrl+Z, things to the left, in the centre or to the right, corners, tile sizes, and seven sets of quiet sounds that are off until you want them. Save a look, or share its file.
- **Text**: ten fonts that are easy to read from a distance, one for the text and another for the clock and headings if you like, sizes and thicker letters. Layouts bring a font that suits them, unless you chose your own. Any other font on the PC works too, and so do font files you put in the folder `fonts`.
- **Wallpapers**: the next or previous one from the home screen or with the controller. It goes through the Wallpaper Engine folder that your wallpaper is in, another folder you choose or the playlist, or through ordinary pictures if you do not have Wallpaper Engine. On the main screen or on all of them.
- **Out of the way while you play**: it stops drawing when something covers it.

![Choosing a layout by its picture](docs/look.png)

![Choosing fonts](docs/text.png)

Parts you have no use for stay away: lights need [KB.Setup](https://github.com/JonJen567/kb-setup), and the PlayStation part needs PS Remote Play.

## Install

1. Download `KB.Home.zip` from the [newest release](../../releases/latest), right-click it and choose Extract All.
2. Open `Install.cmd`. Windows may say it does not know the program, as it is not signed by a company. Choose More info, then Run anyway, if you trust it.

The first time, a short guide lets you pick a layout, a theme and your apps from pictures. You can open it again in the control menu, under System.

It needs 64-bit Windows 11 and no administrator rights. Remove it under Settings > Apps: your icons, taskbar and wallpaper come back.

## Good to know

| | |
|---|---|
| Windows key | the app menu |
| Ctrl+Alt+M, or Options on a controller | the control menu, with all settings |
| Control menu > System | own bar, app menu, desktop icons, updates |
| Control menu > Widgets | add, move and resize widgets |

## Privacy

There is no account and nothing about you is collected. It looks for new versions on GitHub. The weather widget sends the place you type to open-meteo.com, and is silent until you type one.

## Build

`build.cmd` makes `KB.Home.exe` with the C# compiler that is part of Windows, so there is nothing to install. `build.cmd test tests.exe` runs the tests.

`tools\release.ps1` makes the zip and signs the information about it. Copies only accept updates signed with the key whose public half is `update-key.public`, so for a version of your own, delete that file: a new pair is made the next time. Put the address of your releases in `update-url.txt`.

The fonts Outfit, Lexend, Space Grotesk, Sora and Oxanium come with the program under the SIL Open Font License. The licences lie beside them in `fonts`.

The sound sets Drops and Clicks are made from [Interface Sounds](https://kenney.nl/assets/interface-sounds) by Kenney, which anyone may use (CC0). The other sounds are calculated by the program.

Not connected with or endorsed by Sony, Microsoft, Valve or any of the other companies named here.
