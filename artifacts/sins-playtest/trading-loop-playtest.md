# Station exchange — emulator playtest

Device: `emulator-5554`, native x86_64, 1080 × 2400. Mobile scenario: seed 42, drama on, fresh state. All input below was ADB touch input to this emulator. The Android XML files are actual accessibility trees pulled from Android alongside the screenshots. No physical device commands ran.

## Development replay

- The first plain Debug APK deployed but aborted at startup with `Failed to initialize CoreCLR (80070002)`. The APK was configured for Debug deployment rather than standalone install, and Android chose ARM translation. Embedded the runtime/assemblies in the package, configured both Debug ABIs, and installed native x86_64 on the emulator. Android then rendered the board. The cold start showed the starfield while the simulation initialized.
- `trading-opening.png` / `.xml`: Day 1, cash 8997.90, protected reserve 300, Drive 100%, reputation 25. Proxima is Safer, 9 days, 84% confidence, 24/36 units. Sol asks 12.82 and the projected Proxima bid is 26.40. Landed costs and maintenance yield +61.31 (+10.71%). Alpha is Riskier, 53% confidence, 29.14 / unit and +100.54 (+16.79%). The latter is a forecast, not an offer to sell now.
- `trading-alpha` and `trading-wolf`: selected Alpha and Wolf. Wolf's 31.44 bid beat both, yet the 16-day carry produced −63.57 (−7.77%): **Riskier**, **Loss**. Full stock at Sol: 42 Provisions, 34 Ore, 30 Machine Parts. The unselected comparisons and secondary links initially had dark blue ink on the starfield; polished the quiet-button ink, reduced duplicate copy, and moved trade controls ahead of optional comparison/detail controls.
- `trading-loaded`: `buyCargo`, **Buy 24 Provisions · 307.68**. Bank 8997.90 → 8690.22, still Day 1. The loaded screen initially showed the new shelf ask, 13.07, alongside the already-paid lot. It now shows the acquisition price 12.82. The shipped quantity is 24/36.
- `trading-in-transit`: `travel`, **Leave for Proxima Centauri**. The emulator progressed to Day 9 Proxima with 24 owned units and Drive 99%. The first build briefly reported “Order not filled · underway @ Sol” even though departure succeeded. The command now uses the structured travel result when the hourly status has already changed to “underway.”
- `trading-sale`: `sellCargo`, **Sell cargo · 628.08** at 26.17 / unit. Actual arrival bank 8473.00, sale bank 9101.08, cash change since the purchase decision +103.18. The bid card and frozen receipt match; the CLI independently reconciled 8472.9956 → 9101.0756. The estimated and actual results are clearly separate; the sale was quoted before the outstanding dock levy.
- `trading-pay`: existing `depart`, **Leave today · pay 40**. Still Day 9; bank 9101.08 → 9061.08; visible result **Leave today · paid the levy 40. Cash 9101 → 9061.** The frozen sale receipt did not change.
- `trading-shifted`: browse the new market. Proxima's shelf now has 33 Provisions (original 9 plus the 24 unloaded and sold); its ask is 24.95. Alpha now takes one day with an estimated 29.14 bid and +66.29 (+10.47%). A return to Sol at its posted forecast would lose 469.64. This is a new allocation decision, not an automatic chain of contracts.
- `trading-hedged`, `trading-alpha-arrival`, `trading-hedge-settled`: `buyCargo` — **Buy 24 Provisions · 598.80** at Proxima (9061.08 → 8462.28); `hedgeWithContract` — **Lock buyer · 25.64 / unit**, which did not debit cash; `travel` — **Leave for Alpha Centauri**. Arrived Day 11 with 8430.65. `sellCargo` — **Fulfill fixed delivery · 615.36** left cash 9046.01, or −15.07 since buying the lot, matching the sale card and receipt. The locked price was lower than the original spot projection; price certainty did not make the trade profitable. Reputation rose to 36.
- `trading-charters`, `trading-charter-loaded`, `trading-parts-unlock`: used the existing `acceptSpot` / `depart` sequence, **Take Proxima Centauri** (Ore) then **Leave for Proxima Centauri · Fuel 14**. The charter board showed 9046 cash, then 8777 after lift and 9190 on arrival at Day 14. Reputation 44 unlocked Parts. The old Day 9 levy result resurfaced on this return and showed unrelated cash. The final build limits the visible levy result to its resolution day and dock without deleting the actual transaction or changing the frozen receipt.
- `trading-parts-loaded`, `trading-parts-arrived`, `trading-capella-board`: `acceptSpot` — **Take Capella**; cash 9190 → 8894 with 12 units aboard. `depart` — **Leave for Capella · Fuel 79**. Arrived at Day 56 with cash 6275, change −2916, after 3422 in lien service. Drive fell from 99% to 77%. The legacy charter's predeparture estimate (cash 6776, 39 days, 74% Drive) differed from the actual outcome; do not treat it as a guaranteed bank value. The next Parts offer was also a loss and forecast Drive 63% after 118 days. Elective Overhaul requires 28% remaining Drive; this unmodified captain run did not reach that threshold.

