# Codex Profiles

Codex Profiles is a Windows launcher for managing separate local Codex Desktop profiles. Use it to switch between accounts or projects, see which profiles are running, and compare the usage limits reported for each signed-in account. The interface supports English and Vietnamese.

## Quick start

1. Install Codex Desktop and confirm that it opens from the Windows Start menu.
2. Open `CodexProfiles.exe` from File Explorer. The Windows x64 package is a single executable with .NET and the Windows desktop libraries included. If you cloned the repository, [build the executable](#build-from-source).
3. Choose **+ Add profile**, enter a unique name, and save it.
4. Select the profile and choose **Launch selected**. Sign in inside its Codex window and confirm that the expected account is active.

The launcher discovers Codex Desktop for the current Windows user. If it asks you to locate the app manually, select the desktop `ChatGPT.exe`.

## Manage profiles

The **Profiles** tab shows each profile’s project and process status. Search by profile or project name, and pin frequently used profiles to the top. Select a profile to edit its name or link a project folder. The **Open project folder** action is available when exactly one selected profile has a linked folder.

Hold **Ctrl** while clicking to select multiple profiles. Use **Launch selected** to open them or **Stop selected** to stop their matched Codex processes. Stopping can interrupt active work and keeps local sign-in data. Process status refreshes about every four seconds.

![Profiles tab with a searchable list and a selection pane](Mockups/Ket-hop-Cac-profile.png)

## Check usage limits

Open **Usage limits** to check account quotas. Use **Refresh all** or the refresh button on an individual card for an immediate check.

- Cards show the masked email, reported plan, remaining quota, and reset time in the computer’s local time. Each card displays the quota windows supplied by Codex.
- Search by profile or masked email. **Low quota** finds profiles with 20% or less remaining in any reported window. **Needs attention** surfaces profiles that need sign-in or have a usage error.
- The **Recommended** badge identifies profiles with a recent successful check, more than 20% remaining in every reported window, and no reported reset time that has passed.
- When a refresh fails and a previous reading remains available, the card labels it as previous data.

Usage checks use the Codex App Server bundled with Codex Desktop and the profile’s existing ChatGPT sign-in. Profiles signed into the same account can show the same limits.

![Usage limits tab with account cards, remaining quota, and reset times](Mockups/Ket-hop-Han-muc-su-dung.png)

## Local data and deletion

Choose **Data folder** to open `%LOCALAPPDATA%\CodexProfileManager`. It contains the profile list, saved language and executable preferences, and each profile’s local Codex data. Keep this folder and its backups outside Git. It can contain credentials, cookies, and private conversation history.

Selecting **Delete profiles…** and confirming **Delete permanently** removes the chosen profiles’ local sign-in data, conversations, and settings. This action is irreversible. Linked project folders stay intact. The launcher blocks deletion when it detects that a selected profile is still running or when it cannot inspect running sessions.

Keep a private backup before removing profiles or moving to another computer. To set up another PC, install Codex Desktop, recreate the profiles, and sign in again. Profile separation depends on the installed Codex Desktop version, so verify each account in its own window.

## Build from source

The app uses C#, WPF, and .NET 10. Install the [.NET 10 SDK for Windows](https://dotnet.microsoft.com/en-us/download/dotnet/10.0), then run these commands in PowerShell from the repository root.

Run the development build.

~~~powershell
dotnet run --project .\src\CodexProfiles.csproj
~~~

Publish a single self-contained Windows x64 executable.

~~~powershell
dotnet publish .\src\CodexProfiles.csproj -c Release -r win-x64 --self-contained true -o .\App -p:PublishSingleFile=true
~~~

Open `App\CodexProfiles.exe` from File Explorer. The generated `App` directory is excluded from Git. Close the launcher before publishing over an existing executable.

Run the test suite.

~~~powershell
dotnet run --project .\tests\StorageTests.csproj
~~~

Add `-- --process-integration` to test Windows process detection and stopping with a generated test process.

## Troubleshooting

| Issue | What to try |
| --- | --- |
| The EXE opens as a preview | Open it from Windows File Explorer. |
| The EXE fails before a window appears | Use the latest build or republish from the current source. Current single-file builds include the native WPF libraries. |
| Codex Desktop was not found | Open Codex from the Start menu under the same Windows user, then retry. |
| A usage card asks for sign-in | Open Codex from that profile, sign in, and refresh the card. |
| Profile deletion is blocked | Close the selected profile’s Codex windows, wait for **Stopped**, and retry. |

See the [changelog](CHANGELOG.md) for version history and the [design notes](DESIGN.md) for UI conventions.

Codex Profiles is an independent project. OpenAI is unaffiliated with this project.
