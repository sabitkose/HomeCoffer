# Asset purchases and sales — design

Date: 2026-12-04 · Status: approved design

## Goal

Track what the household owns (gold, foreign currency, investments, a home, a car) and what it paid for it. Users
keep asset accounts on a new Assets screen and record each purchase and sale. The app shows the quantity held, the
average cost, realized and unrealized profit or loss, and a user-entered current value, so the household can see its
total assets per currency. Purchases and sales also appear in the payment tracking grid's ASSET, DEBT AND RECEIVABLE
MOVEMENTS section, outside the totals: buying an asset is not an expense and selling it is not income.

This is the fourth of four sub-projects that fill the grid's missing sections:

1. Credit cards and CARD PAYMENTS (done).
2. Personal debts and receivables (done).
3. Loans (done).
4. **Asset purchases and sales** (this design).

Out of scope here: asset history counts (snapshots), exchange rates and any conversion between currencies, profit or
loss in other currencies, annual return, cost of ownership, linking expenses, income or loans to an asset, planned or
periodic purchases, entering trades from the grid, the dashboard, owner and liquid flags.

## Decisions

| Topic | Decision |
|---|---|
| Scope | Lean asset accounts with trades, a start position and dated current values. No snapshots, rates or returns. |
| Place | A new Assets screen, the third tab of the screen selector (Ctrl+3). |
| Quantity | Every account has a quantity; its unit depends on the kind. Home, car and other are always 1 and hidden. |
| Current value | Dated value records, entered by the user for any kind; the latest one counts. |
| Cost currency | Chosen per account (two gold accounts may cost in TRY and USD); every trade amount is in it. |
| Assets bought before the app | Either a back-dated purchase, or a start position (quantity and value) taken as the cost. |
| Full sale | The account closes by itself when the quantity held reaches 0; deleting or editing the sale reopens it. |
| Grid | One read-only row per account in the movements section; entry only from the Assets screen. |

## Asset account

| Field | Required | Notes |
|---|---|---|
| Name | yes | Free text. |
| Kind | yes | `Metal`, `Currency`, `Investment`, `Home`, `Car`, `Other`. |
| Held currency | Currency kind only | The ISO currency held (e.g. USD). |
| Cost currency | yes | ISO currency of every trade amount and of the start value. Default: the main currency (TRY). |
| Start position | no | Quantity, value (in the cost currency) and date, for assets bought before the app. |

Quantity unit by kind:

| Kind | Unit | Shown |
|---|---|---|
| Metal | gram | "30 g" |
| Currency | the held currency | "1,200 USD" |
| Investment | units (shares, fund units) | "150 units" |
| Home, Car, Other | always 1 | hidden |

Kind, held currency and cost currency are locked once the account has a trade. The start position can be edited or
removed while the trade history stays valid (see "Order and holdings").

## Trades

A trade is `(date, kind: Buy | Sell, quantity, amount)`; the amount is what was paid or received, in the cost
currency, > 0. Quantity is > 0; for Home, Car and Other it is always 1 and not asked.

**Order and holdings.** The start position and the trades are applied in date order (same date: the start first,
then trades in entry order). The quantity held may never go below 0 at any point; a trade that would make it negative
is refused ("You held 20 g on that date"). The same check runs when a trade is edited or deleted and when the start
position is changed. For Home, Car and Other the account holds at most 1: one acquisition (start position or a
purchase) and one sale.

**Average cost.** The start position counts as a purchase of its quantity for its value. Each purchase adds its
quantity and amount to the cost; the average cost is cost ÷ quantity. A sale removes `sold quantity × average cost`
from the cost and leaves the average unchanged. Realized profit or loss of a sale = sale amount − the cost removed.
All in the cost currency.

**Start of the account.** The start position's date, or else the first trade's date. No trade or value record may be
dated before it, and none may be in the future.

**Closed.** The account closes when the quantity held reaches 0 after the last trade; its close date is that sale's
date. Deleting or editing that sale so that something is held again reopens it. A closed account accepts no trade or
value record dated after its close date; buying the same asset again means a new account.

## Current value

