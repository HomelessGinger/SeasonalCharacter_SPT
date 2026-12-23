# Example: modifiers with their own code

Two modifiers whose effects the game doesn't have. To start your own, download this whole repository and copy this folder to a new one inside `Examples`. The projects build against the mod's source, so they need to stay there.

| Modifier | Points | Effect | Done by |
|---|---|---|---|
| Adrenaline | -3 | Each kill restores 40% of your arm and leg stamina | [Client/Adrenaline.cs](Client/Adrenaline.cs), a BepInEx plugin |
| Bad Reputation | +4 | You start with 0.1 less standing with every trader, and hydration is consumed 10% faster | [Server/BadReputation.cs](Server/BadReputation.cs), an SPT server mod. The hydration part is a normal game effect |

[Code Example.json](Code%20Example.json) defines both modifiers and lists their new effects under `"codeEffects"`.

## Try it

You need Seasonal Character 1.1.0 or newer, the .NET 10 SDK and an SPT 5.0 install that has been started once. From this folder:

```
dotnet build Client -c Release -p:SptRoot="C:\SPT"
dotnet build Server -c Release -p:SptRoot="C:\SPT"
python package.py
```

Extract `CodeEffects-1.0.0.zip` into your SPT folder and create a new character. Both modifiers are on the Personal Modifiers page.

To remove it, delete `BepInEx/plugins/CodeEffects`, `SPT_Runtime/user/mods/SeasonalCharacter.CodeEffects` and `SPT_Runtime/user/mods/SeasonalCharacter/seasons/Code Example.json`.

## Making it your own

1. Change the plugin ID, mod ID, names and author in both `.cs` files. The two IDs must be the same.
2. Pick new effect IDs, and use the same ones in the JSON file and the code.
3. Keep the server folder's name starting with `SeasonalCharacter.`. The server loads mods in alphabetical order, and yours needs Seasonal Character to be loaded first.
4. Delete `Client` or `Server` if you only need one of them.
