# Asset snapshots (net worth history) — design

Date: 2026-12-04 · Status: approved design (snapshot table revised 2026-12-05)

## Goal

Let the household record, on a chosen date, what it owns and what it owes — a **snapshot** — and see how its net
worth changes over time in several units (the main currency, USD, EUR, GBP, grams of gold…). Balances and values are
typed in by hand; debts and receivables are filled in from the Debts data and can be corrected; exchange rates are
typed in by hand and frozen with the snapshot.

This is the first of three sub-projects of the Net Worth History screen:

1. **Snapshot core** (this design): cash and bank accounts, snapshots with balances, debts, receivables and manual
   rates, valuation units, the snapshot table.
2. Exchange rates from the internet (current rate, past closing rate, weekend note, last known rate offline).
3. Details: gold types and other metals, purity, weight unit, BTC/ETH units, rate direction setting, owner and
   liquid flags with the owner filter, the snapshot's change history tab, the snapshot reminder, export.

The dashboard needs this sub-project and comes after it. Estimated debts (Debts screen) are not implemented yet and do
not appear in snapshots.

## Decisions

| Topic | Decision |
|---|---|
| Accounts | One account list: the existing asset accounts plus two new kinds, Cash and Bank account. Every open account is counted in a snapshot. |
| Screen | The Assets tab (Ctrl+3) is renamed "Net worth history" and gets a Snapshots section above the account boxes. |
| Rates | Typed by hand, shown and entered in the main currency ("1 USD = 34.50 TRY"), stored as USD per unit, prefilled from the previous snapshot. A snapshot with a missing rate cannot be saved. |
| Units | Valuation units chosen by the household: default main currency + USD, EUR, GBP and grams of gold; any ISO currency or grams of gold can be added. |
| Metals | Every Metal account counts as grams of pure gold in this sub-project. |
| Debts and receivables | One line per loan, card, personal debt or receivable, computed as of the snapshot date, plus one overdue-payments line per currency. Lines can be corrected by hand; saved figures are frozen. |
| Current value | For Investment, Home, Car and Other, a snapshot figure counts as a value record: the account's current value is the latest of its value records and its snapshot figures. |
| Quantity check | For Metal and Currency accounts, a snapshot quantity that differs from the quantity held by trades shows a warning; it never blocks saving. |
| Storage | Normalised tables in schema version 6, additions only. |

## Main currency

There is no main currency setting today (new items default to the most used currency). This design adds one:

- Stored in `settings` under `main_currency`. When missing, it is computed as `CurrencyCatalog.DefaultFor(currencies in use)`; it is saved, with the valuation units,
  the first time a snapshot or the Units dialog is saved (opening a screen writes nothing).
- Changed in the Units dialog. Changing it changes only how rates are shown and entered; stored rates are USD-based
  and stay as they are.
- The main currency is always a valuation unit and cannot be removed from the list.

## Accounts

### New kinds

`AssetKind` gains `Cash` and `BankAccount`.

- Fields: name and currency (stored as the held currency; the cost currency equals it and is never used).
- No trades, no start position, no value records; the store refuses them.
- **Close:** the account box and the edit dialog offer "Close" with a close date (today suggested, not in the
  future). The close date may not be before the latest snapshot that counts the account. A closed cash or bank account
  moves to the closed list and can be reopened ("Reopen" removes the close date).
- **Delete:** allowed only while no snapshot counts the account; otherwise only Close is offered.
- The currency is locked once a snapshot counts the account.

