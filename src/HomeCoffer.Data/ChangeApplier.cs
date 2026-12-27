using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

/// <summary>
/// Applies one change-log row to the current-state tables: the replay side of <see cref="BudgetStore"/>'s writes.
/// It trusts the payload (the device that wrote it validated it), does no logging, and is idempotent for the
/// additions and replacements it knows. A test replays every storage test's log into an empty database and compares
/// all tables, so this must stay in step with the store's SQL.
/// </summary>
internal static class ChangeApplier
{
    private static readonly string[] LineFields = ["itemId", "cardId", "debtId", "loanId"];

    private static readonly Dictionary<string, string> SettingKeys = new()
    {
        ["monthStartDay"] = "month_start_day",
        ["yearStartMonth"] = "year_start_month",
        ["mainCurrency"] = "main_currency",
        ["valuationUnits"] = "valuation_units",
        ["metalWeightUnit"] = "metal_weight_unit",
        ["rateDirection"] = "rate_direction",
        ["country"] = "country",
    };

    private static readonly Dictionary<string, (string Table, string Field)> Deletes = new()
    {
        ["ItemDeleted"] = ("items", "id"),
        ["CardDeleted"] = ("cards", "cardId"),
        ["AssetDeleted"] = ("asset_accounts", "assetId"),
        ["TradeDeleted"] = ("asset_trades", "id"),
        ["AssetValueDeleted"] = ("asset_values", "id"),
        ["DebtDeleted"] = ("personal_debts", "debtId"),
        ["DebtIncreaseDeleted"] = ("debt_increases", "id"),
        ["SnapshotDeleted"] = ("snapshots", "id"),
        ["LoanDeleted"] = ("loans", "loanId"),
        ["LoanPrincipalDeleted"] = ("loan_principals", "id"),
        ["LoanPlanChangeDeleted"] = ("loan_segments", "id"),
        ["LoanPaymentUndone"] = ("loan_payments", "id"),
    };

    private static readonly Col[] ItemCols =
    [
        C("id", "id"), C("name", "name"), C("kind", "kind"), C("currency", "currency"), C("planned_amount", "plannedAmount"),
        C("group_id", "groupId"), C("frequency", "schedule", "frequency"), C("start_month", "schedule", "startMonth"),
        C("start_date", "schedule", "startDate"), C("due_day", "schedule", "dueDay"), C("due_date", "schedule", "dueDate"),
        C("end_kind", "schedule", "endKind"), C("end_date", "schedule", "endDate"), C("end_count", "schedule", "endCount"),
    ];

    private static readonly Col[] CardCols =
    [
        C("id", "id"), C("name", "name"), C("currency", "currency"), C("due_day", "dueDay"), C("estimated_statement", "estimatedStatement"),
        C("start_month", "startMonth"), C("closing_day", "closingDay"), C("credit_limit", "creditLimit"),
        C("future_installments", "futureInstallments"), C("interest_rate", "interestRate"), C("interest_period", "interestPeriod"),
        C("closed_month", "closedMonth"),
    ];

    private static readonly Col[] StatementCols = [C("month", "month"), C("amount", "amount"), C("minimum", "minimum")];

    private static readonly Col[] AssetCols =
    [
        C("id", "id"), C("name", "name"), C("kind", "kind"), C("held_currency", "heldCurrency"), C("cost_currency", "costCurrency"),
        C("start_quantity", "start", "quantity"), C("start_value", "start", "value"), C("start_date", "start", "date"),
        C("close_date", "closeDate"), C("metal", "metal", "metal"), C("metal_form", "metal", "form"),
        C("fineness", "metal", "fineness"), C("weight_unit", "metal", "weightUnit"), C("owner_id", "ownerId"), C("liquid", "liquid"),
    ];

    private static readonly Col[] TradeCols =
        [C("id", "id"), C("account_id", "assetId"), C("kind", "kind"), C("date", "date"), C("quantity", "quantity"), C("amount", "amount")];

