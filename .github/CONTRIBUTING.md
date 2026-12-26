# Help with KB.Home

You do not have to write code to help.

- **Report what is wrong**, or tell what you miss: [open an issue](https://github.com/JonJen567/kb-home/issues/new/choose). Holes in security go [another way](SECURITY.md).
- **Tell how it went** with your controller, your screens or a game shop that few have.
- **Share a look** you made. Save it in KB.Home and put the file in an issue.

Lights, the sound mixer, game modes and storage belong to [KB.Setup](https://github.com/JonJen567/kb-setup). Everyone follows the [code of conduct](CODE_OF_CONDUCT.md).

## Change the code

Small repairs can come straight as a pull request. Open an issue first for anything larger, so that you do not build something that does not fit.

You need 64-bit Windows 11 and nothing else. KB.Home is made with the C# compiler that is part of Windows, so the code is C# 5 without packages.

In PowerShell, in the folder of the project:

```
.\build.cmd test tests.exe
.\build.cmd
```

The first line builds and runs the tests, the second makes `KB.Home.exe`. **Started by itself, that program becomes your home screen.** To look at a change without that, let it draw a picture:

```
.\KB.Home.exe --preview picture.png home "$PWD\wallpaper.png"
```

The background needs its whole path. Other views are `games`, `cards`, `page`, `bar`, `apps`, `panel-quick`, `menu0` to `menu12` and `guide0` to `guide4`.

| Where | What |
|---|---|
| `src` | the program |
| `tests` | the tests |
| `fonts`, `sounds` | what comes with it, each with its licence |
| `install`, `tools` | the setup, and what makes a release |

## What fits

- **It fits anyone.** Nothing is taken for granted about which screens, games or language someone has.
- **Windows comes back as it was** when KB.Home is removed. Nothing inside Windows is patched.
- **Mouse, keyboard and controller** all reach what is new.
- **It can be undone.** A choice about looks can be taken back with Ctrl+Z.
- **It is quiet.** Nothing about anyone is collected, and nothing is drawn while a game covers it.
- **Names, logos, icons and sounds of others stay out**, unless their licence allows them here.
- **Words are plain.** Say what a button does, in short sentences.

Pictures use invented names.

What you send is given under the [MIT licence](../LICENSE), like the rest.
