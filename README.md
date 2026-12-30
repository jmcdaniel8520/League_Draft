# League Draft

A small Windows companion for League of Legends champ select. Keep it on a second monitor to see which champions fit the draft and how familiar you are with each pick.

**[Download the portable Windows ZIP (v2.1.0)](https://github.com/jmcdaniel8520/League_Draft/raw/2e96fc108b2bc81a5efdfc04f589e13e952d5ae7/League-Draft-Portable.zip)** · [All releases](https://github.com/jmcdaniel8520/League_Draft/releases) · [Full guide and scoring rules](source/README.md)

## Get started

1. Extract the ZIP and open **League Draft.exe**. You'll need .NET Framework 4.8. The app is unsigned and requires no installer.
2. Sign in through the League client on the same PC. Check your Riot ID in the top-right corner of League Draft.
3. Leave **Live** and **Auto** selected. As enemies lock in, the app ranks available picks for your assigned role. Click any pick for the reasoning behind it.

To try the app offline, choose **Manual → Sample draft**.

![Sample jungle draft showing ranked picks, mastery colors and a pinned Master Yi verdict](Sample%20draft.png)

## Reading the draft

- Switch between Top, Jungle, Mid, ADC and Support. Click a champion on either team to correct an estimated position.
- Use the red, yellow and green switches to filter by familiarity. Your mastery and champion difficulty determine the color. Hiding rows keeps the original ranks.
- Click the portrait beside **League Draft** to pin a favorite for that role and see its rank and a short verdict.
- Draft scores use bundled matchup rules and champion data. They estimate team fit without predicting a win percentage.

## Accounts and privacy

League Draft reads the local client on your PC. It follows the account currently signed into League. You never enter a Riot password or API key in the app. Optional saved profiles stay on your Windows account. The ZIP includes no player profiles, credentials or personal settings.

The [League Client API](https://developer.riotgames.com/docs/lol#league-client-api) is unsupported and may change. Manual mode works without a connection. See the [connection and storage details](source/README.md#local-connection-and-storage) for the read-only endpoints this app uses.

## Build from source

On Windows with .NET Framework 4.8 and the .NET SDK (6 or newer), run these commands in PowerShell from the repository root.

```powershell
.\source\Build.ps1
.\source\Build.ps1 -Tests
.\source\Checks.exe
```

The application is written to `source\League Draft.exe`. The checks run offline. The [release workflow](.github/workflows/release.yml) builds and tests version tags on Windows, then packages just the executable and [quick-start guide](Start%20here.txt).

Champion data and portraits come from Riot Data Dragon. League Draft is not endorsed by Riot Games and does not reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games and all associated properties are trademarks or registered trademarks of Riot Games, Inc.
