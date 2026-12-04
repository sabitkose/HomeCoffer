# Loans — design

Date: 2026-12-03 · Status: implemented

## Goal

Track bank loans (a mortgage, a car or student loan, a buy-now-pay-later plan). Users define a loan on the Debts
screen from its state today; its instalments appear as planned expenses in the payment tracking grid and count in
the totals, because an instalment contains interest and is a real monthly cost. Prepayments and early payoff are
principal only, not expenses: they appear in the ASSET, DEBT AND RECEIVABLE MOVEMENTS section, outside the totals.

The app never computes interest or principal. The remaining principal is what the user reads from the bank.

This is the third of four sub-projects that fill the grid's missing sections:

1. Credit cards and CARD PAYMENTS (done).
2. Personal debts and receivables (done, PR #5).
3. **Loans** (this design).
4. Asset purchases and sales — later; linking a loan to an asset comes with it.

Out of scope here: linking a loan to an asset, the Debts screen's summary, overdue, this-month and estimated-debt
sections, total debt, "all loans end on" in the summary, debt prioritization, the asset history count, the
dashboard.

## Decisions

| Topic | Decision |
|---|---|
| Scope | Definition, automatic instalment line, principal updates (also from an instalment), prepayment, early payoff, grace period, dated instalment changes, weekly / biweekly instalments, informational interest rate, end date. No asset link. |
| Instalment line | A loan-owned line (like cards), not an item: its plan comes from the loan. Shown in EXPENSES under an automatic "Loans" heading, counted in the totals. |
| Plan model | A list of dated plan segments: "from this instalment on, amount A, frequency P, N instalments". |
| Natural end | When the last planned instalment is realized the loan closes by itself; undoing that instalment reopens it. |
| Closed loans | Leave the active list; a collapsed "Closed loans (n)" row at the bottom of the section shows them. |
| Frequencies | Monthly, biweekly, weekly. |
| Principal | Every update is kept with its date; the latest is shown. |
| Prepayment / payoff entry | Only from the Debts screen. The grid's movements row shows them and can undo them. |

## Loan

| Field | Required | Notes |
|---|---|---|
| Name | yes | trimmed, not blank, e.g. "Home loan" |
| Currency | yes | ISO list as in the item editor; locked once an instalment is realized |
| Interest rate | no | a percentage with a period (monthly / yearly), informational only; `InterestPeriod` reused from cards |
| Original amount | no | informational |
| Total number of instalments | no | informational; when given, progress is shown ("61/120") |
| Note | no | free text |

When a loan is added the dialog also asks for its state today, which becomes the first plan segment and the first
principal record:

| Field | Required | Notes |
|---|---|---|
| Remaining principal | yes | > 0 |
| Instalment amount | yes | > 0 |
| Remaining instalments | yes | ≥ 1 |
| Frequency | yes | monthly / biweekly / weekly |
| Next instalment | yes | monthly: payment day (1–31) and the month of the next instalment; weekly / biweekly: the date of the next instalment. May lie far ahead (grace period). |

Past instalments are never created: months before the next instalment get no plan.

## Plan segments

A segment is (start, frequency, payment day for monthly, amount, count, source). Sources: `Initial`, `Change`,
`Prepayment` (linked to that payment).

- A segment produces *count* instalments from its start: monthly on the payment day of each month (the last day of
  shorter months, never moved off weekends; the due-date rule of items and cards), weekly / biweekly every 7 / 14
  days from the start date.
- Segments are ordered by start. A segment ends where the next one starts: instalments of the earlier segment dated
  on or after the next segment's start are dropped.
- The plan of a budget month is the sum of the instalments due in it. A realized month keeps the plan frozen when it
  was realized (`PlannedAtRealization`), as for items.
- *Example:* from January 60 × 25,000. A prepayment in March with "shorten the term" and 48 left adds a segment from
  the April instalment: 48 × 25,000. January–March come from the first segment, April on from the second.

**Instalment change** ("from this instalment on, amount X") adds a `Change` segment starting at a chosen future
planned instalment. Its count defaults to the instalments the current plan still has from that date; the user may
change it. Its frequency and payment day are the current segment's.

**End date** = the date of the last instalment the plan produces ("ends June 2031"). It is shown on the Debts
screen; there is none for a closed loan.

## Principal

The remaining principal is a list of dated records; the latest (by date, then by entry order) is the current one.
Sources: `Initial`, `Manual` ("Update principal" or the edit dialog), `Instalment` (the optional field of the
instalment cell dialog), `Prepayment` and `Payoff` (linked to that payment). Manual and instalment records can be
deleted in the edit dialog; the others go away only when their payment is undone. The initial record cannot be
deleted.

## Prepayment and early payoff

Stored as loan payments (kind, date, amount), not as cell records.

- **Prepayment:** amount (> 0, below the current principal) and date, then "Shorten the term" (new remaining count)
  or "Lower the instalment" (new amount), each defaulting to the current value. It adds:
  - a `Prepayment` principal record, prefilled with current principal − amount and editable;
  - a `Prepayment` segment from the first planned instalment after the payment date, with the current frequency
    and payment day and the chosen count / amount.

  An amount equal to or above the principal is refused with "This amount pays off the loan; use Pay off the loan".
- **Early payoff:** amount (> 0) and date. It adds a `Payoff` principal record of 0. The plan stops: instalments
  dated after the payoff date are dropped. The loan is closed.
- **Undo** (from the grid's movements cell dialog) deletes the payment together with its linked segment and
  principal record. Undoing a payoff reopens the loan.
- At most one payoff per loan; a prepayment or plan change on a closed loan is refused.

## Closed

A loan is closed when it has a payoff, or when its plan has at least one instalment and every planned instalment's
month is realized. Closed is computed, never stored. Undoing the payoff or the last instalment reopens the loan.

## Cell rules

**Instalment line.** Status, deviation and quick-realize follow the item rules with the plan above: planned before
the due date, overdue once the due date has passed or the month has ended, adverse deviation when paid less than
planned, a payment can be entered in any month, realized cells keep their frozen plan. The cells enter Income /
Expense / Difference totals as expenses. A row with nothing in the year is hidden unless "Show all" is on.

**Movements line.** One cell per month: the sum of that month's prepayments and payoff. Realized when there is one,
else empty; never planned. Not in the totals.

## Screens

### Debts screen

A **LOANS** section above CREDIT CARDS with "+ Add loan". One box per open loan:

- name and interest rate (if any);
- remaining principal and when it was updated ("1,187,000 · updated 10 January");
- instalment, next instalment and end ("25,000 · next 10 February · ends June 2031");
- progress if the total number of instalments is given ("61/120" with a bar): total − remaining planned
  instalments, so it moves as instalments are realized;
- a red warning with the overdue amount, if any instalment month is overdue;
- the note;
- actions: Update principal · Prepay · Change instalment · Pay off the loan · Edit.

An empty section says "No loans". Below the boxes a collapsed **"Closed loans (n)"** row; expanded, it lists each
closed loan with its name, the date it closed and how (paid off / last instalment), and opens only the edit dialog.

### Dialogs

Overlay dialogs like the card and personal debt dialogs: Esc cancels, Enter saves, Turkish decimal comma accepted
(shared `InputNumber` rules), errors under the fields.

- **Add / edit loan:** the fields above. While no instalment is realized, the state-today fields can still be
  corrected (they rewrite the initial segment and the initial principal record). Afterwards the plan changes only
  through Change instalment and Prepay. Currency read-only with the item editor's hint once an instalment is
  realized. Editing lists the plan segments and the principal records: the latest `Change` segment and `Manual` /
  `Instalment` principal records can be deleted. A loan with no realized instalment and no payment can be deleted
  (confirmed).
- **Update principal:** amount (≥ 0) and date (today suggested).
- **Prepay:** as above.
- **Change instalment:** from which instalment (a list of the next planned instalments), new amount, optional new
  remaining count.
- **Pay off the loan:** amount and date (today suggested).

### Payment tracking

- **EXPENSES › Loans:** an automatic heading at the end of EXPENSES, one per currency that has a visible loan row
  ("Loans" / "Loans (USD)" when there is more than one currency), one row per loan. It is not a stored group and
  cannot be edited or reordered. The cell dialog is the item cell dialog (realize the plan, add an entry, undo) plus
  an optional **"Current remaining principal"** field: when filled, an `Instalment` principal record is added with the
  entry's date. Space quick-realizes the plan. Clicking a row header switches to the Debts screen.
- **ASSET, DEBT AND RECEIVABLE MOVEMENTS › Loan prepayments and payoffs:** a subgroup after the personal debt
  subgroups, one row per loan. The cell dialog lists that month's payments with their kind, can undo each, and has
  "Open on the Debts screen". Space does nothing on this row.
- Switching screens refreshes the other screen, as for cards and personal debts.

## Architecture

### Domain (`HomeCoffer.Domain/Loans/`)

- `LoanId` (converts to `LineId` for the instalment line), `Loan` (record; fields above), `LoanFrequency
  { Monthly, Biweekly, Weekly }`, `PlanSegment`, `SegmentSource`, `PrincipalRecord`, `PrincipalSource`,
  `LoanPayment`, `LoanPaymentKind { Prepayment, Payoff }`.
- `LoanPlan` — instalments from the segments (cut by later segments and by a payoff), the plan of a month, the next
  planned instalments, end date, closed, progress, current principal.
- `LoanEvaluator` / `LoanCell` — instalment cell status, plan, actual, deviation (reusing the item cell rules).
- `LoanRows` — the "Loans" headings per currency with their rows, and the movements subgroup's rows.
- `LoanDraft`, `PrepaymentDraft`, `PlanChangeDraft` — dialog validation, like `CardDraft` / `DebtDraft`.
- `PaymentGrid` totals take the loan instalment cells into account.

The movements row needs its own `LineId` only for the UI; its cells are built from loan payments, so no cell record
uses it.

### Storage (`HomeCoffer.Data`) — schema version 4

Migration 4 only adds tables; existing tables and rows are untouched.

- `loans (id, name, currency, interest_rate NULL, interest_period, original_amount NULL, total_instalments NULL,
  note NULL, sort_order)`
- `loan_segments (id, loan_id REFERENCES loans ON DELETE CASCADE, frequency, start_date, payment_day NULL, amount,
  count, source, payment_id NULL REFERENCES loan_payments ON DELETE CASCADE, seq)`
- `loan_principals (id, loan_id REFERENCES loans ON DELETE CASCADE, date, amount, source, payment_id NULL
  REFERENCES loan_payments ON DELETE CASCADE, seq)`
- `loan_payments (id, loan_id REFERENCES loans ON DELETE CASCADE, kind, date, amount)`
- Instalment cells use the existing cell record tables with the loan's id as the line; record reads join the line
  currency from `loans` too.

`BudgetStore` additions: `LoadLoans()`, `LoadLoanState(id)` / `LoadLoanStates()` (segments, principal records,
payments, realized instalment cells), `AddLoan`, `UpdateLoan` (state-today fields only while no instalment is
realized; currency locked after), `DeleteLoan` (refused with a realized instalment or a payment), `SetPrincipal`,
`DeletePrincipal`, `ChangeInstalment`, `DeletePlanChange`, `Prepay`, `PayOff`, `UndoLoanPayment`. `AddEntry`
freezes the loan plan for instalment lines and accepts the optional principal. Each write is one transaction with one
change-log row: `LoanAdded`, `LoanChanged`, `LoanDeleted`, `LoanPlanChanged`, `LoanPrincipalSet`,
`LoanPaymentAdded`, `LoanPaymentUndone`.

### App (`HomeCoffer.App`)

- `DebtsViewModel` gains the LOANS section; new `LoanBoxViewModel`, `LoanEditorViewModel`,
  `PrincipalEditorViewModel`, `PrepaymentEditorViewModel`, `PlanChangeEditorViewModel`, `PayoffEditorViewModel`,
  with views in `DebtsView`.
- `PaymentTrackingViewModel` adds the Loans headings to EXPENSES and the loan subgroup to the movements section;
  new `LoanCellDetailsViewModel` (instalment, with the principal field) and `LoanMovementDetailsViewModel`.
- `DemoData` seeds, only into an empty database, one loan ("Home loan" / "Konut kredisi", TRY, monthly, a few
  instalments paid, one principal update). An empty database means no items, cards, personal debts or loans.
- All new strings in `Strings.resx` and `Strings.tr.resx`.

## Error handling

- Dialogs refuse invalid input with messages under the fields: blank name, amounts ≤ 0 (principal update: < 0),
  remaining instalments < 1, day outside 1–31, negative interest, a prepayment at or above the principal, a plan
  change from a past or realized instalment, a payment or plan change on a closed loan.
- The store re-checks the same rules and refuses with `InvalidOperationException`; dialogs show the message under
  the form.
- A migration that fails rolls back and leaves the database at version 3.

## Testing

- **Domain:** instalments of monthly (short months, day 31), biweekly and weekly segments; grace period; segment
  hand-over after a change and a prepayment; payoff cutting the plan; natural close and reopen; end date; progress;
  current principal ordering; cell statuses and deviation; instalment cells in the totals, movement cells out of
  them; Loans headings per currency; hidden rows; draft validation.
- **Storage:** round-trip of loans, segments, principal records and payments; migration from version 3 keeps every
  row; undo removes the linked segment and principal record; one change-log row per write; refused writes.
- **View models:** boxes, dialogs (validation, defaults, refusals), closed loans list, both grid rows, the principal
  field of the instalment dialog, quick-realize, screen refresh in both directions.
- **Manual:** a checklist for running the app (back up the database first: the first start migrates it to
  version 4).

## Implementation notes

Agreed while planning:

- A new segment (plan change or prepayment) starts on or after the latest segment's start; segments with the same
  start keep the order they were added in, so the later one replaces the earlier from there. A prepayment whose
  first instalment after the payment date comes before the latest segment's start is refused ("delete the later
  plan change first").
- The state-today fields can be corrected while the loan has no realized instalment, no payment and no plan change.
  The currency also locks once there is a principal update.
- The instalment cell dialog saves the optional principal as a separate `SetPrincipal` write after the entry.
- Extra change-log kinds: `LoanPlanChangeDeleted`, `LoanPrincipalDeleted`.
- For a monthly loan the dialog asks for the date of the next instalment; the payment day is optional and defaults
  to that date's day.
- Loan instalment cells reuse `CellView` (kind Expense, the loan id as the row id); `PaymentGrid.Build` takes them as
  extra expense lines for the totals.

Agreed in the final review:

- A prepayment's segment starts at the first *unpaid* planned instalment after the payment date (an instalment paid
  early keeps the plan it was paid under); its default count and the later-change check use the same instalment.
- Undoing a prepayment whose segment is no longer the latest one is refused ("a later plan change or prepayment
  exists; undo or delete it first"), the rule of deleting a plan change. Payoffs and prepayments without a segment
  can always be undone.
- The state-today fields lock once the loan has any principal record besides the initial one (with the currency).
  Correcting them keeps the initial principal record's date.
- A principal update, prepayment or payoff is dated on or after the loan's start (the initial principal record's
  date) and not after today; the dialogs show the error under the date and the store refuses it.
- A new loan's next instalment is today or later.
- Store refusals carry their reason (`LoanRefusedException`, an `InvalidOperationException`); the dialogs show that
  reason under the form.
