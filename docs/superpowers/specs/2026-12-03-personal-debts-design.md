# Personal debts and receivables — design

Date: 2026-12-03 · Status: approved; implemented (see "Changes during implementation")

## Goal

Track money owed to and by people outside any bank: a debt to a relative, money lent to a friend. Users define
them on the Debts screen, pay or collect from there or from a new ASSET, DEBT AND RECEIVABLE MOVEMENTS section of
the payment tracking grid, and always see what is left. Paying a debt is not an expense and collecting a
receivable is not income, so the section never enters the income/expense totals.

This is the second of four sub-projects that fill the grid's missing sections:

1. Credit cards and CARD PAYMENTS (done).
2. **Personal debts and receivables** (this design).
3. Loans (automatic instalment item, prepayment, early payoff) — later, in the same movements section.
4. Asset purchases and sales — later, in the same movements section.

Out of scope here: the Debts screen's summary, overdue, this-month, loans and estimated-debt sections, total debt,
debt prioritization (avalanche / snowball ordering), the asset history count, the dashboard.

## Decisions

| Topic | Decision |
|---|---|
| Scope | Personal debts and receivables together; one model with a direction. |
| Payment plan | Optional monthly amount with a payment day; the plan never exceeds what is left. |
| Where payments are entered | Both: "Pay" / "Collect" on the Debts screen, and the cell dialog (plus Space quick-realize) in the grid. Both show the same cell record. |
| Paid off | When nothing is left the debt is closed: it leaves the Debts list and its plan stops. A payment above what is left is refused. Undoing a payment or adding to the debt reopens it. |
| Borrowing / lending more | "Add to debt" / "Add to receivable" raises the total and what is left. Not shown in the grid (borrowed money is not income). |
| Grid layout | Two subgroups, "Personal debt payments" and "Receivable collections", one row per debt / receivable, unsigned amounts. |
| Model | A personal debt is its own entity; its cells reuse the existing cell record storage through `LineId`, as cards do. |

## Personal debt / receivable

One record with a **direction**: `Debt` (I owe) or `Receivable` (I am owed). Fields:

| Field | Required | Notes |
|---|---|---|
| Person ("To" for a debt, "From" for a receivable) | yes | trimmed, not blank |
| Currency | yes | ISO list as in the item editor; locked once it has a recorded payment |
| Total amount | yes | > 0; the amount originally borrowed / lent |
| Remaining at start | yes | > 0, ≤ total; what is left on the day it is entered |
| Monthly payment and payment day | no | given together: amount > 0, day 1–31 (last day of shorter months) |
| Due date | no | a single repayment date |
| Interest rate | no | a percentage with a period (monthly / yearly), informational only, as for cards |
| Note | no | free text |

**Start month** = the budget month of the first payment day on or after the day the record is created; without a
payment day, the month it is created in. Past months get no plan.

**Increases.** "Add to debt" / "Add to receivable" stores an increase (date, amount > 0). The total and what is
left both grow by it. Increases are listed in the edit dialog and can be deleted (a mistake) unless that would make
what is left negative.

**Left** (never stored) = remaining at start + sum of increases − sum of all recorded payments. A payment that would
make it negative is refused; so is an edit of "remaining at start" or the deletion of an increase that would.

**Closed** when left = 0: the record leaves the Debts list, its plan stops, its past payments stay in the grid.
Undoing a payment or adding an increase reopens it.

## Monthly plan

For record *d* and budget month *m*:

1. A realized month keeps the plan frozen when it was realized (`PlannedAtRealization`), as for items and cards.
2. **With a monthly payment:** walk the unrealized months from the start month in order. Each takes
   min(monthly amount, what is still unassigned of *left*). Months before the start month and months after the
   amount runs out have no plan.
   - *Example:* left 12,000, monthly 5,000 → 5,000, 5,000, 2,000, then nothing.
   - Overdue (unrealized past) months take their share first: that money is still owed.
   - A partial payment does not carry over to the next month as with cards; *left* simply stays larger and the
     plan runs one month longer.