A value record is `(date, amount ≥ 0, currency)`; the currency defaults to the cost currency and can be any ISO
currency. The latest record (by date, then entry order) is the current value. Value records need the account's start
and follow the same date rules as trades.

- **Unrealized profit or loss** = current value − remaining cost, shown only when the value record's currency is the
  cost currency (no rates yet).
- Without a value record the box shows the remaining cost with "no value entered".

## Screens

### Assets screen

The third tab of the screen selector (Ctrl+3), after Payment tracking and Debts.

- **Top:** total per currency over the open accounts: each account adds its current value in that value's currency,
  or its remaining cost in the cost currency when it has no value record ("Total: 7,850,000 TRY · 1,200 USD").
- **Account boxes**, grouped by kind (Metals, Currency, Investments, Home and car, Other); each shows:
  - name and quantity held (not for Home, Car, Other);
  - current value and its date, or "no value entered";
  - average cost (not for Home, Car, Other) and remaining cost;
  - unrealized profit or loss (when available) and realized profit or loss (when there is a sale);
  - "Cost: start value (date)" when the account has a start position;
  - actions: Add purchase · Add sale · Update value · Edit.
- **Closed assets (n):** a collapsed row at the bottom; expanded, each closed account with its name, close date and
  realized profit or loss. Clicking one opens its edit dialog.
- **Empty:** "No assets." with "+ Add asset" (the button is always there).

### Dialogs

Overlay dialogs like the loan dialogs: Esc cancels, Enter saves, Turkish decimal comma accepted (shared
`InputNumber` rules), errors under the fields, store refusal reasons shown under the form.

- **Add / edit asset:** name, kind, held currency (Currency kind), cost currency, optional start position
  (quantity — not for Home, Car, Other —, value, date). Editing lists the trades and the value records; each row can
  be edited (opening the trade or value dialog) or deleted. An account with no trades can be deleted (confirmed); its
  value records go with it.
- **Purchase / sale:** date (today suggested), quantity (not for Home, Car, Other), amount. A sale suggests the whole
  quantity held for Home, Car and Other.
- **Update value:** amount, currency (cost currency suggested), date (today suggested).

### Payment tracking

- **ASSET, DEBT AND RECEIVABLE MOVEMENTS › Asset purchases and sales:** a subgroup after the loan subgroup, one row
  per account that has a trade in the budget year (closed accounts included). Each cell is that month's net in the
  cost currency: purchases negative, sales positive. A cell with trades is shown realized; without trades it is
  empty. The tooltip lists the month's trades. Clicking a cell opens nothing and Space does nothing; clicking the row
  header switches to the Assets screen. Not in the totals. The start position never appears in the grid.
- Switching screens refreshes the other screens, as for cards, personal debts and loans.

## Architecture

### Domain (`HomeCoffer.Domain/Assets/`)

- `AssetAccountId`, `AssetAccount` (record; fields above), `AssetKind`, `StartPosition`, `AssetTrade`,
  `TradeKind { Buy, Sell }`, `AssetValue`.
- `AssetPosition` — from an account, its trades and value records: quantity held, cost, average cost, realized and
  unrealized profit or loss, current value, start of the account, closed and close date, and the first point where the
  holdings would go negative (used to refuse a write).
- `AssetRows` — the movements subgroup's rows and cells for a budget year.
- `AssetDraft`, `TradeDraft`, `ValueDraft` — dialog validation, like `LoanDraft`.

### Storage (`HomeCoffer.Data`) — schema version 5

Migration 5 only adds tables; existing tables and rows are untouched.

- `asset_accounts (id, name, kind, held_currency NULL, cost_currency, start_quantity NULL, start_value NULL,
  start_date NULL, sort_order)`
- `asset_trades (id, account_id REFERENCES asset_accounts ON DELETE CASCADE, kind, date, quantity, amount, seq)`
- `asset_values (id, account_id REFERENCES asset_accounts ON DELETE CASCADE, date, amount, currency, seq)`

