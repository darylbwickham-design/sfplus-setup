# Satisfactory Plus Setup

Windows installer for Satisfactory Plus on Steam build **517554**. Choose **Satisfactory Plus only** or **Satisfactory Plus with stream integrations**. The second option adds Factory Live 2.0.0. [Download the installer](https://lumi-con.com/sfplus-setup/).

## Use the installer

1. Sign in to the Steam account that owns Satisfactory. Extract the download and open `SFPlus-Setup.exe`.
2. Choose an install folder and one of the two options. Click **Copy** beside the Steam command, then **Install SF+**.
3. If Steam opens its Console, paste the command and press Enter. Setup continues when Steam finishes. Use the new desktop shortcut to play.
4. For redeems, load a save as host. Install the bundled **Satisfactory Integration** plugin under **Settings → Plugins → Installed → Install Manually** in Lumia Stream. Keep **Use file target**, pick the bundled rewards you want, then sync the Channel Point rewards under **Commands → Twitch Points**.

To change options later, close the game and run Setup again in the same install folder. **Satisfactory Plus only** backs up Factory Live under `.setup` and disables it for that copy.

## Set up manually

1. Open `steam://open/console` in Windows Run and paste this command into Steam.

   ```text
   download_depot 526870 526871 1619268426364904509
   ```

2. When Steam reports **Depot download complete**, copy the depot contents to a separate game folder such as `D:\SFPlus-517554\Game`. Next to `FactoryGameSteam.exe`, create a file named `steam_appid.txt` containing `526870`.
3. Download the pinned Windows mod ZIPs. Make a folder for each mod under `Game\FactoryGame\Mods`, with its `.uplugin` file directly inside it. Mods marked `true` in the pinned list go under `Mods\GameFeatures`. This includes Satisfactory Plus itself. [Pinned versions and package IDs](ModPack.cs#L35-L53).

   The download URL for a mod is `https://api.ficsit.app/v1/version/<versionId>/Windows/download`. For example, [download SML 3.12.0 for Windows](https://api.ficsit.app/v1/version/74YqQBq2KJKN77/Windows/download).

4. For stream integrations, extract the `FactoryLive` folder from the setup bundle’s `FactoryLive_2.0.0_Steam-517554.zip` into `Mods`, then follow the Lumia step above.
5. Create a shortcut with the following target. Set **Start in** to the game folder. Launch it with Steam running.

   ```text
   "D:\SFPlus-517554\Game\FactoryGameSteam.exe" -UserDir="D:\SFPlus-517554\UserData"
   ```

## Build from source

On Windows, run `powershell -File .\build.ps1` to compile `bin\SFPlus-Setup.exe`. For the stream integration option, place the pinned Factory Live ZIP from the website bundle beside the EXE.

The [MIT license](LICENSE) covers the installer source. Steam supplies the game, and ficsit.app supplies the pinned SF+ mods.