3. **Without a monthly payment but with a due date:** the month the due date falls in plans all of *left* (if that
   month is unrealized and not before the start month).
4. **Neither:** no plan; the cells only show payments made.
5. Closed (left = 0): no plan in any unrealized month.

The due date of a month's single occurrence is the payment day in that month (with a monthly payment) or the due
date (in its month).

## Cell rules

Status (planned / overdue / realized / empty) follows the card rules with the due date above:

- Overdue once the due date has passed or the month has ended; planned before that.
- **Adverse deviation** when actual < plan (paid or collected less than planned): amber icon. More is not adverse.
- A month with no plan and no payment is empty. A payment can still be entered in any month.
- The cells never enter Income / Expense / Difference totals and have no potential amount.
- A row's annual total is the sum of its cells' effective amounts.
- A row with nothing in the selected year is hidden unless "Show all" is on; the section is hidden when it has no
  rows.

## Screens

### Debts screen

Below CREDIT CARDS: **PERSONAL DEBTS** ("+ Add debt") and **RECEIVABLES** ("+ Add receivable"). One box per open
record:

- person and interest rate (if any);
- left / total with a progress bar ("15,000 left of 20,000");
- the plan ("5,000 monthly · next 15 January") or the due date;
- a red warning with the overdue amount, if any planned month is overdue;
- the note;
- actions: Pay / Collect · Add to debt / Add to receivable · Edit.

An empty section says "No personal debts" / "No receivables".

### Dialogs

Overlay dialogs like the card dialogs: Esc cancels, Enter saves, Turkish decimal comma accepted (with the shared
`InputNumber` rules), errors under the fields.

- **Debt / receivable dialog** (add / edit): the fields above. Currency read-only with the item editor's hint once a
  payment exists. Without payments the record can be deleted here (confirmed). When editing, the increases are
  listed, each with a delete button.
- **Pay / Collect:** amount and date. The amount is suggested as the plan of the earliest planned month (else
  *left*); the date is today. The payment goes into the cell of the budget month the date falls in. An amount above
  *left* is refused ("2,000 left; more cannot be entered").
- **Add to debt / Add to receivable:** amount and date.

### Payment tracking

Below CARD PAYMENTS: **ASSET, DEBT AND RECEIVABLE MOVEMENTS** on a grey heading with the note "Not included in the
totals", with subgroups **Personal debt payments** and **Receivable collections**, one row per record.

- The cell dialog works like the card cell dialog: realize the plan, add an entry, undo; plus the amount left and
  "Open on the Debts screen". An entry above *left* is refused with the same message.
- Space quick-realizes the plan. Clicking a row header switches to the Debts screen.
- Switching screens refreshes the other screen, as for cards.

## Architecture

### Domain (`HomeCoffer.Domain/Debts/`)

- `PersonalDebtId` (converts to `LineId`), `DebtDirection { Debt, Receivable }`, `PersonalDebt` (record; fields
  above; `InterestPeriod` reused from cards), `DebtIncrease (Id, Debt, Date, Amount)`.
- `DebtPlan` — *left*, the monthly plan (allocation walk, due date, start month), the due date of a month, the
  earliest planned month.
- `DebtEvaluator` / `DebtCell` — cell status, plan, actual, adverse deviation.
- `DebtRows` — builds the two subgroups' rows for a year (records loaded from the start of the walk).
- `DebtDraft` — validation of the dialog, like `CardDraft`.

### Storage (`HomeCoffer.Data`) — schema version 3

Migration 3 only adds tables; existing tables and rows are untouched.

- `personal_debts (id, direction, counterparty, currency, total, start_remaining, monthly_amount NULL,
  payment_day NULL, due_date NULL, interest_rate NULL, interest_period, note NULL, start_month, sort_order)`
- `debt_increases (id, debt_id REFERENCES personal_debts ON DELETE CASCADE, date, amount)`
- Record reads join the line currency from `personal_debts` too.

