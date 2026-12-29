# Contributing

Bug reports, ideas and pull requests are welcome.

## Report a bug or suggest something

Use the [issue forms](https://github.com/dollartee/DeadTint/issues/new/choose). For bugs, say which version you use, what you changed in DeadTint and whether you have other mods installed.

## Code layout

| Folder | What is in it |
|---|---|
| `src/Core` | Reads the game's files and builds the pack. No user interface. |
| `src` | The WPF app: pages, 3D stage, colour picker. |
| `tests` | Builds packs from your installed Deadlock and checks them. |
| `docs` | Guide and pictures. |

`src/Core/PackBuilder.cs` is a good place to start reading.

## Run the tests

The tests need Windows, an installed copy of Deadlock and a folder with three short sounds of your own, named `t.wav`, `t.ogg` and `t.mp3`. They read the game and only write to the folder you name.

```powershell
dotnet run --project tests -c Release -- testfiles
```

GitHub can't run them because the game isn't there. It only checks that the code builds, so please run the tests before you open a pull request.

## Ground rules

- No game files, sounds, skins or packs from other people in the repository.
- Nothing that shows hidden information, such as heroes through walls, and nothing that touches the running game.
- Keep pull requests to one change each.
