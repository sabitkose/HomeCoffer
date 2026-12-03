# Credit cards and the CARD PAYMENTS section — design

Date: 2026-12-03 · Status: approved; aligned with the implementation plan

## Goal

Track credit card statement payments. Users define their cards on a new Debts screen (credit cards section only),
enter each month's statement there, and pay it from a new CARD PAYMENTS section of the payment tracking grid. A
card payment is not an expense (the card's purchases are already counted in EXPENSES), so the section never
enters the income/expense totals.

This is the first of four sub-projects that fill the grid's two missing sections:

1. **Credit cards and CARD PAYMENTS** (this design).
2. Personal debts and receivables (pay / collect → ASSET, DEBT AND RECEIVABLE MOVEMENTS).
3. Loans (automatic instalment item, prepayment, early payoff).
4. Asset purchases and sales.

Out of scope here: the payment method field on entries and the card's "spent with this card this period" figure
(needs that field; a separate small change), the Debts screen's summary, overdue, this-month, loans, estimated
debts, personal debts and receivables sections, debt prioritization, the dashboard, undo/redo.

## Decisions

| Topic | Decision |
|---|---|
| Where cards are defined | A new Debts screen showing only its CREDIT CARDS section for now. Later sub-projects add the other sections. |
| Navigation | The design's top screen switcher (pill segmented control): Payment tracking · Debts. Dashboard and Asset history are added when they exist. Ctrl+1 / Ctrl+2 switch screens. |
| Entering a statement | Only from the card on the Debts screen ("Update statement"). The month is preselected (see below) and can be changed to another unrealized month. |
| Scope of card rules | Full statement/payment rules: actual statement vs. estimate, partial payment with adverse deviation, below-minimum warning, carry-over into next month's plan. |
| Model | A card is its own entity; its payment cells reuse the existing cell record storage and cell rules through a shared "line" identity (item or card). See Architecture. |
| Interest rate | Optional, informational only (shown on the card; used for ordering in a later sub-project). |
| Delete vs. close | A card with no recorded payment can be deleted. Otherwise it can only be closed. Same rule as items. |

## Card

| Field | Required | Notes |
|---|---|---|
| Name | yes | trimmed, not blank |
| Currency | yes | ISO list as in the item editor; locked once the card has a recorded payment |
| Due day | yes | 1–31; in shorter months the last day of the month |
| Estimated monthly statement | yes | ≥ 0; the plan of months without an actual statement (0 for a rarely used card) |
| Current statement | yes, on creation only | ≥ 0; saved as the statement of the card's first month |
| Minimum payment (of the current statement) | no | > 0, ≤ statement |
| Statement closing day | no | 1–31; stored only (used later by "spent with this card") |
| Credit limit | no | > 0 |
| Future instalments total | no | ≥ 0; not yet on any statement |
| Interest rate | no | a percentage (decimal, such as 4,25) with a period (monthly / yearly); informational |
| Closed month | set by "Close card" | no plan after this month; closed cards leave the Debts list |

**Start month** = the budget month of the first due date on or after the day the card is created.
*Example:* created 3 December, due day 15 → December. Created 20 December → January. Past months get no rows.

## Statement

A statement belongs to one card and one budget month (the month its due date falls in): amount (≥ 0; 0 means nothing to pay) and an
optional minimum payment (> 0, ≤ amount). Entering a statement for a month that already has one replaces it.

**Preselected month in "Update statement":** the earliest month, from the current month on (and not before the
start month), whose card cell is not realized. *Example:* today 3 December, due day 15, December unpaid →
December. December paid → January.

A statement cannot be entered for a realized month (the user undoes the payment first). The dialog only offers
unrealized months from the start month up to 12 months ahead.

## Monthly plan of a card cell

For card *c* and budget month *m*:

1. No plan before the start month or after the closed month.
2. If *m* has a statement → plan = statement amount.
3. Otherwise plan = estimated monthly statement + **carry-over**, where carry-over = max(0, frozen plan of *m−1*
   − actual paid in *m−1*) if *m−1* is realized, else 0.
   - Only the next month carries the amount; later months show the plain estimate.
   - An unpaid previous month adds nothing: that cell is already overdue.
   - Carry-over is computed, never stored, so correcting the previous payment updates it.
   - When carry-over > 0 the cell carries the note "X carried over, interest not included".
   - *m−1* may be in the previous budget year (December → January): the grid loads that one record too.
4. Once the cell is realized its plan is frozen as for items (`PlannedAtRealization`).

## Cell rules for card rows

Status (planned / overdue / realized / empty) follows the item rules with the card's due day as the due date of
the month's single occurrence. Differences from items:

- **Nothing to pay:** a month whose plan is 0 (a zero statement, or a zero estimate with no carry-over) is empty, not
  planned: it is never overdue, and a payment can still be entered.
- **Adverse deviation** when actual < plan (partial payment). Paying more is not adverse.
- **Below minimum** when the month has a statement with a minimum and the actual paid is below it: red warning.
- Card cells never enter Income / Expense / Difference totals, and they have no potential amount.
- The annual total of a card row is the sum of its cells' effective amounts, as for items.
- A card row with nothing in the selected year is hidden unless "Show all" is on.

## Architecture

### Domain (`HomeCoffer.Domain`)

- `LineId` — the identity of a grid line that owns cells: wraps a `Guid`. `ItemId` and the new `CardId` convert to
  it. `CellRecord` is keyed by `LineId` instead of `ItemId` (mechanical rename; item behaviour unchanged).
- `CardEvaluator` evaluates card cells with the same status rules as items (it repeats the two-line overdue rule
  rather than splitting `CellEvaluator`). `CardCell` is its own record.
- New in `HomeCoffer.Domain/Cards/`:
  - `Card` (record; fields above), `CardId`, `Statement`.
  - `CardDraft` — validation of the card dialog, like `ItemDraft`.
  - `CardPlan` — the monthly plan rule (statement / estimate / carry-over, start and closed bounds) and the
    preselected statement month.
  - `CardCell` — status, plan, actual, deviation plus `CarryOver`, `Minimum`, `BelowMinimum`.
- `CardRows.Build` builds the CARD PAYMENTS rows next to the unchanged `PaymentGrid`; the grid's records are loaded
  from the month before the year so January sees December's carry-over. `MonthTotals` is fed item cells only
  (unchanged).

### Storage (`HomeCoffer.Data`) — schema version 2

Migration 2, in one transaction:

- `cards (id, name, currency, due_day, estimated_statement, closing_day NULL, credit_limit NULL,
  future_installments NULL, interest_rate NULL, interest_period, start_month, closed_month NULL, sort_order)`
- `card_statements (card_id REFERENCES cards, month, amount, minimum NULL, PRIMARY KEY (card_id, month))`
- `cell_records` and `sub_entries` are rebuilt with `line_id` instead of `item_id` and without the foreign key to
  `items` (SQLite cannot drop a foreign key in place): create the new tables, copy every row unchanged, drop the
  old ones, rename, recreate the index. The code keeps deleting an item's or card's records itself.

`BudgetStore` additions: `LoadCards()`, `LoadStatements(...)`, `AddCard(Card, Statement)`, `UpdateCard`,
`CloseCard(CardId, BudgetMonth)`, `DeleteCard` (refused when it has a realized cell), `SetStatement`,
`HasRealizedCells(LineId)`. Realization writes (`AddEntry`, `UndoRealization`) take a `LineId`. Each write is one
transaction with one change-log row: `CardAdded`, `CardChanged`, `CardClosed`, `CardDeleted`, `StatementSet`
(existing kinds keep their names; their payloads keep `itemId` for items, cards use `cardId`).

### App (`HomeCoffer.App`)

- `MainWindow` hosts a `ShellViewModel` with the screen switcher and the two screens.
- `DebtsViewModel` / `DebtsView`: header with "+ Add card", one box per open card showing name and interest rate,
  current statement, minimum, due date, future instalments, estimated statement, limit with usage
  (= (current statement + future instalments) / limit, only when a limit exists), the carry-over warning
  ("X of the April statement was not paid and carried over."), and actions Update statement · Edit on the card box;
  Close card / Delete in the card dialog.
- `CardEditorViewModel` (add/edit dialog) and `StatementEditorViewModel` (amount, minimum, month), overlay
  dialogs like the item editor: Esc cancels, Enter saves, Turkish decimal comma accepted, errors under fields.
- `PaymentTrackingViewModel` shows CARD PAYMENTS after EXPENSES on a grey background, with a heading note that it
  is not part of the totals. Card cells use the existing cell dialog (realize, add entry, undo) with extra lines:
  "A card payment is not an expense…", the carry-over note, "The unpaid part carries over on the card" for a
  partial payment, the red below-minimum warning, and "Open on the Debts screen". Clicking a card row header goes
  to the Debts screen (cards are not edited with the item editor).
- `DemoData` seeds one card ("Credit card" / "Kredi kartı") only into an empty database. Existing databases are migrated, never
  reset.
- All new strings in `Strings.resx` and `Strings.tr.resx`.

## Error handling

- Dialogs refuse invalid input with messages under the fields: blank name, negative statement or estimate,
  non-positive minimum or limit, day outside 1–31,
  minimum above the statement, a statement for a realized month.
- Changing a card's currency is refused once it has a recorded payment (field read-only with the item editor's
  hint).
- Deleting a card with a recorded payment is refused; the dialog offers Close instead.
- A migration that fails rolls back and leaves the database at version 1. Store errors propagate as today.

## Testing

- **Domain:** card plan per month (start/closed bounds, with and without statement, carry-over into the next month
  only, unpaid previous month, overpayment, corrected payment, statement replaces carry-over, December → January,
  due day 31 in short months); statuses and deviation direction; below-minimum; preselected statement month;
  card rows excluded from totals and hidden when empty; `CardDraft` validation. Existing item tests keep passing
  after the `LineId` change.
- **Storage:** card and statement round-trip; one change-log row per write; migration from a version-1 database
  keeps every cell record and sub-entry identical; deleting a card with payments is refused.
- **View models:** card and statement dialog validation, preselected month, CARD PAYMENTS rows in the grid, screen
  switching.
- **Manual:** a checklist for running the app (dialogs, keyboard, Esc, Turkish decimal comma, migration of the
  existing local database), as for item editing.