## Rebuilt APK replay

- `trading-final-alpha`, `trading-final-wolf`, `trading-final-loaded`: confirmed higher contrast and primary CTA placement, explicit estimated returns, **Riskier · Loss −63.57** on Wolf, and acquisition price **Paid 12.82 / unit**. This replay also briefly exposed a clickable Day 0 board (Proxima +58.43 vs. Alpha +58.54) while the first market tick was still running. The last build delays the playable board until that tick finishes.
- `trading-final-arrival`, `trading-final-sale`, `trading-final-pay`, `trading-final-shifted`: no spurious travel error. The final Day 9 sale card and the frozen receipt show the same **8997.90 → 9101.08 · Cash change +103.18**; the CLI independently records 9101.0756 before display rounding. The levy leaves 9061.08, still Day 9. **Browse the new market** is playable, and local stock and onward estimates shift as expected.
- `trading-final-alpha-arrival`, `trading-final-hedge-settled`, `trading-final-parts-unlock`: replicated the fixed buyer's 615.36 payout and −15.07 result. Returning to Proxima again advanced reputation to 44. The Day 14 screen showed the current Ore receipt and no longer repeated the Day 9 dock decision. The replay's Ore arrival bank was 9147 (Fuel 58); legacy charter cash on arrival is a planning estimate, not the later settlement transaction.

## Final signed build replay

- `trading-verified-loading` → `trading-verified-opening`: initialization no longer showed clickable Day 0 quotes. First playable view was Day 1, cash 8997.90, with Proxima +61.31 (+10.71%) versus lower-confidence Alpha +100.54 (+16.79%). `trading-verified-alpha` and `trading-verified-wolf` match the comparisons and their accessibility names, including **Riskier · Loss −63.57** on Wolf.
- `trading-verified-loaded` and `trading-verified-arrival`: `buyCargo` at 307.68 left 8690.22, with 24/36 units filled at 12.82 per unit. `travel` left for Proxima, without the previous false error. Day 9 arrival bank 8473.00 and bid 26.17.
- `trading-verified-wait`, `trading-verified-math`, `trading-verified-sale`: `step` — **Hold cargo · wait a day** kept 24 units aboard and advanced to Day 10. **Waited a day. The levy is cleared.** appeared and no levy was charged; cash 8473.00 → 8470.88 from daily costs. The bid rose to 26.40. `sellCargo` — **Sell cargo · 633.60**. Sale card and receipt both show **8997.90 → 9104.48 · Cash change +106.58**; status shows 9104.48. Gross spread 325.92 minus tolls/crew 102.63 and daily/port 116.71 reconciles to 106.58.
- `trading-verified-shifted`: **Browse the new market** returned to a playable board with 33 Provisions at 25.16 and an onward Alpha forecast of 31.01, +106.13 after modeled costs.
- After resetting the emulator game again, `trading-verified-payment-arrival`, `trading-verified-payment-sale`, and `trading-verified-payment-paid` replayed `buyCargo` → `travel` → `sellCargo` → `depart` on the same APK. The sale card and receipt again matched at **8997.90 → 9101.08 · Cash change +103.18**. **Leave today · paid the levy 40. Cash 9101 → 9061.** showed separately, and the precise displayed bank dropped from 9101.08 to 9061.08. Still Day 9, with **Browse the new market** available. The final cash gain including the levy was +63.18.