Trade-based kinds keep their rules: they close by themselves when the quantity held reaches 0. In addition they cannot
be deleted once a snapshot counts them, and a change that would make a saved snapshot invalid is refused (see "Error
handling").

### Groups (subtotals)

| Subtotal | Kinds |
|---|---|
| Money assets | Cash, Bank account, Currency, Metal |
| Investments | Investment |
| Valuables | Home, Car, Other |
| Receivables | receivable lines of the snapshot |

### Who is counted

An account is eligible for a snapshot dated D when:

- Cash or bank: it has no close date, or its close date is after D.
- Trade-based: its start (start position date or first trade date) is on or before D, and it is not closed on or
  before D (close date = the date of the sale that brought the quantity to 0).

Accounts created after the last snapshot simply appear in the next one.

## Valuation units and rates

`ValuationUnit` is either an ISO currency or `GoldGram` (grams of pure gold).

- A rate is "1 unit = x USD", x > 0. USD's rate is always 1 and is never asked.
- On screen a rate is shown and entered in the main currency: "1 USD = 34.50 TRY", "1 g gold = 2,600 TRY". Stored
  value = shown value × rate of the main currency. When the main currency is USD: "1 GBP = 1.27 USD".
- **Required rates** of a snapshot: every unit used by its account lines (a cash, bank or currency account's currency;
  GoldGram for Metal; the chosen currency of a valued account), its debt and receivable lines, the valuation units and
  the main currency — USD excepted.
- **Prefill:** each rate from the latest earlier snapshot that has it; otherwise empty.

Conversion of an amount `a` in unit `u` to unit `v`: `a × rate(u) ÷ rate(v)`.

## Snapshot

| Part | Content |
|---|---|
| Date | Not in the future; at most one snapshot per date. |
| Rates | `unit → USD` for every required unit. |
| Account lines | Account and figure. Cash, Bank account, Currency: balance in the account's currency. Metal: grams. Investment, Home, Car, Other: an amount and its currency. |
| Debt and receivable lines | Side (debt / receivable), source kind, source id (nullable), name, currency, amount ≥ 0, corrected-by-hand flag. |

A bank account balance may be negative (an overdrawn account); every other account figure is ≥ 0.

### Debt and receivable lines

Computed as of the snapshot date D:

| Source | Line amount |
|---|---|
| Loan | Remaining principal: the latest principal record dated on or before D. Loans started after D or closed on or before D are left out. |
| Card | For every statement of a month up to D's budget month: statement amount minus the card payments realized on or before D, when positive; summed per card. Card spending not on a statement is unknown and not included. |
| Personal debt / receivable | Total (start amount plus increases dated on or before D) minus payments dated on or before D, when positive. Records starting after D or closed on or before D are left out. |
| Overdue payments | Per currency: the unpaid remainder of ordinary expense item cells that are overdue as of D (evaluated with D as "today"). Card, loan and personal-debt rows are not included; their own lines count them. |

Each line keeps its name, so a line stays readable after its source is deleted.

- Changing the snapshot date recomputes every line that was not corrected by hand; corrected lines keep their
  figures and their flag. "Back to computed" clears the flag and recomputes the line.
- Saved figures are frozen: later changes on the Debts screen never change a saved snapshot. Editing a saved snapshot
  does not recompute its lines unless the date changes or "Back to computed" is used.

### Prefill of a new snapshot

- Date: today.
- Account lines: the figure of the latest earlier snapshot that counts the account. An account never counted before
  gets: Metal and Currency — the quantity held by trades on D; Investment, Home, Car, Other — the latest value record
  on or before D (amount and currency), else the remaining cost in the cost currency; Cash and Bank — empty.
- Debt and receivable lines: computed (above).
- Rates: from earlier snapshots (above).

### Valuation (`SnapshotValuation`)

For each valuation unit: the four subtotals, total assets (money assets + investments + valuables + receivables),
total debt and net worth (total assets − total debt). Also the quantity warnings: for every Metal and Currency account
line, the difference from the quantity held by trades on D, when not zero.

### Current value on the account boxes

For Investment, Home, Car and Other, the current value used by the account box, the per-currency total at the top and
unrealized profit or loss is the latest by date among the account's value records and its snapshot figures (on the
same date the snapshot figure wins). Cash and bank boxes show the latest snapshot balance and its date, or "not
counted".

