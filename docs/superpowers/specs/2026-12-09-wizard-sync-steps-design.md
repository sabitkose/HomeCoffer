# Setup wizard: steps 6–8 and the "join a family" path — design

Builds on `2026-12-08-setup-wizard-design.md` and `2026-12-09-cloud-sync-design.md`. Vault note: *Başlangıç Sihirbazı*.

## Path A (create a family), now 8 steps
6. **Family members** — add names, pick which one uses this computer (optional; Skip clears both). Names are validated with
   `FamilyRules`. The members are written to the staging store on "Finish".
7. **Sync folder** (optional) — pick a folder. A folder that already holds a family is refused (the person should join it).
   Skip, or no folder, finishes the wizard here.
8. **Recovery key** — only when a folder was chosen. A new `FamilyKey` is shown (copy button); the last group must be
   re-typed before "Finish" works. No Skip. "Finish" creates `family.json` in the folder first (an IO error keeps the wizard
   open), then hands over.

Debts is no longer the last step; the "rates missing" check moved to the Debts step's "Next".

Without a chosen folder no key is generated (it would be meaningless); the Sync screen creates it later. The vault rule
"recovery-key step cannot be skipped" therefore applies to the step once sync is being set up.

## Path B (join a family)
The first step offers "I am joining a family…" while nothing was written to the staging store (step 5 saves settings, and a
joining database must be empty). Steps: 1 language → 2 folder + recovery key → 3 member of this device.
**The pairing code / QR of the vault note is not built** (cloud-sync spec: out of scope); joining uses the recovery key.
"Next" on step 2 runs `FolderSync.Join` into the staging database, so the family's snapshot/chunks land in staging and the
member list can be read from it; step 3 cannot go back (the data is already loaded). "Finish" hands over.

## What leaves the staging database
`SetupWizardViewModel.Outcome` (`SetupOutcome`): the sync folder + key (or none) and this device's member. The window's
finish callback copies the staging database over the real file and then calls `SetupWriter.SaveDevice`: key into the secret
store, `sync.json` enabled, `device.json` gets `member` (language is kept). The shell then starts sync as usual.

## Not done
Using the device's member as the default owner/"entered by" in dialogs (stored only); pairing code/QR; "Add items from
template" in settings.