    private static readonly Col[] ValueCols =
        [C("id", "id"), C("account_id", "assetId"), C("date", "date"), C("amount", "amount"), C("currency", "currency")];

    private static readonly Col[] DebtCols =
    [
        C("id", "id"), C("direction", "direction"), C("counterparty", "counterparty"), C("currency", "currency"), C("total", "total"),
        C("start_remaining", "startRemaining"), C("monthly_amount", "monthlyAmount"), C("payment_day", "paymentDay"),
        C("due_date", "dueDate"), C("interest_rate", "interestRate"), C("interest_period", "interestPeriod"), C("note", "note"),
        C("start_month", "startMonth"),
    ];

    private static readonly Col[] IncreaseCols =
        [C("id", "id"), C("debt_id", "debtId"), C("date", "date"), C("amount", "amount")];

    private static readonly Col[] LoanCols =
    [
        C("id", "id"), C("name", "name"), C("currency", "currency"), C("interest_rate", "interestRate"),
        C("interest_period", "interestPeriod"), C("original_amount", "originalAmount"), C("total_instalments", "totalInstalments"),
        C("note", "note"),
    ];

    private static readonly Col[] SegmentCols =
    [
        C("id", "id"), C("loan_id", "loanId"), C("frequency", "frequency"), C("start_date", "start"), C("payment_day", "paymentDay"),
        C("amount", "amount"), C("count", "count"), C("source", "source"), C("payment_id", "paymentId"),
    ];

    private static readonly Col[] PrincipalCols =
    [
        C("id", "id"), C("loan_id", "loanId"), C("date", "date"), C("amount", "amount"), C("source", "source"),
        C("payment_id", "paymentId"),
    ];

    private static readonly Col[] PaymentCols =
        [C("id", "id"), C("loan_id", "loanId"), C("kind", "kind"), C("date", "date"), C("amount", "amount")];

