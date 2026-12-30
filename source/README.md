# League Draft 2.1

Open **League Draft.exe** alongside the League of Legends desktop client. It runs locally on Windows with .NET Framework 4.8, prefers a secondary display, and needs no installer.

## Quick start

1. Leave **Auto** selected and enter a draft queue. At the beginning of each live champ select, the app uses your assigned position, including when you queued Fill. The selected role gets a highlight. If League has not yet provided a position, Jungle is the initial fallback.
2. To override your role, choose **Top**, **Jungle**, **Mid**, **ADC** or **Support**. Choose **Auto** to follow your assignment again. The app follows a change of assigned role in Auto. It does not assume a verbal role trade changed the official assignment.
3. Once an enemy locks in, compare picks. Click an enemy portrait to correct a predicted role for this draft. **Est.** indicates an estimate, **?** a low-confidence guess, and **Set** your override. In the role picker, **Auto** clears that correction. You can also adjust the role of an ally by clicking their portrait.
4. Click a result to see its matchup details and tradeoffs. The red, yellow and green switches hide or show mastery bands without changing ranks. Search also preserves ranks. Gray means unavailable data and stays visible.
5. Click the portrait beside the app title to change your favorite for the current position. Defaults are Garen (Top), Master Yi (Jungle), Lux (Mid), Ashe (ADC) and Lux (Support). The card uses the full draft ranking even when filtered. The verdict estimates draft fit, independently of mastery. A taken or banned pick has no rank. A favorite you locked retains its verdict.

**Manual** works offline. Choose a role, add an enemy, type a name and press Enter. Click a filled slot to change its role, replace it or remove it. Allies and bans are optional. **Copy live** creates an editable snapshot. **Clear** only affects the manual draft. **Sample draft** supplies example picks and changes the four allies to leave your chosen role free. The sample uses your points when available. Offline example points are labeled and stop when you edit a pick.

**Mastery** shows your role's roster sorted by points. Select **?** for the in-app guide. Esc closes dialogs or clears the filter.

## Accounts and portability

The Windows application is self-contained apart from .NET Framework 4.8. It uses the League client on the computer where it is running. It never asks for a Riot password. Each launch follows the signed-in player. Sign out through Riot and sign into League with a different account to switch the live player. The top-right button shows the detected Riot ID when the client provides one. Open it to check the sync status.

**Remember account** is optional. It saves the account label and current mastery levels and points on this PC. Each time that account syncs, the saved data is updated. In **Accounts**, select **Use saved** to review that profile in Manual or Mastery. **Follow League**, returning to Live, a new login or a new draft restores the signed-in player's data. **Forget** removes the saved profile. It does not delete your favorite champion choices. Offline favorites are separate from signed-in favorites.

The portable ZIP contains the executable and a short guide. It does not contain a developer key, client credentials, personal favorites or player snapshots. There is no shared server or account lookup by name. The same Windows user can access any profiles they have saved. Do not remember accounts on a shared Windows login if other people should not see them.

## How picks are ranked

The embedded roster covers 173 champions. The same champion can be eligible for more than one position. Ownership, mastery points and favorites never affect the ranking. Both sides' locked picks and known bans are excluded. The app does not select champions, recommend runes, track hidden player identities or take actions in the client.

| Position | Candidates | Direct matchup | Enemy composition | Allied fit |
| --- | ---: | ---: | ---: | ---: |
| Top | 69 | 60% | 25% | 15% |
| Jungle | 60 | 20% | 60% | 20% |
| Mid | 63 | 50% | 30% | 20% |
| ADC | 35 | 24% | 38% | 38% |
| Support | 46 | 26% | 34% | 40% |

These are starting weights for a complete, clear draft. The app considers possible assignments of each revealed champion to a unique role, using a hand-ranked list of likely positions. It honors manual overrides. Enemy roles are estimates throughout the draft. The client supplies your own position and can supply those of your allies. Enemy assignment fields are ignored. Uncertain matchups and missing allies shift weight toward team composition.

Both bot positions consider the opposing pair. The allied fit score for those positions emphasizes the lane partner, including specific duos and general interactions such as setup for an all-in or protection for a scaling carry. All positions consider damage balance, frontline, engage and protection. Some secondary and unusual lane picks receive a small penalty. The system uses curated rules and does not claim to measure win probability or live patch win rates.

The bundled **lanes.txt** uses T, J, M, A and S in rough preference order. It supplies lane profiles, representative opponents and ability-based plans. **jungle.txt** preserves the original jungle profiles. **threats.txt** describes play patterns for the entire roster. The code in **Positions.cs** combines these with position estimates and team fit. **Draft.cs** contains the base calculation and Master Yi's special checks for lockdown and attack denial.

## Mastery

M is the active player's mastery level. Color is determined by mastery points and Riot Data Dragon difficulty. A zero difficulty value is treated as unknown and marked Moderate (Est.).

| Difficulty | Red · New | Yellow · Learning | Green · Familiar |
| --- | --- | --- | --- |
| Easy, 1–3 | Below 1,500 | 1,500–11,999 | 12,000+ |
| Moderate, 4–6 or unknown | Below 5,000 | 5,000–24,999 | 25,000+ |
| Hard, 7–10 | Below 10,000 | 10,000–49,999 | 50,000+ |

An empty or unavailable response displays gray. A champion missing from a valid nonempty list is treated as having zero points.

## Local connection and storage

The application checks the client connection file locally, validates the server using Riot's bundled public root, and sends read-only HTTPS requests to 127.0.0.1. The executable has no external server, telemetry or automatic updater. Changes to favorites go into **%LOCALAPPDATA%\League Draft** under a per-account hash, or an offline file when signed out. Default choices are built in. Only accounts you explicitly remember have a locally saved Riot ID and mastery snapshot. These snapshots use Windows Data Protection scoped to the Windows user. The app never saves authentication credentials. Nothing in this directory goes into the portable package.

- GET /lol-summoner/v1/current-summoner identifies the current account, verifies mastery ownership and displays its Riot ID.
- GET /lol-gameflow/v1/gameflow-phase detects champ select.
- GET /lol-champ-select/v1/session reads visible picks and bans and allied assignments.
- GET /lol-champion-mastery/v1/local-player/champion-mastery reads the active account's mastery.

If automatic detection is unavailable, sign into the League client, check for a draft queue with visible enemy picks, or use Manual. Riot's [League Client API](https://developer.riotgames.com/docs/lol#league-client-api) is unsupported and can change. Riot asks developers to disclose endpoint use in its [Developer Portal](https://developer.riotgames.com/). This local build has not been submitted for approval.

## Build and test

In PowerShell from the source directory, run **.\Build.ps1** to build **League Draft.exe**. The script uses an installed .NET SDK compiler (6 or newer) and .NET Framework 4.8 assemblies. No NuGet packages are needed. Run **.\Build.ps1 -Tests** followed by **.\Checks.exe --preview** to run offline tests and render simulated views. Run **.\Checks.exe --live** separately with an active League client to verify connectivity.

Champion names, difficulty and portraits come from [Riot Data Dragon 16.24.1](https://ddragon.leagueoflegends.com/cdn/16.24.1/data/en_US/champion.json). The certificate is [Riot's public root](https://static.developer.riotgames.com/docs/lol/riotgames.pem). Updating the embedded data or rules requires a rebuild.

League Draft is not endorsed by Riot Games and does not reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games and all associated properties are trademarks or registered trademarks of Riot Games, Inc
