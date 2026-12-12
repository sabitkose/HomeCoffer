namespace HomeCoffer.Data;

/// <summary>
/// Schema scripts in order: script N (1-based) brings a database to <c>user_version</c> N.
/// Never edit a released script; add a new one.
/// </summary>
internal static class Migrations
{
    public static readonly IReadOnlyList<string> Scripts =
    [
        """
        CREATE TABLE device (
            id TEXT PRIMARY KEY NOT NULL);

        CREATE TABLE settings (
            key TEXT PRIMARY KEY NOT NULL,
            value TEXT NOT NULL);

        CREATE TABLE item_groups (
            id TEXT PRIMARY KEY NOT NULL,
            name TEXT NOT NULL,
            kind TEXT NOT NULL,
            currency TEXT NOT NULL,
            parent_id TEXT NULL REFERENCES item_groups (id),
            sort_order INTEGER NOT NULL);

        CREATE TABLE items (
            id TEXT PRIMARY KEY NOT NULL,
            name TEXT NOT NULL,
            kind TEXT NOT NULL,
            currency TEXT NOT NULL,
            planned_amount TEXT NULL,
            group_id TEXT NULL REFERENCES item_groups (id),
            sort_order INTEGER NOT NULL,
            frequency TEXT NOT NULL,
            start_month TEXT NULL,
            start_date TEXT NULL,
            due_day INTEGER NULL,
            due_date TEXT NULL,
            end_kind TEXT NOT NULL,
            end_date TEXT NULL,
            end_count INTEGER NULL);

        CREATE TABLE cell_records (
            item_id TEXT NOT NULL REFERENCES items (id),
            month TEXT NOT NULL,
            planned_at_realization TEXT NULL,
            PRIMARY KEY (item_id, month));

        CREATE TABLE sub_entries (
            id TEXT PRIMARY KEY NOT NULL,
            item_id TEXT NOT NULL,
            month TEXT NOT NULL,
            amount TEXT NOT NULL,
            date TEXT NOT NULL,
            seq INTEGER NOT NULL,
            FOREIGN KEY (item_id, month) REFERENCES cell_records (item_id, month) ON DELETE CASCADE);

        CREATE INDEX sub_entries_by_cell ON sub_entries (item_id, month, seq);

        CREATE TABLE change_log (
            id TEXT PRIMARY KEY NOT NULL,
            device_id TEXT NOT NULL,
            seq INTEGER NOT NULL,
            at_utc TEXT NOT NULL,
            kind TEXT NOT NULL,
            payload TEXT NOT NULL);

        CREATE UNIQUE INDEX change_log_by_device ON change_log (device_id, seq);

        INSERT INTO settings (key, value) VALUES ('month_start_day', '1'), ('year_start_month', '1');
        """,
        """
        CREATE TABLE cards (
            id TEXT PRIMARY KEY NOT NULL,
            name TEXT NOT NULL,
            currency TEXT NOT NULL,
            due_day INTEGER NOT NULL,
            estimated_statement TEXT NOT NULL,
            start_month TEXT NOT NULL,
            closing_day INTEGER NULL,
            credit_limit TEXT NULL,
            future_installments TEXT NULL,
            interest_rate TEXT NULL,
            interest_period TEXT NOT NULL,
            closed_month TEXT NULL,
            sort_order INTEGER NOT NULL);

        CREATE TABLE card_statements (
            card_id TEXT NOT NULL REFERENCES cards (id) ON DELETE CASCADE,
            month TEXT NOT NULL,
            amount TEXT NOT NULL,
            minimum TEXT NULL,
            PRIMARY KEY (card_id, month));

        -- Cells now belong to a line (item or card). SQLite cannot drop the foreign key to items in place,
        -- so both tables are rebuilt and every row copied unchanged.
        CREATE TABLE cell_records_v2 (
            line_id TEXT NOT NULL,
            month TEXT NOT NULL,
            planned_at_realization TEXT NULL,
            PRIMARY KEY (line_id, month));
        INSERT INTO cell_records_v2 (line_id, month, planned_at_realization)
            SELECT item_id, month, planned_at_realization FROM cell_records;

        CREATE TABLE sub_entries_v2 (
            id TEXT PRIMARY KEY NOT NULL,
            line_id TEXT NOT NULL,
            month TEXT NOT NULL,
            amount TEXT NOT NULL,
            date TEXT NOT NULL,
            seq INTEGER NOT NULL,
            FOREIGN KEY (line_id, month) REFERENCES cell_records_v2 (line_id, month) ON DELETE CASCADE);
        INSERT INTO sub_entries_v2 (id, line_id, month, amount, date, seq)
            SELECT id, item_id, month, amount, date, seq FROM sub_entries;

        DROP TABLE sub_entries;
        DROP TABLE cell_records;
        ALTER TABLE cell_records_v2 RENAME TO cell_records;
        ALTER TABLE sub_entries_v2 RENAME TO sub_entries;
        CREATE INDEX sub_entries_by_cell ON sub_entries (line_id, month, seq);
        """,
        """
        CREATE TABLE personal_debts (
            id TEXT PRIMARY KEY NOT NULL,
            direction TEXT NOT NULL,
            counterparty TEXT NOT NULL,
            currency TEXT NOT NULL,
            total TEXT NOT NULL,
            start_remaining TEXT NOT NULL,
            monthly_amount TEXT NULL,
            payment_day INTEGER NULL,
            due_date TEXT NULL,
            interest_rate TEXT NULL,
            interest_period TEXT NOT NULL,
            note TEXT NULL,
            start_month TEXT NOT NULL,
            sort_order INTEGER NOT NULL);

        CREATE TABLE debt_increases (
            id TEXT PRIMARY KEY NOT NULL,
            debt_id TEXT NOT NULL REFERENCES personal_debts (id) ON DELETE CASCADE,
            date TEXT NOT NULL,
            amount TEXT NOT NULL);
        CREATE INDEX debt_increases_by_debt ON debt_increases (debt_id, date);
        """,
        """
        CREATE TABLE loans (
            id TEXT PRIMARY KEY NOT NULL,
            name TEXT NOT NULL,
            currency TEXT NOT NULL,
            interest_rate TEXT NULL,
            interest_period TEXT NOT NULL,
            original_amount TEXT NULL,
            total_instalments INTEGER NULL,
            note TEXT NULL,
            sort_order INTEGER NOT NULL);

        CREATE TABLE loan_payments (
            id TEXT PRIMARY KEY NOT NULL,
            loan_id TEXT NOT NULL REFERENCES loans (id) ON DELETE CASCADE,
            kind TEXT NOT NULL,
            date TEXT NOT NULL,
            amount TEXT NOT NULL);
        CREATE INDEX loan_payments_by_loan ON loan_payments (loan_id, date);

        CREATE TABLE loan_segments (
            id TEXT PRIMARY KEY NOT NULL,
            loan_id TEXT NOT NULL REFERENCES loans (id) ON DELETE CASCADE,
            frequency TEXT NOT NULL,
            start_date TEXT NOT NULL,
            payment_day INTEGER NULL,
            amount TEXT NOT NULL,
            count INTEGER NOT NULL,
            source TEXT NOT NULL,
            payment_id TEXT NULL REFERENCES loan_payments (id) ON DELETE CASCADE,
            seq INTEGER NOT NULL);
        CREATE INDEX loan_segments_by_loan ON loan_segments (loan_id, start_date, seq);

        CREATE TABLE loan_principals (
            id TEXT PRIMARY KEY NOT NULL,
            loan_id TEXT NOT NULL REFERENCES loans (id) ON DELETE CASCADE,
            date TEXT NOT NULL,
            amount TEXT NOT NULL,
            source TEXT NOT NULL,
            payment_id TEXT NULL REFERENCES loan_payments (id) ON DELETE CASCADE,
            seq INTEGER NOT NULL);
        CREATE INDEX loan_principals_by_loan ON loan_principals (loan_id, date, seq);
        """,
        """
        CREATE TABLE asset_accounts (
            id TEXT PRIMARY KEY NOT NULL,
            name TEXT NOT NULL,
            kind TEXT NOT NULL,
            held_currency TEXT NULL,
            cost_currency TEXT NOT NULL,
            start_quantity TEXT NULL,
            start_value TEXT NULL,
            start_date TEXT NULL,
            sort_order INTEGER NOT NULL);

        CREATE TABLE asset_trades (
            id TEXT PRIMARY KEY NOT NULL,
            account_id TEXT NOT NULL REFERENCES asset_accounts (id) ON DELETE CASCADE,
            kind TEXT NOT NULL,
            date TEXT NOT NULL,
            quantity TEXT NOT NULL,
            amount TEXT NOT NULL,
            seq INTEGER NOT NULL);
        CREATE INDEX asset_trades_by_account ON asset_trades (account_id, date, seq);

        CREATE TABLE asset_values (
            id TEXT PRIMARY KEY NOT NULL,
            account_id TEXT NOT NULL REFERENCES asset_accounts (id) ON DELETE CASCADE,
            date TEXT NOT NULL,
            amount TEXT NOT NULL,
            currency TEXT NOT NULL,
            seq INTEGER NOT NULL);
        CREATE INDEX asset_values_by_account ON asset_values (account_id, date, seq);
        """,
        """
        ALTER TABLE asset_accounts ADD COLUMN close_date TEXT NULL;

        CREATE TABLE snapshots (
            id TEXT PRIMARY KEY NOT NULL,
            date TEXT NOT NULL UNIQUE);

        CREATE TABLE snapshot_rates (
            snapshot_id TEXT NOT NULL REFERENCES snapshots (id) ON DELETE CASCADE,
            unit TEXT NOT NULL,
            usd_per_unit TEXT NOT NULL,
            PRIMARY KEY (snapshot_id, unit));

        CREATE TABLE snapshot_accounts (
            snapshot_id TEXT NOT NULL REFERENCES snapshots (id) ON DELETE CASCADE,
            account_id TEXT NOT NULL REFERENCES asset_accounts (id),
            amount TEXT NOT NULL,
            currency TEXT NULL,
            seq INTEGER NOT NULL,
            PRIMARY KEY (snapshot_id, account_id));
        CREATE INDEX snapshot_accounts_by_account ON snapshot_accounts (account_id);

        CREATE TABLE snapshot_lines (
            id TEXT PRIMARY KEY NOT NULL,
            snapshot_id TEXT NOT NULL REFERENCES snapshots (id) ON DELETE CASCADE,
            side TEXT NOT NULL,
            source_kind TEXT NOT NULL,
            source_id TEXT NULL,
            name TEXT NULL,
            currency TEXT NOT NULL,
            amount TEXT NOT NULL,
            corrected INTEGER NOT NULL,
            seq INTEGER NOT NULL);
        CREATE INDEX snapshot_lines_by_snapshot ON snapshot_lines (snapshot_id, seq);
        """,
        """
        ALTER TABLE asset_accounts ADD COLUMN metal TEXT NULL;
        ALTER TABLE asset_accounts ADD COLUMN metal_form TEXT NULL;
        ALTER TABLE asset_accounts ADD COLUMN fineness TEXT NULL;
        ALTER TABLE asset_accounts ADD COLUMN weight_unit TEXT NULL;
        UPDATE asset_accounts SET metal = 'Gold', metal_form = 'Pure', fineness = '1', weight_unit = 'Gram' WHERE kind = 'Metal';

        ALTER TABLE snapshot_rates ADD COLUMN by_hand INTEGER NOT NULL DEFAULT 0;
        """,
        """
        CREATE TABLE family_members (
            id TEXT PRIMARY KEY NOT NULL,
            name TEXT NOT NULL,
            sort_order INTEGER NOT NULL);

        ALTER TABLE asset_accounts ADD COLUMN owner_id TEXT NULL REFERENCES family_members (id);
        ALTER TABLE asset_accounts ADD COLUMN liquid INTEGER NOT NULL DEFAULT 1;
        UPDATE asset_accounts SET liquid = 0 WHERE kind IN ('Home', 'Car', 'Other');
        """,
        """
        ALTER TABLE change_log ADD COLUMN seen TEXT NOT NULL DEFAULT '{}';

        CREATE TABLE entity_versions (
            entity TEXT PRIMARY KEY NOT NULL,
            device_id TEXT NOT NULL,
            seq INTEGER NOT NULL,
            at_utc TEXT NOT NULL,
            change_id TEXT NOT NULL);

        CREATE TABLE conflicts (
            id TEXT PRIMARY KEY NOT NULL,
            entity TEXT NOT NULL,
            kept_change_id TEXT NOT NULL,
            other_change_id TEXT NOT NULL,
            detected_utc TEXT NOT NULL,
            resolved INTEGER NOT NULL DEFAULT 0);

        CREATE TABLE sync_positions (
            device_id TEXT PRIMARY KEY NOT NULL,
            applied_seq INTEGER NOT NULL);
        """,
        """
        CREATE TABLE goals (
            id TEXT PRIMARY KEY NOT NULL,
            metric TEXT NOT NULL,
            target TEXT NOT NULL,
            unit TEXT NOT NULL,
            date TEXT NOT NULL,
            sort_order INTEGER NOT NULL);
        """,
        """
        CREATE TABLE budget_years (start_year INTEGER PRIMARY KEY NOT NULL);
        """,
    ];
}
