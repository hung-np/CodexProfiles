# Design

Current baseline: Codex Profiles v1.01, a compact Windows profile manager built with C# and WPF on .NET 10. English and Vietnamese are supported; English is the first-run default.

## Visual direction and tokens

Use white surfaces against a pale blue canvas. Fine blue borders and generous rounded corners define the layout. Reserve saturated color for actions, selection, and data states. Use no decorative photography or external fonts.
Runtime token owner: `src/MainWindow.xaml`, including `Window.Resources` and shared control templates.

| Role | Current value |
| --- | --- |
| Canvas | #F4F8FD |
| White surface | #FFFFFF |
| Navy text | #142943 |
| Primary blue | #0962C1 |
| Sky blue focus | #1485DF |
| Pale blue selection | #E9F5FF |
| Lines | #D9E5F2 |
| Muted text | #536981 |
| Green | #087B57 |
| Red | #B62645 |

Segoe UI Variable Display with Segoe UI fallback owns display headings and tabular percentage figures. Segoe UI owns body text at 14 and supporting text at 11–13. `InitialConverter` derives avatar initials from the first Unicode text element of the user-supplied name.

## Layout and controls

The profile list and the usage grid each own the remaining star-sized height of their tab. The shared header places the product name, tabs, and language selector on one row. The default window size is 1120 × 800, with a minimum of 820 × 620.

`BtnBase` owns hover, pressed, keyboard focus, and disabled states. Use `PrimaryButton` for main actions, `SoftButton` for outlined utilities, `StopButton` for the pale blue stop action, and `DangerButton` for the destructive entry point. The permanent-delete confirmation uses `ConfirmDeleteButton`. The minimum button height is 44 pixels.

`WorkspaceSelector` and `WorkspaceSelectorItem` own the WPF ComboBox surface and popup for language and quota filters. Use a 44-pixel minimum height, a white surface, and a blue chevron and focus ring. Preserve WPF selection and keyboard behavior. Keep native WPF list selection and scrollbars.

The usage tab puts search and filtering above a two-column grid of white account cards. The recommendation and per-profile refresh sit by the account name. The latest check, any status requiring attention, and the launch action sit below the quota readouts. Each card shows the masked account, reported plan, and only the quota windows returned for that profile. A single window takes the whole quota row. Two windows sit side by side on a 0–100 percent remaining scale, ordered by duration when provided. With no windows, use one neutral message. Percentage figures accompany each bar. Use green above 50 percent, blue from above 20 through 50 percent, and red at 20 percent or less. Reset times use the local date and time.

Profiles appear in a searchable list with columns for profile, project, and process status. Pinned rows sort first. The adjoining pane shows details for a single selection and shared actions for multiple selections. Launch and the project-folder shortcut stay adjacent. The folder shortcut requires one profile with a linked folder. Create and edit use owned dialogs. Editing retains the native Windows folder picker. Usage cards reuse the primary button for launch and the blue surface for the recommendation badge.

## State and interaction

`StatusKind` is derived from the internal status and excluded from persistence. State text accompanies the badge color. Use slate for stopped, green for running, blue for checking or stopping, and red for unknown. A badge reflects the latest process snapshot. Refresh approximately every four seconds and show unknown when inspection fails.

There is no default Add button: Enter must not accidentally create profiles while navigating the list. Stop and Delete have separate confirmations, initially focused on the cancel/keep action. Stop retains sign-in data. Delete removes local profile data and must remain blocked when processes are running or inspection fails. Preserve process identity checks, exact path matching and directory validation safeguards.

## Localization

`AppLanguage.English` owns paired messages; dynamic WPF resources refresh static UI. `language.txt` stores `en` or `vi`. Status display is translated independently of status classification. New user-facing content must support both languages. Never translate user-supplied profile names. Native file-picker controls and operating-system error details may follow the Windows display language.

## Delivery and verification

Keep one current self-contained Windows x64 build in App, excluded from Git. Do not generate ZIPs or keep multiple old build folders. Close the launcher before replacing its files; leave users' Codex sessions running.

Build and existing storage/process/translation tests provide partial verification. Full UI flows, keyboard interaction, popup behavior, independent accounts and operation on other computers still require end-to-end verification. Keep version history exclusively in CHANGELOG.md.
