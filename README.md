# Seasonal Character

Tarkov's seasonal character modifiers for SPT 5.0, with support for adding your own. See [Forge/description.md](Forge/description.md) for features, installation and settings.

## Building

You need the .NET 10 SDK and an SPT 5.0 install that has been started at least once (BepInEx creates `BepInEx/interop` on the first start).

```
dotnet build Client -c Release -p:SptRoot="C:\SPT"
dotnet build Server -c Release -p:SptRoot="C:\SPT"
python package.py
```

`package.py` writes `SeasonalCharacter-1.0.0.zip`.

- `Client`: BepInEx plugin. Opens the game's modifier pages and tab for a PvE character, and adds the switches to the Common Modifiers page.
- `Server`: SPT server mod. Checks and saves the choices, sends mail, and applies the effects the server is responsible for.