    public static void Apply(BudgetDatabase database, SqliteTransaction transaction, string kind, string payload)
    {
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        var run = new Runner(database, transaction);
        switch (kind)
        {
            case "SettingsChanged":
                foreach (var property in root.EnumerateObject())
                {
                    run.Exec(
                        "INSERT INTO settings (key, value) VALUES ($key, $value) ON CONFLICT (key) DO UPDATE SET value = excluded.value;",
                        ("$key", SettingKeys[property.Name]), ("$value", Text(property.Value)));
                }

                break;
            case "FamilyMembersChanged":
                ApplyFamily(run, root);
                break;
            case "FamilyMemberAdded":
            case "FamilyMemberChanged":
                ApplyFamilyMember(run, root);
                break;
            case "FamilyMemberDeleted":
                run.Exec("UPDATE asset_accounts SET owner_id = NULL WHERE owner_id = $id;", ("$id", At(root, "id")));
                run.Exec("DELETE FROM family_members WHERE id = $id;", ("$id", At(root, "id")));
                break;
            case "YearAdded":
                run.Exec("INSERT INTO budget_years (start_year) VALUES ($year) ON CONFLICT DO NOTHING;", ("$year", At(root, "year")));
                break;
            case "YearRemoved":
                run.Exec("DELETE FROM budget_years WHERE start_year = $year;", ("$year", At(root, "year")));
                break;
            case "GoalAdded":
            case "GoalChanged":
                run.Upsert("goals", ["id"], [C("id", "id"), C("metric", "metric"), C("target", "target"), C("unit", "unit"), C("date", "date")], root,
                    order: ("sort_order", "(SELECT COALESCE(MAX(sort_order), 0) + 1 FROM goals)"));
                break;
            case "GoalDeleted":
                run.Exec("DELETE FROM goals WHERE id = $id;", ("$id", At(root, "id")));
                break;
            case "GroupAdded":
            case "GroupChanged":
                // The parent may have been deleted here by a change the writer had not seen.
                run.Upsert("item_groups", ["id"],
                    [C("id", "id"), C("name", "name"), C("kind", "kind"), C("currency", "currency")], root,
                    extra: [("parent_id", LiveGroup(run, At(root, "parentId")))],
                    order: ("sort_order", "(SELECT COALESCE(MAX(sort_order), 0) + 1 FROM item_groups)"));
                break;
            case "GroupDeleted":
                var up = LiveGroup(run, At(root, "parentId"));
                run.Exec("UPDATE items SET group_id = $up WHERE group_id = $id;", ("$up", up), ("$id", At(root, "id")));
                run.Exec("UPDATE item_groups SET parent_id = $up WHERE parent_id = $id;", ("$up", up), ("$id", At(root, "id")));
                run.Exec("DELETE FROM item_groups WHERE id = $id;", ("$id", At(root, "id")));
                break;
            case "ItemsReordered":
                SortSlots.Reorder(database, transaction, "items", root.GetProperty("ids").EnumerateArray().Select(e => e.GetString()!));
                break;
            case "GroupsReordered":
                SortSlots.Reorder(database, transaction, "item_groups", root.GetProperty("ids").EnumerateArray().Select(e => e.GetString()!));
                break;
            case "ItemAdded":
            case "ItemChanged":
                var group = LiveGroup(run, At(root, "groupId"));
                var previousGroup = run.Strings("SELECT COALESCE(group_id, '') FROM items WHERE id = $id;", ("$id", At(root, "id")));
                run.Upsert("items", ["id"], [.. ItemCols.Where(c => c.Column != "group_id")], root, extra: [("group_id", group)],
                    order: ("sort_order", "(SELECT COALESCE(MAX(sort_order), 0) + 1 FROM items)"));
                if (previousGroup.Count == 1 && previousGroup[0] != (group as string ?? string.Empty))
                {
                    run.Exec("UPDATE items SET sort_order = (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM items) WHERE id = $id;",
                        ("$id", At(root, "id")));
                }

                break;
            case "CardAdded":
            case "CardChanged":
                run.Upsert("cards", ["id"], CardCols, root,
                    order: ("sort_order", "(SELECT COALESCE(MAX(sort_order), 0) + 1 FROM cards)"));
                if (root.TryGetProperty("statement", out var first))
                {
                    run.Upsert("card_statements", ["card_id", "month"], StatementCols, first, extra: [("card_id", At(root, "id"))]);
                }

                break;
            case "CardClosed":
                run.Exec("UPDATE cards SET closed_month = $closed WHERE id = $id;",
                    ("$closed", At(root, "closedMonth")), ("$id", At(root, "cardId")));
                break;
            case "StatementSet":
                run.Upsert("card_statements", ["card_id", "month"], StatementCols, root, extra: [("card_id", At(root, "cardId"))]);
                break;
            case "AssetAdded":
            case "AssetChanged":
                // The owner may have been deleted here by a change the writer had not seen; the account is then shared.
                var owner = run.Strings("SELECT id FROM family_members WHERE id = $id;", ("$id", At(root, "ownerId"))).FirstOrDefault();
                run.Upsert("asset_accounts", ["id"], [.. AssetCols.Where(c => c.Column != "owner_id")], root, extra: [("owner_id", owner)],
                    order: ("sort_order", "(SELECT COALESCE(MAX(sort_order), 0) + 1 FROM asset_accounts)"));
                break;
            case "AssetClosed":
                run.Exec("UPDATE asset_accounts SET close_date = $close WHERE id = $id;",
                    ("$close", At(root, "closeDate")), ("$id", At(root, "assetId")));
                break;
            case "AssetReopened":
                run.Exec("UPDATE asset_accounts SET close_date = NULL WHERE id = $id;", ("$id", At(root, "assetId")));
                break;
            case "TradeAdded":
            case "TradeChanged":
                run.Upsert("asset_trades", ["id"], TradeCols, root,
                    order: ("seq", "(SELECT COALESCE(MAX(seq), 0) + 1 FROM asset_trades WHERE account_id = $account_id)"));
                break;
            case "AssetValueAdded":
            case "AssetValueChanged":
                run.Upsert("asset_values", ["id"], ValueCols, root,
                    order: ("seq", "(SELECT COALESCE(MAX(seq), 0) + 1 FROM asset_values WHERE account_id = $account_id)"));
                break;
            case "DebtAdded":
            case "DebtChanged":
                run.Upsert("personal_debts", ["id"], DebtCols, root,
                    order: ("sort_order", "(SELECT COALESCE(MAX(sort_order), 0) + 1 FROM personal_debts)"));
                break;
            case "DebtIncreaseAdded":
                run.Upsert("debt_increases", ["id"], IncreaseCols, root);
                break;
            case "LoanAdded":
            case "LoanChanged":
                ApplyLoan(run, root);
                break;
            case "LoanPrincipalSet":
                UpsertPrincipal(run, root);
                break;
            case "LoanPlanChanged":
                UpsertSegment(run, root);
                break;
            case "LoanPaymentAdded":
                run.Upsert("loan_payments", ["id"], PaymentCols, root);
                UpsertPrincipal(run, root.GetProperty("principal"));
                if (root.TryGetProperty("segment", out var segment))
                {
                    UpsertSegment(run, segment);
                }

                break;
            case "SubEntryAdded":
                ApplySubEntry(run, root);
                break;
            case "RealizationUndone":
                run.Exec("DELETE FROM cell_records WHERE line_id = $line AND month = $month;",
                    ("$line", LineOf(root)), ("$month", At(root, "month")));
                break;
            case "SnapshotAdded":
            case "SnapshotChanged":
                ApplySnapshot(run, root);
                break;
            default:
                if (Deletes.TryGetValue(kind, out var delete))
                {
                    run.Exec($"DELETE FROM {delete.Table} WHERE id = $id;",
                        ("$id", At(root, delete.Field)));
                    break;
                }

                throw new InvalidDataException($"Unknown change kind '{kind}'.");
        }
    }

