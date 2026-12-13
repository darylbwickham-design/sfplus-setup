# Satisfactory Plus Setup 1.0.3

Windows installer for Satisfactory Plus on Steam build **517554**. Choose **Satisfactory Plus only** or **Satisfactory Plus with stream integrations**. The second option adds Factory Live 2.0.0. [Download the installer](https://lumi-con.com/sfplus-setup/).

## Use the installer

Download the [Windows setup ZIP](https://lumi-con.com/sfplus-setup/SFPlus-Setup-Windows.zip?v=1.0.3). GitHub's **Code → Download ZIP** contains the source code. The Windows setup includes the EXE, Factory Live and the Lumia plugin.

1. Sign in to the Steam account that owns Satisfactory. Extract the download and open `SFPlus-Setup.exe`.
2. Choose an install folder and one of the two options. Click **Copy** beside the Steam command, then **Install SF+**.
3. If Steam opens its Console, paste the command and press Enter. Setup continues when Steam finishes. Use the new desktop shortcut to play.
4. For redeems, load a save as host. Install the bundled **Satisfactory Integration** plugin under **Settings → Plugins → Installed → Install Manually** in Lumia Stream. Keep **Use file target**, pick the bundled rewards you want, then sync the Channel Point rewards under **Commands → Twitch Points**.

To change options later, close the game and run Setup again in the same install folder. **Satisfactory Plus only** backs up Factory Live under `.setup` and disables it for that copy.

### Fix a failed installation

- **Missing mods or a wrong version?** Close SF+ and run Setup again. Select the folder containing `Game` and `UserData` and choose the same edition. Setup checks the files in all 17 required mods and restores missing or changed files. It saves replaced files under `.setup\fix-…\previous`. Extra files stay in place. Keep a copy of any custom edits to packaged files.
- **A mod won't download?** Download its Windows ZIP from the table below. Place the unopened ZIP in `ModDownloads` beside `SFPlus-Setup.exe`, then retry. You can supply all 17 this way. Setup verifies the exact files even if your browser renamed them. Press **Ctrl+C** on the error dialog to copy the full message.
- **Steam finished but Setup is waiting?** Click **Cancel** in Setup. Choose **Use a game copy you already downloaded**, select the folder that Steam printed, and click **Install SF+** again. Keep the install folder separate from the Steam download.
- **Folder path too long?** Choose a short path such as `D:\SFPlus`.

Repair works on installations made by SFPlus Setup. It leaves other game installations alone and skips saves with the same filename. It won't replace a different Steam build with 517554.

## Set up manually

1. Open `steam://open/console` in Windows Run and paste this command into Steam.

   ```text
   download_depot 526870 526871 1619268426364904509
   ```

2. When Steam reports **Depot download complete**, copy the depot contents to a separate game folder such as `D:\SFPlus-517554\Game`. Next to `FactoryGameSteam.exe`, create a file named `steam_appid.txt` containing `526870`.
3. Download all 17 required mods from the table below. These are the exact Windows versions the installer uses with Steam build **517554**. Under `Game\FactoryGame`, extract each ZIP into the folder listed in the table. Keep each mod’s `.uplugin` file directly inside that mod’s folder. For example, SML goes in `Game\FactoryGame\Mods\SML\SML.uplugin`.
4. For stream integrations, download [Factory Live 2.0.0 for Steam build 517554](https://github.com/darylbwickham-design/sfplus-setup/releases/download/factory-live-2.0.0-517554/FactoryLive_2.0.0_Steam-517554.zip). Extract its `FactoryLive` folder into `Game\FactoryGame\Mods`, then follow the Lumia step above. The Lumia plugin is in the [website setup ZIP](https://lumi-con.com/sfplus-setup/).
5. Create a shortcut with the following target. Set **Start in** to the game folder. Launch it with Steam running.

   ```text
   "D:\SFPlus-517554\Game\FactoryGameSteam.exe" -UserDir="D:\SFPlus-517554\UserData"
   ```

### Required Windows mod downloads

| Mod | Download | Folder under `Game\FactoryGame` |
| --- | --- | --- |
| Satisfactory Mod Loader | [3.12.0 ZIP](https://api.ficsit.app/v1/version/74YqQBq2KJKN77/Windows/download) | `Mods\SML` |
| Satisfactory Plus | [2026.3.489 ZIP](https://api.ficsit.app/v1/version/3DyxKZ3vWEZaEE/Windows/download) | `Mods\GameFeatures\SatisfactoryPlus` |
| Infinite Zoop | [1.11.2 ZIP](https://api.ficsit.app/v1/version/7AKJPojez3bKZG/Windows/download) | `Mods\GameFeatures\InfiniteZoop` |
| RoadMaker | [1.4.0 ZIP](https://api.ficsit.app/v1/version/QkY7ZQw1FajY3/Windows/download) | `Mods\RoadMaker` |
| AB Fluid Extras | [1.0.13 ZIP](https://api.ficsit.app/v1/version/7iWb1CNJ8p42iA/Windows/download) | `Mods\GameFeatures\AB_FluidExtras` |
| Ficsit Farming | [2026.3.18 ZIP](https://api.ficsit.app/v1/version/4Rf66ZED2v5gUx/Windows/download) | `Mods\GameFeatures\FicsitFarming` |
| KAPI | [2026.3.506 ZIP](https://api.ficsit.app/v1/version/FDm4nwQCnKRG1m/Windows/download) | `Mods\GameFeatures\KAPI` |
| KBFL | [2026.4.661 ZIP](https://api.ficsit.app/v1/version/6vr4MSDHzP5Jox/Windows/download) | `Mods\GameFeatures\KBFL` |
| KDataForge | [2026.4.582 ZIP](https://api.ficsit.app/v1/version/C9227PaMKhjhS/Windows/download) | `Mods\GameFeatures\KDataForge` |
| KLib | [2026.3.512 ZIP](https://api.ficsit.app/v1/version/Dm6sUuTJ7jB1EJ/Windows/download) | `Mods\GameFeatures\KLib` |
| KPatchwork | [2026.4.97 ZIP](https://api.ficsit.app/v1/version/BSqjd4HaP7Kgba/Windows/download) | `Mods\KPatchwork` |
| KPrivateCodeLib | [2026.3.514 ZIP](https://api.ficsit.app/v1/version/3gSvP6RmVkzWrc/Windows/download) | `Mods\GameFeatures\KPrivateCodeLib` |
| KUI | [2026.3.511 ZIP](https://api.ficsit.app/v1/version/2h8WyUhzKkSQGE/Windows/download) | `Mods\GameFeatures\KUI` |
| ModularUI | [2026.3.8 ZIP](https://api.ficsit.app/v1/version/CWJVtuHPFDbCbf/Windows/download) | `Mods\ModularUI` |
| Refined Power | [2026.3.28 ZIP](https://api.ficsit.app/v1/version/2nuT4dBuzEnPFH/Windows/download) | `Mods\GameFeatures\RefinedPower` |
| RefinedRDApi | [2026.3.12 ZIP](https://api.ficsit.app/v1/version/6SPi6hZeMo4WMW/Windows/download) | `Mods\RefinedRDApi` |
| RefinedRDLib | [2026.3.44 ZIP](https://api.ficsit.app/v1/version/8QRpQTdk6Rymxh/Windows/download) | `Mods\RefinedRDLib` |

## Build from source

On Windows, run `powershell -File .\build.ps1` to compile `bin\SFPlus-Setup.exe`. For the stream integration option, place the Factory Live ZIP from step 4 beside the EXE.

The [MIT license](LICENSE) covers the installer source. Steam supplies the game, and ficsit.app supplies the SF+ mods listed in the table.

## Developer checks

Run `tests\run.ps1` on Windows for the isolated checks. Pass `-Cache <folder> -FactoryLiveArchive <zip>` to test the real pack with the 17 original Windows ZIPs named `Name_Version_Windows.zip` and the matching Factory Live ZIP. Allow 6 GB of scratch space. The suite uses temporary copies and does not start the game.

`ModFiles.tsv` is the embedded list of file sizes and SHA-256 checksums for repair. Run `py -3 tools/build-inventory.py <cache-folder> --check` to verify it against the original ZIPs. After deliberately updating the pins in `ModPack.cs`, rerun without `--check` to regenerate it.