## Screens

### Net worth history tab (Ctrl+3)

The tab formerly named Assets ("Varlıklar") is renamed "Net worth history" ("Varlık Geçmişi").

**Snapshots section (top)**

- Buttons: "New snapshot" and "Units…".
- A unit choice above the table ("Show totals in"): the valuation units, the main currency first and chosen by default.
  The choice is not saved.
- Table: one row per snapshot, newest first. The table scrolls sideways; the Date column stays fixed on the left. See
  "Snapshot table" below for the columns.
- Opening a row (click or Enter) shows below it only what the table does not: the rates; the quantity warnings; the
  lines corrected by hand; one "Total assets · Total debt · Net worth" line per valuation unit; "Edit" and "Delete"
  (delete asks for confirmation).
- Empty: "No snapshots yet." with "Take the first snapshot".

**Snapshot table**

Columns, left to right, in five groups:

1. **Accounts** — one column per asset account counted by at least one snapshot, headed by its name, ordered as the
   account groups (Cash and bank, then Currency and Metal, Investments, Home, Car and Other) and by name within a group.
2. **Receivables** — one column per receivable line.
3. **Debts** — one column per loan, card and personal debt line and one per overdue-payments currency, in the order the
   lines are computed (loans, cards, personal debts, overdue).
4. **Per-currency totals** — one column per unit held by the money accounts (Cash, Bank account, Currency, Metal) of any
   snapshot: "TRY total", "GBP total", "g gold total". A cell is the sum of that snapshot's money-account figures in that
   unit, not converted and with no debt taken off. Investments, valuables and receivables are not included.
5. **Totals** — "Total assets", "Total debt" and "Net worth" in the chosen unit (as in "Valuation").

- Cells of groups 1–3 show the figure in its own unit, not converted ("1,500 GBP", "40 g", "2,450,000 TRY"); a line
  corrected by hand carries a small "✎".
- A column is identified by the account, or by the line's source kind, source id and currency (overdue lines: by
  currency); its header is the name in the newest snapshot that has it. Accounts and lines whose source was closed or
  deleted keep their column.
- A cell whose snapshot does not count the account or have the line shows "—"; so does a group 4 cell with no figure in
  that unit, and a group 5 cell when the snapshot has no rate for the chosen unit.

**Accounts section (below)** — the existing account boxes, with a new first group "Cash and bank". Their boxes show
the latest snapshot balance and date (or "not counted") and offer "Edit" and "Close". The closed list includes closed
cash and bank accounts with their close date; clicking one opens its edit dialog, which offers "Reopen".

### Snapshot dialog

One dialog for new and edit, larger than the others and scrolling inside.

1. **Date** (today suggested). Changing it refreshes the eligible accounts (new ones get prefilled figures; figures
   already typed are kept for accounts that stay eligible), the computed debt lines and the required rates.
2. **Accounts**, grouped as the subtotals; one field per account (balance, grams or amount); valued kinds also have a
   currency choice. A quantity warning shows under the field ("Trades say 25 g, this snapshot says 30 g").
3. **Debts** and **Receivables**: the lines with their amounts; a corrected line shows "corrected by hand" and
   "↺ Back to computed".
4. **Rates**: one field per required unit, "1 USD = [34.50] TRY". An empty field shows "Rate required".
5. **Footer:** live net worth preview in the valuation units, "Save", "Cancel".

Like the other dialogs: Esc cancels, Enter saves, Turkish decimal comma (shared `InputNumber` rules), errors under the
fields, store refusal reasons under the form.

### Units dialog

The main currency (a currency choice) and the list of valuation units: each can be removed except the main currency;
"Add" offers every ISO currency and "grams of gold". Saved for the whole household.

### Account dialog

Kinds gain "Cash" and "Bank account"; for them only name and currency are shown. The currency is locked once a
snapshot counts the account; "Delete" is replaced by "Close" (or "Reopen") once a snapshot counts it.