    private static void ApplyFamily(Runner run, JsonElement root)
    {
        var keep = root.GetProperty("members").EnumerateArray().Select(m => m.GetProperty("id").GetString()!).ToHashSet(StringComparer.Ordinal);
        foreach (var id in run.Strings("SELECT id FROM family_members;").Where(id => !keep.Contains(id)).ToList())
        {
            run.Exec("UPDATE asset_accounts SET owner_id = NULL WHERE owner_id = $id;", ("$id", id));
            run.Exec("DELETE FROM family_members WHERE id = $id;", ("$id", id));
        }

        var order = 0;
        foreach (var member in root.GetProperty("members").EnumerateArray())
        {
            order++;
            run.Exec(
                """
                INSERT INTO family_members (id, name, sort_order) VALUES ($id, $name, $order)
                ON CONFLICT (id) DO UPDATE SET name = excluded.name, sort_order = excluded.sort_order;
                """,
                ("$id", At(member, "id")), ("$name", At(member, "name")), ("$order", (long)order));
        }
    }

    private static void ApplyFamilyMember(Runner run, JsonElement root)
    {
        var id = At(root, "id");
        var restored = root.TryGetProperty("owns", out var owns)
            && run.Strings("SELECT id FROM family_members WHERE id = $id;", ("$id", id)).Count == 0;
        run.Upsert("family_members", ["id"], [C("id", "id"), C("name", "name"), C("sort_order", "order")], root);
        if (!restored)
        {
            return;
        }

        foreach (var account in owns.EnumerateArray())
        {
            run.Exec("UPDATE asset_accounts SET owner_id = $id WHERE id = $account AND owner_id IS NULL;",
                ("$id", id), ("$account", account.GetString()));
        }
    }