## Recorded headless evidence

- Final Debug builds both ran with `NovolisUseProjectReferences=true`: desktop 0 warnings, 0 errors; signed standalone Android 203 warnings, 0 errors (analyzers and NuGet). The complete TUnit suite passed: 62 total, 62 passed, 0 failed, 0 skipped. The test report is `artifacts/test/SinsOfACapitalismTycoon.Unit/debug/SinsOfACapitalismTycoon.Unit-windows-net11.0-report.html`. Both local NuGet/project-reference policy checks exited 0.
- Final APK: `artifacts/bin/SinsOfACapitalismTycoon.Android/debug/com.novolis.sins-Signed.apk`, SHA‑256 `7B05C87C8E280682B6B59C2944F1D916F811CB73F6FCE970194E71F2D5CD1671`. Only `emulator-5554` received the package.
- `trading-core-seed42.txt`: baseline, five periods, seed 42, quiet; zero invariant violations.
- `trading-human-seed1001.txt`: deterministic existing captain path; `travel=True haul=True remote-reject=True paid=True`.
- `trading-cli-seed42.txt`: same Proxima trade, action IDs `buyCargo`, `travel`, `sellCargo`, and `depart`. Quote 8997.90, cargo 307.68, actual sale 628.08, posted bank 9101.0756; same-day levy leaves 9061.0756. Also records the local market after sale and the shifted Alpha opportunity.

## Remaining risks

- The first slice surveys five exchanges and carries one standard lot; it has no split inventory or speculative borrowing. Charter financing and the restoration lien are still usable.
- The fixed buyer locks the price, not station solvency. Route forecasts can move with demand, transport, dwell time and operating bills. Exact bank settlement and the maintenance planning reserve are deliberately separate.
- The real Parts passage exercised lien exposure and reduced Drive to 77%, not to the existing 28% elective Overhaul threshold. No screenshot here claims that late maintenance choice was reached. Cold start on this emulator also left a noticeable initialization screen before the opening board.

## Changed files

Paths are relative to the repository root.

- `src/SinsOfACapitalismTycoon/Cli/CaptainConsole.cs`, `README.md` (under the same app directory), and `SinsOfACapitalismTycoon.Android/SinsOfACapitalismTycoon.Android.csproj`.
- App `Ui/`: `App.cs`, `CaptainBridgeModel.cs`, `MainWindow.cs`, `MainWindow.Exchange.cs`, `MobileView.cs`, `MobileView.Exchange.cs`.
- App `Universe/`: `CampaignPulse.cs`, `CampaignRunner.cs`, `CaptainBridgeService.cs`, `Commerce/EscrowPulse.cs`.
- App `Universe/Player/`: `CaptainActions.cs`, `HaulQuote.cs`, `PlayerControlState.cs`, `PlayerOrder.cs`, `PlayerOrderKind.cs`, `PlayerTrampAgent.cs`, `StationExchange.cs`.
- `tests/SinsOfACapitalismTycoon.Unit/HaulStrategyTests.cs` and `tests/SinsOfACapitalismTycoon.Unit/StationExchangeTests.cs`.
- Local design, playtest, scripts, and captures in `artifacts/sins-playtest/`. The signed APK is generated under `artifacts/bin/`; no changes were committed.