### Demo data

Only into an empty database (as before): a "Wallet" / "Cüzdan" cash account and a "Bank account" / "Banka hesabı",
both TRY, and two snapshots — on the first day of last month and of this month — counting the demo accounts, with
computed debt lines and fictional rates. An existing database gets nothing.

## Architecture

### Domain (`HomeCoffer.Domain/Snapshots/`, plus changes in `Assets/`)

- `AssetKind.Cash`, `AssetKind.BankAccount`; `Asset` gains `CloseDate` (cash and bank only).
- `ValuationUnit`, `RateTable` (USD per unit; conversion; display ↔ stored using the main currency).
- `Snapshot`, `SnapshotAccountLine`, `SnapshotDebtLine` (`DebtSide`, `DebtSource`).
- `SnapshotDebts` — computes the debt and receivable lines as of a date from loans, cards, personal debts and items.
- `SnapshotPrefill` — the figures and rates of a new snapshot.
- `SnapshotValuation` — subtotals, totals, net worth per unit; quantity warnings.
- `SnapshotTable` — the table's columns across snapshots (accounts, receivables, debts, per-currency totals) and each
  snapshot's cells.
- `SnapshotRules` — subtotals, units, which accounts a snapshot dated D counts, quantity on a date, snapshot figures as value records and balances, quantity warnings.
- `SnapshotChecks` — the rules every saved snapshot keeps (`SnapshotProblem`), run by both the dialog and the store; the dialog parses its own fields.
- `AssetPosition` (or its caller) takes snapshot figures into account for the current value.

### Storage (`HomeCoffer.Data`) — schema version 6

Migration 6 only adds; existing rows are untouched.

- `asset_accounts` gains `close_date NULL`.
- `snapshots (id, date UNIQUE)`
- `snapshot_rates (snapshot_id REFERENCES snapshots ON DELETE CASCADE, unit, usd_per_unit, PRIMARY KEY (snapshot_id, unit))`
- `snapshot_accounts (snapshot_id REFERENCES snapshots ON DELETE CASCADE, account_id REFERENCES asset_accounts, amount, currency NULL, PRIMARY KEY (snapshot_id, account_id))`
- `snapshot_lines (id, snapshot_id REFERENCES snapshots ON DELETE CASCADE, side, source_kind, source_id NULL, name, currency, amount, corrected, seq)`
- `settings` keys `main_currency` and `valuation_units`.

`BudgetStore` additions: `LoadSnapshots()`, `AddSnapshot`, `UpdateSnapshot`, `DeleteSnapshot`, `CloseAsset`,
`ReopenAsset`, `MainCurrency`, `ValuationUnits`, `SaveUnitSettings` (one `SettingsChanged` row), `CountDates`, `IsCounted`. Every write is one
transaction with one change-log row (`SnapshotAdded`, `SnapshotChanged`, `SnapshotDeleted`, `AssetClosed`,
`AssetReopened`, `SettingsChanged`) and re-checks the rules, refusing with a `SnapshotRefusedException` (or the
existing `AssetRefusedException` for account writes) that carries the reason. `IsEmpty` also counts snapshots.

### App (`HomeCoffer.App`)

- The Assets tab is renamed; `AssetsViewModel` gains the snapshots section (`SnapshotRowViewModel`,
  `SnapshotDetailsViewModel`) and the cash and bank group.
- New `SnapshotEditorViewModel`, `UnitsEditorViewModel`; `AssetEditorViewModel` gains the new kinds, Close and Reopen.
- `DemoData` seeds the accounts and snapshots above.
- All new strings in `Strings.resx` and `Strings.tr.resx`.

## Error handling

Dialogs and the store check the same rules; the store's refusal reason is shown under the form.