`BudgetStore` additions: `LoadDebts()`, `LoadDebt`, `LoadIncreases`, `LeftOf`, `AddDebt`, `UpdateDebt` (keeps the
start month; refuses a currency change once a payment exists and a start remaining below what was paid),
`DeleteDebt` (refused when it has a recorded payment), `AddDebtIncrease`, `DeleteDebtIncrease` (refused when *left*
would go negative). `AddEntry` refuses an entry above *left* on a personal debt line and freezes the debt plan.
Each write is one transaction with one change-log row: `DebtAdded`, `DebtChanged`, `DebtDeleted`,
`DebtIncreaseAdded`, `DebtIncreaseDeleted`; entry and undo payloads use `debtId` for these lines.

### App (`HomeCoffer.App`)

- `DebtsViewModel` gains the two sections; new `PersonalDebtBoxViewModel`, `PersonalDebtEditorViewModel`,
  `DebtPaymentEditorViewModel`, `DebtIncreaseEditorViewModel`, with views in `DebtsView`.
- `PaymentTrackingViewModel` adds the movements section after CARD PAYMENTS; new `DebtCellDetailsViewModel`.
- `DemoData` seeds, only into an empty database, one personal debt ("Brother" / "Kardeşim", monthly plan, some
  payments) and one receivable ("Friend" / "Arkadaşım", due date). An empty database means no items, no cards and
  no personal debts.
- All new strings in `Strings.resx` and `Strings.tr.resx`.

## Error handling

- Dialogs refuse invalid input with messages under the fields: blank person, non-positive total, start remaining
  ≤ 0 or above the total, a monthly amount without a payment day (or the reverse), day outside 1–31, negative
  interest, an amount above *left*.
- The store re-checks *left* on every payment, increase deletion and edit, and refuses with
  `InvalidOperationException`; dialogs show the message under the form.
- A migration that fails rolls back and leaves the database at version 2.

## Testing

- **Domain:** *left* with increases and payments; plan allocation (12,000 / 5,000 → 5,000, 5,000, 2,000), overdue
  months first, a partial payment extending the plan, frozen plans of realized months, due-date-only and no-plan
  records, start month, closed and reopened; statuses and deviation direction; rows hidden when empty and excluded
  from totals; `DebtDraft` validation.
- **Storage:** round-trip of debts and increases; one change-log row per write; migration from version 2 keeps every
  row; payment above *left* refused; delete refused with payments; increase deletion refused when *left* would go
  negative.
- **View models:** boxes, dialogs (validation, suggested amount, refusal above *left*), the movements section in the
  grid, quick-realize, screen refresh in both directions.
- **Manual:** a checklist for running the app (back up the database first: the first start migrates it to
  version 3).

## Changes during implementation

- In Turkish the increase actions are "Borcu artır" / "Alacağı artır", and the add buttons "+ Kişisel borç ekle" /
  "+ Alacak ekle", so increasing a debt cannot be confused with adding a new one. English is unchanged.
- "Remaining at start" may be left blank in the dialog: it then equals the total.
- Changing the monthly amount or the payment day of an existing record starts its plan again from the next payment
  day (the start month is recomputed); other edits keep the start month. `UpdateDebt` stores the start month it is
  given.
- The store exposes `LoadDebtState(id)` / `LoadDebtStates()` (a `DebtState` carries the total, what is left, what was
  paid and the realized cells) instead of a separate `LeftOf`.
- Cards and personal debts share one due-day rule (`DueDays`, in Scheduling).
- `AddEntry` refuses an amount of zero or less on a personal debt line; a refund is entered by undoing the payment.
- The grid row of a record shows what is left under its name; the Pay / Collect dialog says which month the payment is
  recorded in.
- A closed record leaves the Debts list, so it cannot be increased or edited from the UI afterwards; only undoing a payment in the grid reopens it. Lending again to the same person is a new record.
