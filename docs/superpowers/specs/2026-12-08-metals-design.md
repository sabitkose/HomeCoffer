# Metals (Net Worth History, sub-project 3a) — Design

Sub-project 3 of the Net Worth History screen is split into parts; this is the first: gold types and other metals,
purity, weight units, metals as valuation units, metal rates from the internet and the "typed by hand" mark on rates.
Later parts: BTC/ETH units and rate direction; owner and liquid flags; change history tab, reminder, export.

Today every Metal account counts as grams of pure gold and the only metal unit is `XAU-g`.

## Decisions

| Topic | Decision |
|---|---|
| Quantity | A metal account keeps its quantity (start position, trades, snapshot figures, quantity warnings) in its own unit: "5 quarters", "10 oz". Valuation converts it to grams of pure metal. |
| Gold types | Offered by main currency: everyone gets 24, 22, 18, 14 karat and Custom; TRY adds Quarter, Half, Full and Ata coins; GBP adds Sovereign and Half sovereign. A type already used by an account is always offered for it. |
| Weight unit | Each weighed metal account chooses gram, troy ounce or tola when created (default: the household setting). There is no "ounce" type. Coins are counted. |
| Household weight unit | A setting (Units dialog) that only sets how metal valuation units, metal totals and metal rates are shown. Default from the main currency: USD → troy ounce; INR, PKR, AED, SAR, QAR, KWD, BHD, OMR → tola; others → gram. Stored values stay grams. |
| Other metals | Silver, platinum, palladium: Pure or Custom (millesimal fineness, e.g. 925). Karats and coins are gold only. |
| Valuation units | Grams of pure gold, silver, platinum, palladium (`XAU-g`, `XAG-g`, `XPT-g`, `XPD-g`). |
| Rates | Metal rates are fetched from currency-api (XAU, XAG, XPT, XPD per troy ounce → per gram). Shown and typed per household weight unit ("1 oz gold = 2,650 USD"). |
| Typed by hand | Every snapshot rate stores whether it was typed by hand; saved snapshots show "✎ typed by hand" next to it, in the details and in the dialog. |
| Locking | Metal, type, fineness and weight unit cannot change once the account has a trade or a snapshot counts it (as currencies today). |
| Storage | Schema version 7, additions only. Existing metal accounts become Gold, 24 karat, gram. |

## Metal types and pure content

`MetalSpec(Metal, MetalForm, Fineness, WeightUnit?)`; one unit of the account holds `PureGrams` grams of pure metal.

| Form | Metals | Unit | Pure grams per unit |
|---|---|---|---|
| Pure | all | weight | grams of the unit × 1 |
| Karat22 / 18 / 14 | gold | weight | grams × karat / 24 |
| Custom | all | weight | grams × fineness (gold typed as karat 1–24, others as millesimal 1–1000) |
| Quarter | gold | count | 1.75 × 22/24 |
| Half | gold | count | 3.50 × 22/24 |
| Full | gold | count | 7.00 × 22/24 |
| Ata | gold | count | 7.216 × 22/24 |
| Sovereign | gold | count | 7.98805 × 22/24 |
| HalfSovereign | gold | count | 3.994025 × 22/24 |

Weight units: gram 1, troy ounce 31.1034768, tola 11.6638038.

## Valuation

- `SnapshotRules.UnitOf` gives a metal account its metal's gram unit; a new `SnapshotRules.Worth(asset, line)` gives the
  figure in that unit (quantity × pure grams per unit for metals, the amount for others). Valuation, the currency/metal
  totals of the table, quantity warnings (still in the account's unit) and the setup writer use it.
- Metal totals in the table add up pure grams of each metal and are shown in the household weight unit.

## Storage (schema 7)

- `asset_accounts`: `metal`, `metal_form`, `fineness`, `weight_unit` (NULL for non-metal; weight unit NULL for coins).
  Existing Metal rows are set to Gold / Pure / 1 / Gram.
- `snapshot_rates`: `by_hand INTEGER NOT NULL DEFAULT 0`.
- `settings`: `metal_weight_unit`, written with the unit settings.

## Screens

- Asset dialog, Metal kind: Metal, Type (by metal and main currency), fineness field (Custom only; "karat" for gold,
  "millesimal" for others), Weight unit (not for coins). Locked with the kind.
- Quantities: "30 g", "10 oz", "2 tola", "5 quarters", "1 sovereign"; with the metal name where the account's
  type does not say it ("30 g silver").
- Units dialog: the four metals can be added; a weight unit selector.
- Snapshot dialog: metal fields show the account's unit; metal rate fields carry the help text "For the real value,
  type the buying price: what you would get if you sold."; a field typed by hand shows "✎ typed by hand".
- Snapshot details list rates with "✎ typed by hand" where set.