`BudgetStore` additions: `LoadAssetStates()` / `LoadAssetState(id)`, `AddAsset`, `UpdateAsset` (locks as above),
`DeleteAsset` (refused with a trade), `AddTrade`, `UpdateTrade`, `DeleteTrade`, `AddAssetValue`, `UpdateAssetValue`,
`DeleteAssetValue`. Every write re-checks the date, holdings and lock rules and refuses with an
`AssetRefusedException` carrying the reason, which the dialogs translate. Each write is one transaction with one
change-log row: `AssetAdded`, `AssetChanged`, `AssetDeleted`, `TradeAdded`, `TradeChanged`, `TradeDeleted`,
`AssetValueAdded`, `AssetValueChanged`, `AssetValueDeleted`. `IsEmpty` also counts asset accounts.

### App (`HomeCoffer.App`)

- `MainWindowViewModel` gains the Assets tab and Ctrl+3.
- New `AssetsViewModel` with `AssetBoxViewModel`, `ClosedAssetRowViewModel`, `AssetEditorViewModel`,
  `TradeEditorViewModel`, `ValueEditorViewModel`; view `AssetsView`.
- `PaymentTrackingViewModel` adds the asset subgroup to the movements section, with read-only cells.
- `DemoData` seeds, only into an empty database, one account "Gold" / "Altın" (Metal, cost TRY): a start position
  of 20 g worth 60,000 TRY dated a year before today, a purchase of 5 g for 17,500 TRY in an earlier month of the
  budget year (its first month when today is in it), and a value record of 90,000 TRY dated last month.
- All new strings in `Strings.resx` and `Strings.tr.resx`.

## Error handling

- Dialogs refuse invalid input with messages under the fields: blank name, missing held currency, quantity ≤ 0,
  amount ≤ 0 (value: < 0), a future date, a date before the account's start, a sale above the quantity held, a trade
  or value after the close date, a second acquisition of a Home, Car or Other account.
- The store re-checks the same rules and refuses with `AssetRefusedException`; dialogs show the reason under the
  form.
- A migration that fails rolls back and leaves the database at version 4.

## Testing

- **Domain:** average cost over several purchases; partial sale keeps the average; realized profit or loss; start
  position as cost; holdings never negative (on add, edit, delete and start change); close and reopen; date rules;
  latest value; unrealized profit or loss only in the cost currency; totals per currency; grid cells (sign, month
  net, empty months, closed accounts in the year, start position absent); draft validation.
- **Storage:** round-trip of accounts, trades and values; migration from version 4 keeps every row; cascade on
  delete; one change-log row per write; refused writes with their reasons.
- **View models:** boxes, totals, closed list, dialogs (validation, defaults, locks, refusals), grid rows and
  tooltips, Ctrl+3, screen refresh.
- **Manual:** a checklist for running the app (back up the database first: the first start migrates it to
  version 5).

## Agreed deviations (implementation plan)

- On the same date, purchases are applied before sales (instead of entry order), so the order of a history never
  depends on when rows were typed. Value records keep their entry order on the same date.
- The demo start position is dated one year before the first day of the budget year, the demo purchase is on the
  first day of the budget year, and the demo value on the first day of last month (valid for any clock and period
  setting).
- Type names: `AssetId` and `Asset` (here `AssetAccountId`, `AssetAccount`); the history rules live in
  `AssetLedger.Problem` rather than on `AssetPosition`; the screen switcher is `ShellViewModel` (here
  `MainWindowViewModel`).
- The add / edit asset dialog checks a changed start position against the stored purchases, sales and values and
  shows the problem under the start fields.
- Editing a purchase, sale or value from the asset dialog opens its own dialog; saving or cancelling it returns to a
  freshly loaded asset dialog (field changes not yet saved there are dropped).
- Grid cells of the asset subgroup with trades take the pointer (for the tooltip) but not the keyboard focus; their
  screen-reader name lists the trades.
- Home, car and other assets have no quantity field, so the sale dialog has nothing to suggest; it says that the sale
  closes the asset.
- Add sale is disabled while nothing is held, and Update value while the account has neither a start position nor a
  purchase.
- Existing tests asserting schema version 4 now assert 5.