    private static void ApplyLoan(Runner run, JsonElement root)
    {
        run.Upsert("loans", ["id"], LoanCols, root, order: ("sort_order", "(SELECT COALESCE(MAX(sort_order), 0) + 1 FROM loans)"));
        if (!root.TryGetProperty("segment", out var segment))
        {
            return;
        }

        run.Exec(
            """
            DELETE FROM loan_segments WHERE loan_id = $loan AND source = 'Initial';
            DELETE FROM loan_principals WHERE loan_id = $loan AND source = 'Initial';
            """, ("$loan", At(root, "id")));
        UpsertSegment(run, segment);
        UpsertPrincipal(run, root.GetProperty("principal"));
    }

    /// <summary>The group itself, or where its contents went if it has been deleted: its nearest surviving parent, or null.</summary>
    private static object? LiveGroup(Runner run, object? id)
    {
        while (id is not null && run.Strings("SELECT id FROM item_groups WHERE id = $id;", ("$id", id)).Count == 0)
        {
            id = run.Strings(
                "SELECT COALESCE(json_extract(payload, '$.parentId'), '') FROM change_log WHERE kind = 'GroupDeleted' AND json_extract(payload, '$.id') = $id;",
                ("$id", id)).FirstOrDefault() is { Length: > 0 } parent ? parent : null;
        }

        return id;
    }

    private static void UpsertSegment(Runner run, JsonElement element) =>
        run.Upsert("loan_segments", ["id"], SegmentCols, element,
            order: ("seq", "(SELECT COALESCE(MAX(seq), 0) + 1 FROM loan_segments WHERE loan_id = $loan_id)"));

    private static void UpsertPrincipal(Runner run, JsonElement element) =>
        run.Upsert("loan_principals", ["id"], PrincipalCols, element,
            order: ("seq", "(SELECT COALESCE(MAX(seq), 0) + 1 FROM loan_principals WHERE loan_id = $loan_id)"));

    private static void ApplySubEntry(Runner run, JsonElement root)
    {
        var line = LineOf(root);
        run.Exec(
            "INSERT INTO cell_records (line_id, month, planned_at_realization) VALUES ($line, $month, $planned) ON CONFLICT DO NOTHING;",
            ("$line", line), ("$month", At(root, "month")), ("$planned", At(root, "plannedAtRealization")));
        run.Exec(
            """
            INSERT INTO sub_entries (id, line_id, month, amount, date, seq)
            VALUES ($id, $line, $month, $amount, $date,
                    (SELECT COALESCE(MAX(seq), 0) + 1 FROM sub_entries WHERE line_id = $line AND month = $month))
            ON CONFLICT (id) DO NOTHING;
            """,
            ("$id", At(root, "entryId")), ("$line", line), ("$month", At(root, "month")),
            ("$amount", At(root, "amount")), ("$date", At(root, "date")));
    }

    private static void ApplySnapshot(Runner run, JsonElement root)
    {
        var id = At(root, "id");
        run.Exec(
            "INSERT INTO snapshots (id, date) VALUES ($id, $date) ON CONFLICT (id) DO UPDATE SET date = excluded.date;",
            ("$id", id), ("$date", At(root, "date")));
        foreach (var table in new[] { "snapshot_rates", "snapshot_accounts", "snapshot_lines" })
        {
            run.Exec($"DELETE FROM {table} WHERE snapshot_id = $id;", ("$id", id));
        }

        var byHand = root.GetProperty("ratesByHand").EnumerateArray().Select(e => e.GetString()!).ToHashSet(StringComparer.Ordinal);
        foreach (var rate in root.GetProperty("rates").EnumerateObject())
        {
            run.Exec(
                "INSERT INTO snapshot_rates (snapshot_id, unit, usd_per_unit, by_hand) VALUES ($snapshot, $unit, $rate, $byHand);",
                ("$snapshot", id), ("$unit", rate.Name), ("$rate", rate.Value.GetString()), ("$byHand", byHand.Contains(rate.Name) ? 1L : 0L));
        }

        var seq = 0L;
        foreach (var account in root.GetProperty("accounts").EnumerateArray())
        {
            seq++;
            run.Exec(
                "INSERT INTO snapshot_accounts (snapshot_id, account_id, amount, currency, seq) VALUES ($snapshot, $account, $amount, $currency, $seq);",
                ("$snapshot", id), ("$account", At(account, "assetId")), ("$amount", At(account, "amount")),
                ("$currency", At(account, "currency")), ("$seq", seq));
        }

        seq = 0;
        foreach (var line in root.GetProperty("lines").EnumerateArray())
        {
            seq++;
            run.Exec(
                """
                INSERT INTO snapshot_lines (id, snapshot_id, side, source_kind, source_id, name, currency, amount, corrected, seq)
                VALUES ($id, $snapshot, $side, $source, $sourceId, $name, $currency, $amount, $corrected, $seq);
                """,
                ("$id", At(line, "id")), ("$snapshot", id), ("$side", At(line, "side")), ("$source", At(line, "source")),
                ("$sourceId", At(line, "sourceId")), ("$name", At(line, "name")), ("$currency", At(line, "currency")),
                ("$amount", At(line, "amount")), ("$corrected", At(line, "corrected")), ("$seq", seq));
        }
    }

