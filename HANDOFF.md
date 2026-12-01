# URGENT HANDOFF — RustPlus Desktop UI work (written 2026-11-22 ~18:00)

Branch `beta` (pushed up to `d6d3d6c2`). **Everything below "Uncommitted" is NOT committed or pushed.** Shared checkout: run `git status` first. Push goes to `remote` (Pronwan), never `origin`; no PR unless asked. Commit style: Conventional Commits, small commits, no AI attribution.

## Already done and pushed (nothing to redo)
- 8 bug fixes: View Players tab route, privacy-safe delete confirmation, Raid narrow layout, device group toggle, Settings search, Genetics Lab retry, chat search clear, per-channel chat drafts.
- Premium UI pilot + rollout: design tokens (`Views/Themes/DesignTokens.xaml`), `Helpers/Motion.cs`, Fluent icons, 3 motion speeds, glow removal, 12px minimum text (657 places). Map Select was deliberately left unchanged (user said "keep as is") — do not touch `MainWindow.Map.Interaction.cs` / `MainWindow.Overlay.cs`.

## Uncommitted work in the tree (state: compiles, tests pass)
Last full run: `dotnet test tests/RustPlusDesktop.Tests/RustPlusDesktop.Tests.csproj -c Release --no-restore` → **463 passed, 3 skipped, 0 failed**. Use `-c Release` if a running app locks the Debug build.

| Area | Files | Status |
|---|---|---|
| **Community Hub redesign** (left sidebar panel) | `Views/MainWindow/Map/LfgOverlay.xaml(.cs)`, new `Converters/ChatDayDividerConverter.cs`, `tests/.../ChatDayDividerTests.cs` | Done and rendered at 380px; a final 340/460px sidebar pass was running when it stopped — renders exist in `artifacts/premium/community/sidebar/` (`*-before/after.png`) but **I have not reviewed them** |
| **Tickets redesign** (also left sidebar, tab `TicketsTab`) | `Views/MainWindow/Map/SupportOverlay.xaml(.cs)`, new `Services/Support/TicketPresentation.cs`, `tests/.../TicketPresentationTests.cs` | Redesigned, then being re-targeted to the sidebar (one pane at a time, compact header). Renders in `artifacts/premium/tickets/sidebar/` — **not reviewed**; unclear if the sidebar rework fully finished |
| Localization | `Properties/Resources.resx` (+18 keys, English only), `de-DE`, `es-ES`, `fr-FR`, `ru-RU` (field labels → sentence case) | Other languages fall back to English for new keys |
| **Temp files to DELETE before committing** | `tests/RustPlusDesktop.Tests/TicketsSnapshotTemp.cs`, `tests/RustPlusDesktop.Tests/TmpCommunityHubSnapshotTests.cs` | Snapshot harnesses (gated on env `UI_SNAP_OUT`); never commit them |

Key correction from the user: **both screens live in the narrow LEFT SIDEBAR (~340–460 DIPs), not the map workspace.** Any design must fit that width (the earlier wide master–detail Tickets layout should be gone; verify in `SupportOverlay.xaml.cs`).

## Do first tomorrow (in order)
1. `git status`; check no helper agents are running (`list_agents` — all inactive).
2. **Review the sidebar renders** (340 and 460 wide) in `artifacts/premium/tickets/sidebar/` and `artifacts/premium/community/sidebar/` — look for clipping, the Community tab strip at 340px, Tickets compact header/back button, composer. View each image once.
3. **Open the real app** on the sidebar views (nothing in this redesign has been seen running; only offscreen renders). Check: Community tabs, replies, LFG radio card, inbox; Tickets list → conversation → new ticket; Windows 10 icon fallback.
4. Delete the two temp test files; run the full suite once (`-c Release`); `git -c core.whitespace=cr-at-eol diff --check` must be clean. Preserve each file's encoding/line endings (SupportOverlay/LfgOverlay: no BOM + CRLF; most other XAML: BOM + CRLF).
5. Commit in **small commits**, e.g. (a) `style(community): redesign the Community Hub` [LfgOverlay + converter + tests], (b) `style(tickets): redesign the Tickets screen` [SupportOverlay + TicketPresentation + tests + resx keys], (c) localization label changes if split. Then `git push remote beta`.

## Known risks / notes
- Tickets: ticket rows are buttons now (`TicketRow_Click(RoutedEventArgs)`); validation/reply errors moved to the composer/field; `SupportNeedSubjectAndDetail` key unused; list-load failures still look like an empty list (`SupportApi` unchanged).
- Community: inbox is now an icon tab with unread corner badge; day labels show weekday + date (not "Today"); pop-up sheets (friends/add friend/blocks/profile/report) only got token changes and were **not rendered**; long translations in the tab strip will ellipsize.
- Snapshot-harness trick (for future renders): set `Application._resourceAssembly` to the app assembly, create `RustPlusDesk.App`, `InitializeComponent()`, `SetLanguage(true)`, merge `SharedResources.xaml`; run alone with `--filter` (it conflicts with other tests that create the App).
- Pre-existing: ImageSharp 3.1.12 has known high-severity advisories (NU1902/NU1903) on every build — worth a version bump.

## Remaining backlog (priority order, user hasn't chosen)
1. ImageSharp security update.
2. Shop search #6 (arrow keys select suggestion too early) and #7 (price sort mixes currencies / overrides Default) — `Views/MainWindow/Map/ShopSearchControl.xaml(.cs)`.
3. Premium rollout continued: colors (543 hard-coded hex) and corner radii (47 values) screen by screen; text sizes set in C#; Mica visible in the title bar (`MainWindow.xaml` title bar border ~line 412 paints solid `AppBg`).
4. Smaller audit items: tutorial Enter overrides focused button + Escape focus (`TutorialOverlay.xaml.cs`), camera case-only ID edit rejected (`MainWindow.Camera.cs` ~line 134), notification empty-state "caught up" vs no results + sync wording, Deep Sea "Fit map" centering + No Build enable on return, Ctrl+Shift+Z undoes instead of redo (`MainWindow.Map.Interaction.cs` ~line 561), Team menu offers Promote/Kick to non-leaders, empty-plan Raid copy button, No Build tooltips unreachable, Base/Ship builder start race.
5. PR `beta` → `master` only when the user asks.

Reports/visuals for reference: `artifacts/main-ui-consistency-review.md`, `artifacts/ui-premium-research.md`, `artifacts/premium/compare-*.png`, `artifacts/premium/tickets/compare-*.png`, `artifacts/premium/community/compare-*.png`.
