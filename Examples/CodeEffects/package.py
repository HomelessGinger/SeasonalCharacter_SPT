"""Builds the example's zip. Run after building both projects in Release."""
import os, zipfile
here = os.path.dirname(os.path.abspath(__file__))
out = os.path.join(here, "CodeEffects-1.0.0.zip")
files = {
    "BepInEx/plugins/CodeEffects/CodeEffects.dll": "Client/bin/Release/net10.0/CodeEffects.dll",
    # The server loads mods in alphabetical order, and this one needs SeasonalCharacter to be loaded first.
    "SPT_Runtime/user/mods/SeasonalCharacter.CodeEffects/CodeEffects.Server.dll": "Server/bin/Release/net10.0/CodeEffects.Server.dll",
    # The server gives players their own copy in "seasons", and keeps their changes when the add-on is updated.
    "SPT_Runtime/user/mods/SeasonalCharacter/defaults/Code Example.json": "Code Example.json",
}
with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
    for name, src in files.items(): z.write(os.path.join(here, src), name)
print(out)