    private static string LineOf(JsonElement root)
    {
        foreach (var field in LineFields)
        {
            if (root.TryGetProperty(field, out var line))
            {
                return line.GetString()!;
            }
        }

        throw new InvalidDataException("A cell change names no line.");
    }

    private static Col C(string column, params string[] path) => new(column, path);

    /// <summary>The value at a path of the payload as a SQL parameter: text, integer (booleans too) or null.</summary>
    private static object? At(JsonElement element, params string[] path)
    {
        foreach (var name in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
            {
                return null;
            }
        }

        return Text(element);
    }

    private static object? Text(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.TryGetInt64(out var number) ? number : element.GetDecimal().ToString(CultureInfo.InvariantCulture),
        JsonValueKind.True => 1L,
        JsonValueKind.False => 0L,
        _ => null,
    };

    private sealed record Col(string Column, string[] Path);

    private sealed class Runner(BudgetDatabase database, SqliteTransaction transaction)
    {
        public void Exec(string sql, params (string Name, object? Value)[] parameters)
        {
            using var command = database.Command(sql, transaction);
            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value ?? DBNull.Value);
            }

            command.ExecuteNonQuery();
        }

        public List<string> Strings(string sql, params (string Name, object? Value)[] parameters)
        {
            using var command = database.Command(sql, transaction);
            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value ?? DBNull.Value);
            }

            using var reader = command.ExecuteReader();
            var values = new List<string>();
            while (reader.Read())
            {
                values.Add(reader.GetString(0));
            }

            return values;
        }

        /// <summary>
        /// Inserts a row from the payload or, when the key exists, replaces its other columns. <paramref name="order"/>
        /// is a column filled only on insert; its SQL may use <c>$column</c> parameters of the row.
        /// </summary>
        public void Upsert(string table, string[] key, Col[] columns, JsonElement element, (string Column, string Sql)? order = null,
            (string Column, object? Value)[]? extra = null)
        {
            var values = columns.Select(c => (c.Column, Value: At(element, c.Path))).Concat(extra ?? []).ToList();
            var names = values.Select(v => v.Column).ToList();
            var sql = new StringBuilder($"INSERT INTO {table} ({string.Join(", ", names)}");
            sql.Append(order is { } o ? ", " + o.Column + ") VALUES (" : ") VALUES (");
            sql.Append(string.Join(", ", names.Select(n => "$" + n)));
            sql.Append(order is { } o2 ? ", " + o2.Sql + ")" : ")");
            var updates = names.Where(n => !key.Contains(n)).Select(n => $"{n} = excluded.{n}").ToList();
            sql.Append(" ON CONFLICT (").Append(string.Join(", ", key)).Append(") DO ");
            sql.Append(updates.Count == 0 ? "NOTHING;" : "UPDATE SET " + string.Join(", ", updates) + ";");
            Exec(sql.ToString(), values.Select(v => ("$" + v.Column, v.Value)).ToArray());
        }
    }
}
