# KB.Home

Make your Windows 11 PC look and work the way you like: a calm, clean desktop, or a home screen that feels like a game console. KB.Home takes the place of the desktop icons, the taskbar and the Start menu, and puts everything back when you remove it.

![Four of the ready-made styles](docs/styles.png)

## Where to start

Pick one of twelve ready-made styles. Each sets the theme, the layout, the bar and the app menu in one go, and Ctrl+Z takes it back.

| Style | For you if you want |
|---|---|
| Console | your games and apps in rows, for a desk and a controller |
| Living room | the same, larger, for a TV and the sofa |
| Clean desktop | only your wallpaper and a bar across the bottom |
| Pearl, Onyx | a light or a dark desktop with a floating bar and a thin line at the top |
| Classic | a full bar with names, and a compact list of apps in the corner |
| Quiet | nothing at all until the mouse touches the edge |

After that you can change every part by itself.

![Choosing a style and a theme](docs/look.png)

## What it does

- **Games** from Steam, Epic, GOG, EA, Ubisoft, Battle.net, Riot and Xbox, with what you played last in front, and how long you have played each. Any other game comes in by choosing its program. Cannot choose? Let KB.Home pick one for you.
- **A bar of your own**: at any edge of the screen, floating or across the screen, in three sizes, solid or see-through. It is always there, only at the edge of the screen, or only with the app menu, and on your other screens too if you want. Keep apps and folders on it, gather the windows of a program under one icon, let icons grow under the mouse, scroll on it for the volume, and choose which buttons it has. A thin line at the top with the time is there if you want it.
- **An app menu of your own** on the Windows key: compact, normal or over the whole screen, as tiles or a list. Choose what it shows, and hide apps you never use. Its search finds apps and settings by the name Windows gives them in your language, and your own files and folders. It does sums, and can search the web.
- **Small helpers**: let the PC go to sleep after a while or when Steam is done downloading, or keep it awake for a few hours. Save a copy of all your settings, and use it on another PC.
- **Controllers**: DualSense, DualShock 4 and Xbox, with their battery. The apps, games, widgets and menus can all be used with one.
- **Notifications and quick settings of your own**: press the clock on the bar for your notifications and a calendar, or the network sign for Wi-Fi, Bluetooth, the volume of each program, music and lights. Both are made of widgets, so you can change what is in them. They use nothing while closed, and the ones from Windows are one press away.
- **Widgets**: 23 of them, such as weather for the next hours and days, music, the programs that are open, the volume of each, calendar, processor, graphics card, network, notes with lines to tick off, timer and photos. With KB.Setup the lights can dim while the timer runs. Drag them where you want, change their size, and put them on the home page, on a page of their own or on every other screen, each with its own set.
- **Looks**: 30 themes, some with an accent of their own, that colour every screen as softly or strongly as you like, accent colours, 20 layouts with other screens to match, small pictures of every theme and layout before you choose, another theme at night, undo with Ctrl+Z, things to the left, in the centre or to the right, corners, tile sizes, and eleven sets of quiet sounds that are off until you want them. Save a look, or share its file. KB.Setup can wear the same look.
- **Text**: names under the apps on the home screen, ten fonts that are easy to read from a distance, one for the text and another for the clock and headings if you like, sizes and thicker letters. Layouts bring a font that suits them, unless you chose your own. Any other font on the PC works too, and so do font files you put in the folder `fonts`.
- **Wallpapers**: the next or previous one from the home screen or with the controller. It goes through the Wallpaper Engine folder that your wallpaper is in, another folder you choose or the playlist, or through ordinary pictures if you do not have Wallpaper Engine. On the main screen or on all of them.
- **Out of the way while you play**: it stops drawing when something covers it.

![The settings of the bar](docs/bar.png)

![Choosing fonts](docs/text.png)

Parts you have no use for stay away: lights need [KB.Setup](https://github.com/JonJen567/kb-setup), and the monitor switch stays off until you say what else uses one of your monitors.

## Install

1. Download `KB.Home-Setup.exe` from the [newest release](../../releases/latest) and open it.
2. Windows may say it does not know the program, as it is not signed by a company. Choose More info, then Run anyway, if you trust it. Then follow the steps: choose what you want to use, and press Install.

The first time, a short guide lets you pick a style, a theme, a layout and your apps from pictures. You can open it again in the control menu, under System.

It needs 64-bit Windows 11 and no administrator rights. Remove it under Settings > Apps: your icons, taskbar and wallpaper come back.

## Good to know

| | |
|---|---|
| Windows key | the app menu |
| Any letter on the home screen | searches for apps and files. On the games page it goes to the game |
| Ctrl+G, Ctrl+W, Ctrl+M on the home screen | the games, the next wallpaper, the control menu |
| Ctrl+F, Ctrl+H on a game | makes it a favourite, or hides it |
| Ctrl+R on the games page, or R3 on a controller | picks a game for you |
| Ctrl+Enter on a file in the app menu | the folder it lies in |
| Ctrl+Alt+M, or Options (Menu on Xbox) on a controller | the control menu, with all settings and a search among them. Windows+Ctrl+K can be chosen instead, under System |
| Windows+Ctrl+W | the widgets over your open windows, and back again |
| Control menu > Look | styles, themes and everything about how it looks |
| Control menu > Bar | the bar, and the switch that brings the taskbar back |
| Control menu > App menu | the app menu, and the switch that gives the Windows key back |
| Right-click an app | keep it on the bar or the home screen, or hide it |
| Control menu > System | desktop icons, starting with Windows, updates |
| Control menu > Widgets | add, move and resize widgets |

## Privacy

There is no account and nothing about you is collected. The search for files asks the index that Windows keeps on your PC, and nothing of it leaves the PC. How long you play is counted on your PC and stays there, and can be switched off. KB.Home looks for new versions on GitHub. The weather widget sends the place you type to open-meteo.com, and is silent until you type one.

## Build

`build.cmd` makes `KB.Home.exe` with the C# compiler that is part of Windows, so there is nothing to install. `build.cmd test tests.exe` runs the tests.

`tools\release.ps1` makes the zip and signs the information about it. Copies only accept updates signed with the key whose public half is `update-key.public`, so for a version of your own, delete that file: a new pair is made the next time. Put the address of your releases in `update-url.txt`.

The fonts Outfit, Lexend, Space Grotesk, Sora and Oxanium come with the program under the SIL Open Font License. The licences lie beside them in `fonts`.

Six of the sound sets are made from recordings by [Kenney](https://kenney.nl), which anyone may use (CC0): Drops, Clicks and Round from [Interface Sounds](https://kenney.nl/assets/interface-sounds), Switches from [UI Audio](https://kenney.nl/assets/ui-audio), Tones from [Digital Audio](https://kenney.nl/assets/digital-audio) and Knocks from [Impact Sounds](https://kenney.nl/assets/impact-sounds). The other sounds are calculated by the program.

Not connected with or endorsed by Sony, Microsoft, Valve or any of the other companies named here.
