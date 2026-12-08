# Setup wizard (first version) — design

## Scope
Path A ("create a new family"), steps 1–5 of the vault note *Başlangıç Sihirbazı*:
1. Language, country, main currency
2. Period settings (month start day, year start month)
3. Ready-made items
4. My assets (optional) → first snapshot
5. My debts (optional)

Family members, sync folder, recovery key and path B ("join an existing family") come with sync/encryption.

## When it shows
- `BudgetStore.NeedsSetup`: the store is empty **and** no country is saved. Finishing always saves the country, so a
  wizard where every step was skipped is not shown again.
- `--demo` on the command line: an empty store is seeded with `DemoData` as before; the wizard is not shown.

## All or nothing
The wizard works on an **in-memory staging database**. "Finish" writes the items, assets and first snapshot into it
and then copies the whole staging database over the real database file (SQLite backup API); the window then opens the
real file as usual. Closing the window mid-way writes nothing; the next start shows the wizard again.

Settings the debt dialogs depend on (period settings, main currency, valuation units, country) are saved to the staging
store when step 5 opens. Step 5 shows the regular Debts screen bound to the staging store, so cards, loans and personal
debts use the existing dialogs and rules.

## Language (device-only)
`DeviceSettings` keeps the UI language in `device.json` next to the database file; it never syncs. Default: the OS
language when it is supported (en, tr), else English. Picking a language applies it at once (the wizard view is
rebuilt). The app applies the saved language at start-up. Number and date formats stay on the OS region.

## Templates
`SetupTemplates` (app code, no internet): countries with templates are **TR, US, GB**; any other country gets the
generic list. Every list starts with three income items (Salary, Rental income, Side income). Names come in English
and Turkish and follow the UI language. Each template item has a kind, a frequency, an optional group and, for
non-monthly items, an optional usual first month (e.g. TR motor vehicle tax: January, semi-annual).

Item rows: checkbox, name, amount (optional), and a first-month picker on non-monthly rows (usual month, else the
current month). Items are added in the main currency, with no due day and no end, starting this budget month (non-monthly: the
first month at or after this one with the picked month of year). No amount → no planned amount.

Asset rows (country based: cash, bank account, foreign currencies, gold grams, home, car): checkbox, editable name,
today's amount; the user can add a row of any kind. Each checked row opens an asset and its amount goes into a
snapshot dated today. No purchase is asked: following the "start value" rule, rows other than cash and bank accounts
get a start position dated today whose value is today's worth in the main currency (amount × rate; home, car and
other: the amount, quantity 1). The real purchase can be entered later on the Assets screen. Valuation units default to main currency, USD and gold grams and can be
changed in the step. Rates for the units and the rows' currencies are fetched online; the fields can be typed when
the fetch fails. When step-5 debts bring in a currency with no rate, its rate field appears on step 5.

## Out of scope
"Add items from template" in settings, gold types / other metals / weight units / crypto (asset sub-job 3), family
members, sync, recovery key, path B.
