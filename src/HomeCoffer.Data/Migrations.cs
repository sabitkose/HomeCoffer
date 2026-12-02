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
    ];
}
