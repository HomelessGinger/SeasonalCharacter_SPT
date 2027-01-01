"""Builds the release zip. Run after building both projects in Release."""
import glob, os, sys, zipfile
here = os.path.dirname(os.path.abspath(__file__))
out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(here, "SeasonalCharacter-1.5.0.zip")
files = {
    "BepInEx/plugins/SeasonalCharacter/SeasonalCharacter.dll": "Client/bin/Release/net10.0/SeasonalCharacter.dll",
    "SPT_Runtime/user/mods/SeasonalCharacter/SeasonalCharacter.Server.dll": "Server/bin/Release/net10.0/SeasonalCharacter.Server.dll",
    "SPT_Runtime/user/mods/SeasonalCharacter/defaults/Kord Breach.json": "Server/seasons/Kord Breach.json",
    "SPT_Runtime/user/mods/SeasonalCharacter/defaults/UNTAR Control.json": "Server/seasons/UNTAR Control.json",
    "SPT_Runtime/user/mods/SeasonalCharacter/defaults/Example.json": "Server/seasons/Example.json",
    "SPT_Runtime/user/mods/SeasonalCharacter/defaults/Example Season.json": "Server/seasons/Example Season.json",
    "SPT_Runtime/user/mods/SeasonalCharacter/seasons/HOW-TO.md": "Server/seasons/HOW-TO.md",
    "SPT_Runtime/user/mods/SeasonalCharacter/LICENSE.txt": "LICENSE.txt",
    "SPT_Runtime/user/mods/SeasonalCharacter/ICON-CREDITS.txt": "ICON-CREDITS.txt",
}
for picture in sorted(glob.glob(os.path.join(here, "Server/seasons/images/*.png"))):
    files["SPT_Runtime/user/mods/SeasonalCharacter/seasons/images/" + os.path.basename(picture)] = picture
for texts in sorted(glob.glob(os.path.join(here, "Server/seasons/translations/*/*.json"))):
    season = os.path.basename(os.path.dirname(texts))
    files[f"SPT_Runtime/user/mods/SeasonalCharacter/defaults/translations/{season}/{os.path.basename(texts)}"] = texts
with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
    for name, src in files.items(): z.write(os.path.join(here, src), name)
print(out)
