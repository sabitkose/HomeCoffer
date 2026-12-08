# Liquid and owner flags (Net Worth History, sub-project 3b) — Design

Second part of sub-project 3: every asset account gets an owner (a family member or shared) and a "liquid" flag, the
household gets a family member list, and the Net Worth History screen gets an owner filter. Done directly (no plan file).
The dashboard's liquid net worth and owner filter come later and use these flags.

## Decisions

| Topic | Decision |
|---|---|
| Family list | Edited in a "Family" dialog next to "Units" on the Net Worth History screen until a settings screen exists: add, rename, remove. Names are required and distinct (ignoring case). Saved in one change. |
| Removing a member | If it owns accounts the row asks first ("If Ali is removed, 2 account(s) become shared."); on save its accounts become shared. |
| Owner | Optional per account; default shared. The choice is shown in the account dialog once the household has family members. |
| Liquid | A check box on every kind. Default: cash, bank, currency, metal and investment are liquid; home, car and other are not. Changing the kind resets it to the kind's default. |
| Owner filter | Everyone, each member, Shared; shown once there are family members; not saved. It narrows the account boxes (open and closed) and the snapshot table. A banner says what is shown and has "Clear". |
| Filtered table | Only the owner's account columns and money totals; snapshots counting none of them are left out. Receivables, debts, total debt and net worth are hidden (they have no owner); opened rows show total assets per unit. |
| Storage | Schema version 8, additions only: `family_members` table; `asset_accounts.owner_id` (null = shared) and `liquid` (existing home, car and other accounts become not liquid). Change log kind `FamilyMembersChanged`; asset payloads carry `ownerId` and `liquid`. |