- A snapshot dated in the future, or on a date that already has one.
- A missing rate for a required unit, or a rate ≤ 0.
- An account figure < 0 (except a bank account), a debt or receivable amount < 0.
- An account line for an account not eligible on the snapshot date.
- Deleting an account that a snapshot counts.
- Closing a cash or bank account before the latest snapshot that counts it.
- An account change that would invalidate a saved snapshot (for example changing the currency of a counted cash
  account, or a trade change that moves the account's start after a snapshot that counts it).
- Trades, start positions or value records on a cash or bank account.
- A failing migration rolls back and leaves the database at version 5.

## Testing

- **Domain:** conversion through USD, grams of gold, main currency USD, display ↔ stored rates; subtotals, totals and
  net worth; required units; debt lines as of a date (remaining principal, statement remainders, personal debt and
  receivable remainders, overdue expense items, closed and not-yet-started sources); corrected lines kept on date
  change and "back to computed"; prefill (previous snapshot, first count by kind, rates); quantity warnings;
  eligibility; current value merging snapshot figures; draft validation.
- **Storage:** round-trip of snapshots, rates, lines and settings; migration from version 5 keeps every row; cascade
  on snapshot delete; one change-log row per write; refused writes with their reasons; delete and close rules.
- **View models:** table columns (order, identity across snapshots, headers from the newest snapshot, "—" cells,
  per-currency totals of money accounts only, totals in the chosen unit and switching the unit), opened details and
  empty state; snapshot dialog (defaults, date change refresh, correction
  and back to computed, missing rate, preview); units dialog; cash and bank boxes, close and reopen; tab name and
  Ctrl+3.
- **Manual:** a checklist for running the app (back up the database first: the first start migrates it to
  version 6).

## Decisions made while planning

- The store requires a rate for every unit the snapshot's figures use; the dialog also asks for the valuation units and the
  main currency. An older snapshot without a rate for a unit added later shows "—" in that column.
- A card's line is its latest statement of a month up to the snapshot's month, minus the payments of that month dated on
  or before the snapshot (a later statement already includes an unpaid earlier one).
- The overdue-payments lines cover the expense item cells of the snapshot date's budget year.
- A personal debt or receivable counts from its start month (it has no start date). Lines that compute to 0 are left out.
- A cash or bank account's close date must be after the latest snapshot that counts it.
- The balances of open cash and bank accounts (latest snapshot) join the per-currency total at the top of the screen.
- A trade-based account's kind and held currency also lock once a snapshot counts it.
- Rates shown in the main currency are rounded to 8 decimals.
- The Close dialog returns to the screen, also when opened from the account dialog.
- Editing a saved snapshot shows the accounts it counts with their saved figures; an account eligible on its date that it
  does not count gets an empty, optional field, and left empty it stays uncounted.
- An expense cell with any payment dated on or before the snapshot date is not counted as overdue (as realized cells are
  treated elsewhere); only cells with no payment add to the overdue lines.
- Quantity warnings in a snapshot's details are computed from the current trades, so they can change when trades change
  later.
- Snapshot table (2026-12-05): account columns follow the screen's group order (cash and bank, metals, currencies,
  investments, home and car, other). Within a debt source, and among receivables, columns come in order of first
  appearance, newest snapshot first. Per-currency total columns: main currency first, then currencies by code, grams of
  gold last. Overdue columns are headed "Overdue payments (TRY)". Cells are 150 wide with the full text as a tooltip.
  In the opened row the per-unit totals read "Total assets … · Total debt … · Net worth …", one line per unit, the main
  currency first; corrected lines are listed under "Corrected by hand". The "Show totals in" choice survives a refresh
  while the unit is still a valuation unit, else it goes back to the main currency.

## Out of scope

Rates from the internet (sub-project 2); gold types, other metals, purity, weight unit, BTC/ETH units, rate direction
setting, owner and liquid flags, owner filter, change history tab, reminder, export (sub-project 3); the dashboard;
estimated debts.
