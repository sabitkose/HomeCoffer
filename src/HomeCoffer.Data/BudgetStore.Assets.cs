using System.Text.Json;
using HomeCoffer.Domain.Assets;
using HomeCoffer.Domain.Family;
using HomeCoffer.Domain.Monetary;
using HomeCoffer.Domain.Snapshots;
using Microsoft.Data.Sqlite;

namespace HomeCoffer.Data;

public sealed partial class BudgetStore
{
    private const string AssetColumns = "id, name, kind, held_currency, cost_currency, start_quantity, start_value, start_date, close_date, metal, metal_form, fineness, weight_unit, owner_id, liquid";

    private const string AssetTradeQuery =
        "SELECT t.id, t.account_id, t.kind, t.date, t.quantity, t.amount, a.cost_currency FROM asset_trades t JOIN asset_accounts a ON a.id = t.account_id";

    private const string AssetValueQuery = "SELECT v.id, v.account_id, v.date, v.amount, v.currency FROM asset_values v";

    /// <summary>Every asset account, open and closed, with its trades and values, in the order added.</summary>
    public IReadOnlyList<AssetState> LoadAssetStates()
    {
        using var command = _database.Command($"SELECT {AssetColumns} FROM asset_accounts ORDER BY sort_order;");
        var assets = ReadAssets(command);
        if (assets.Count == 0)
        {
            return [];
        }

        var trades = ReadAssetRows(AssetTradeQuery, "t", null, ReadTrade);
        var values = ReadAssetRows(AssetValueQuery, "v", null, ReadValue);
        return assets.Select(a => AssetState.Of(a, trades, values)).ToArray();
    }

    /// <exception cref="KeyNotFoundException">No asset account has this id.</exception>
    public AssetState LoadAssetState(AssetId id)
    {
        using var command = _database.Command($"SELECT {AssetColumns} FROM asset_accounts WHERE id = $id;");
        Add(command, "$id", Codec.Id(id.Value));
        var assets = ReadAssets(command);
        if (assets.Count == 0)
        {
            throw new KeyNotFoundException($"No asset account with id {id.Value}.");
        }

        return AssetState.Of(assets[0], ReadAssetRows(AssetTradeQuery, "t", id, ReadTrade),
            ReadAssetRows(AssetValueQuery, "v", id, ReadValue));
    }

    /// <exception cref="AssetRefusedException">The start position is dated after today.</exception>
    public void AddAsset(Asset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        CheckOwner(asset);
        CheckHistory(AssetState.Of(asset, [], []));
        Write("AssetAdded", AssetPayload(asset), transaction =>
        {
            using var command = _database.Command(
                $"""
                INSERT INTO asset_accounts ({AssetColumns}, sort_order)
                VALUES ($id, $name, $kind, $held, $cost, $quantity, $value, $date, $close, $metal, $form, $fineness, $weight, $owner, $liquid, (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM asset_accounts));
                """, transaction);
            BindAsset(command, asset);
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Replaces an account's fields and start position; the trades and values must stay valid.</summary>
    /// <exception cref="KeyNotFoundException">No asset account has this id.</exception>
    /// <exception cref="AssetRefusedException">
    /// The kind or a currency changes after a trade (<see cref="AssetProblem.Locked"/>), or the new start breaks the history.
    /// </exception>
    public void UpdateAsset(Asset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        var state = LoadAssetState(asset.Id);
        var old = state.Asset;
        asset = asset.Kind.IsBalance() ? asset with { CloseDate = old.CloseDate } : asset;
        if (asset == old)
        {
            return;
        }

        if (state.HasTrades && (asset.Kind != old.Kind || asset.HeldCurrency != old.HeldCurrency || asset.CostCurrency != old.CostCurrency
                                || asset.Metal != old.Metal))
        {
            throw new AssetRefusedException(AssetProblem.Locked, $"'{old.Name}' has purchases or sales; its kind, metal and currencies cannot change.");
        }

        if ((asset.Kind != old.Kind || asset.HeldCurrency != old.HeldCurrency || asset.Metal != old.Metal) && IsCounted(old.Id))
        {
            throw new AssetRefusedException(AssetProblem.Counted, $"A snapshot counts '{old.Name}'; its kind, metal and currency cannot change.");
        }

        CheckOwner(asset);
        CheckHistory(AssetState.Of(asset, state.Trades, state.Values));
        CheckCounted(AssetState.Of(asset, state.Trades, state.Values));
        Write("AssetChanged", AssetPayload(asset), transaction =>
        {
            using var command = _database.Command(
                """
                UPDATE asset_accounts
                SET name = $name, kind = $kind, held_currency = $held, cost_currency = $cost, start_quantity = $quantity,
                    start_value = $value, start_date = $date, close_date = $close, metal = $metal, metal_form = $form,
                    fineness = $fineness, weight_unit = $weight, owner_id = $owner, liquid = $liquid
                WHERE id = $id;
                """, transaction);
            BindAsset(command, asset);
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Deletes an account without trades, with its value records.</summary>
    /// <exception cref="KeyNotFoundException">No asset account has this id.</exception>
    /// <exception cref="AssetRefusedException">The account has a purchase or a sale (<see cref="AssetProblem.HasTrades"/>).</exception>
    public void DeleteAsset(AssetId id)
    {
        var state = LoadAssetState(id);
        if (state.HasTrades)
        {
            throw new AssetRefusedException(AssetProblem.HasTrades, $"'{state.Asset.Name}' has purchases or sales; it cannot be deleted.");
        }

        if (IsCounted(id))
        {
            throw new AssetRefusedException(AssetProblem.Counted, $"A snapshot counts '{state.Asset.Name}'; it can only be closed.");
        }

        Write("AssetDeleted", Payload.Write(w => w.WriteString("assetId", Codec.Id(id.Value))), transaction =>
        {
            using var command = _database.Command("DELETE FROM asset_accounts WHERE id = $id;", transaction); // values cascade
            Add(command, "$id", Codec.Id(id.Value));
            command.ExecuteNonQuery();
        });
    }

    /// <summary>Closes a cash or bank account on <paramref name="date"/>; it moves to the closed list.</summary>
    /// <exception cref="KeyNotFoundException">No asset account has this id.</exception>
    /// <exception cref="InvalidOperationException">The account is not a cash or bank account, or is closed already.</exception>
    /// <exception cref="AssetRefusedException">The date is in the future.</exception>
    public void CloseAsset(AssetId id, DateOnly date)
    {
        var asset = LoadAssetState(id).Asset;
        if (!asset.Kind.IsBalance() || asset.CloseDate is not null)
        {
            throw new InvalidOperationException($"'{asset.Name}' is not an open cash or bank account.");
        }

        var closed = asset with { CloseDate = date };
        CheckHistory(AssetState.Of(closed, [], []));
        if (CountDates(id) is { Count: > 0 } dates && date <= dates[^1])
        {
            throw new AssetRefusedException(AssetProblem.CloseBeforeSnapshot,
                $"The snapshot of {Codec.Date(dates[^1])} counts '{asset.Name}'; close it after that day.");
        }
        Write("AssetClosed", Payload.Write(w =>
        {
            w.WriteString("assetId", Codec.Id(id.Value));
            w.WriteString("closeDate", Codec.Date(date));
        }), transaction => SetCloseDate(transaction, id, date));
    }

    /// <summary>Reopens a closed cash or bank account; an open account stays as it is.</summary>
    /// <exception cref="KeyNotFoundException">No asset account has this id.</exception>
    public void ReopenAsset(AssetId id)
    {
        if (LoadAssetState(id).Asset.CloseDate is null)
        {
            return;
        }

        Write("AssetReopened", Payload.Write(w => w.WriteString("assetId", Codec.Id(id.Value))), transaction => SetCloseDate(transaction, id, null));
    }

    private void SetCloseDate(SqliteTransaction transaction, AssetId id, DateOnly? date)
    {
        using var command = _database.Command("UPDATE asset_accounts SET close_date = $close WHERE id = $id;", transaction);
        Add(command, "$id", Codec.Id(id.Value));
        Add(command, "$close", date is { } close ? Codec.Date(close) : null);
        command.ExecuteNonQuery();
    }

    /// <exception cref="KeyNotFoundException">No asset account has the trade's account id.</exception>
    /// <exception cref="ArgumentException">The amount is not in the cost currency, or a home, car or other trade is not of 1.</exception>
    /// <exception cref="AssetRefusedException">The trade breaks the account's history.</exception>
    public void AddTrade(AssetTrade trade)
    {
        ArgumentNullException.ThrowIfNull(trade);
        var state = LoadAssetState(trade.Asset);
        var changed = AssetState.Of(state.Asset, [.. state.Trades, trade], state.Values);
        CheckHistory(changed);
        CheckCounted(changed);
        Write("TradeAdded", Payload.Write(w => WriteTrade(w, trade)), transaction => InsertTrade(transaction, trade));
    }

    /// <exception cref="KeyNotFoundException">No trade has this id.</exception>
    /// <exception cref="ArgumentException">The trade names another account, or does not fit the account.</exception>
    /// <exception cref="AssetRefusedException">The changed trade breaks the account's history.</exception>
    public void UpdateTrade(AssetTrade trade)
    {
        ArgumentNullException.ThrowIfNull(trade);
        var old = FindAssetRow(AssetTradeQuery, "t.id", trade.Id, ReadTrade) ?? throw new KeyNotFoundException($"No trade with id {trade.Id}.");
        if (old.Asset != trade.Asset)
        {
            throw new ArgumentException("A trade stays with its account.", nameof(trade));
        }

        var state = LoadAssetState(trade.Asset);
        var changed = AssetState.Of(state.Asset, state.Trades.Select(t => t.Id == trade.Id ? trade : t), state.Values);
        CheckHistory(changed);
        CheckCounted(changed);
        Write("TradeChanged", Payload.Write(w => WriteTrade(w, trade)), transaction =>
        {
            using var command = _database.Command(
                "UPDATE asset_trades SET kind = $kind, date = $date, quantity = $quantity, amount = $amount WHERE id = $id;", transaction);
            BindTrade(command, trade);
            command.ExecuteNonQuery();
        });
    }

    /// <exception cref="KeyNotFoundException">No trade has this id.</exception>
    /// <exception cref="AssetRefusedException">Without the trade the account's history breaks (a later sale would oversell).</exception>
    public void DeleteTrade(Guid id)
    {
        var trade = FindAssetRow(AssetTradeQuery, "t.id", id, ReadTrade) ?? throw new KeyNotFoundException($"No trade with id {id}.");
        var state = LoadAssetState(trade.Asset);
        var changed = AssetState.Of(state.Asset, state.Trades.Where(t => t.Id != id), state.Values);
        CheckHistory(changed);
        CheckCounted(changed);
        Write("TradeDeleted", Payload.Write(w => WriteTrade(w, trade)), transaction =>
        {
            using var command = _database.Command("DELETE FROM asset_trades WHERE id = $id;", transaction);
            Add(command, "$id", Codec.Id(id));
            command.ExecuteNonQuery();
        });
    }

    /// <exception cref="KeyNotFoundException">No asset account has the value's account id.</exception>
    /// <exception cref="AssetRefusedException">The value breaks the account's history.</exception>
    public void AddAssetValue(AssetValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var state = LoadAssetState(value.Asset);
        CheckHistory(AssetState.Of(state.Asset, state.Trades, [.. state.Values, value]));
        Write("AssetValueAdded", Payload.Write(w => WriteValue(w, value)), transaction =>
        {
            using var command = _database.Command(
                """
                INSERT INTO asset_values (id, account_id, date, amount, currency, seq)
                VALUES ($id, $asset, $date, $amount, $currency, (SELECT COALESCE(MAX(seq), 0) + 1 FROM asset_values WHERE account_id = $asset));
                """, transaction);
            BindValue(command, value);
            command.ExecuteNonQuery();
        });
    }

    /// <exception cref="KeyNotFoundException">No value record has this id.</exception>
    /// <exception cref="ArgumentException">The value names another account.</exception>
    /// <exception cref="AssetRefusedException">The changed value breaks the account's history.</exception>
    public void UpdateAssetValue(AssetValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var old = FindAssetRow(AssetValueQuery, "v.id", value.Id, ReadValue) ?? throw new KeyNotFoundException($"No value record with id {value.Id}.");
        if (old.Asset != value.Asset)
        {
            throw new ArgumentException("A value record stays with its account.", nameof(value));
        }

        var state = LoadAssetState(value.Asset);
        CheckHistory(AssetState.Of(state.Asset, state.Trades, state.Values.Select(v => v.Id == value.Id ? value : v)));
        Write("AssetValueChanged", Payload.Write(w => WriteValue(w, value)), transaction =>
        {
            using var command = _database.Command("UPDATE asset_values SET date = $date, amount = $amount, currency = $currency WHERE id = $id;", transaction);
            BindValue(command, value);
            command.ExecuteNonQuery();
        });
    }

    /// <exception cref="KeyNotFoundException">No value record has this id.</exception>
    public void DeleteAssetValue(Guid id)
    {
        var value = FindAssetRow(AssetValueQuery, "v.id", id, ReadValue) ?? throw new KeyNotFoundException($"No value record with id {id}.");
        Write("AssetValueDeleted", Payload.Write(w => WriteValue(w, value)), transaction =>
        {
            using var command = _database.Command("DELETE FROM asset_values WHERE id = $id;", transaction);
            Add(command, "$id", Codec.Id(id));
            command.ExecuteNonQuery();
        });
    }

    private void InsertTrade(SqliteTransaction transaction, AssetTrade trade)
    {
        using var command = _database.Command(
            """
            INSERT INTO asset_trades (id, account_id, kind, date, quantity, amount, seq)
            VALUES ($id, $asset, $kind, $date, $quantity, $amount, (SELECT COALESCE(MAX(seq), 0) + 1 FROM asset_trades WHERE account_id = $asset));
            """, transaction);
        BindTrade(command, trade);
        command.ExecuteNonQuery();
    }

    private static void BindTrade(SqliteCommand command, AssetTrade trade)
    {
        Add(command, "$id", Codec.Id(trade.Id));
        Add(command, "$asset", Codec.Id(trade.Asset.Value));
        Add(command, "$kind", trade.Kind.ToString());
        Add(command, "$date", Codec.Date(trade.Date));
        Add(command, "$quantity", Codec.Amount(trade.Quantity));
        Add(command, "$amount", Codec.Amount(trade.Amount.Amount));
    }

    private static void BindValue(SqliteCommand command, AssetValue value)
    {
        Add(command, "$id", Codec.Id(value.Id));
        Add(command, "$asset", Codec.Id(value.Asset.Value));
        Add(command, "$date", Codec.Date(value.Date));
        Add(command, "$amount", Codec.Amount(value.Amount.Amount));
        Add(command, "$currency", value.Amount.Currency.Code);
    }

    private static void WriteTrade(Utf8JsonWriter w, AssetTrade trade)
    {
        w.WriteString("id", Codec.Id(trade.Id));
        w.WriteString("assetId", Codec.Id(trade.Asset.Value));
        w.WriteString("kind", trade.Kind.ToString());
        w.WriteString("date", Codec.Date(trade.Date));
        w.WriteString("quantity", Codec.Amount(trade.Quantity));
        w.WriteString("amount", Codec.Amount(trade.Amount.Amount));
    }

    private static void WriteValue(Utf8JsonWriter w, AssetValue value)
    {
        w.WriteString("id", Codec.Id(value.Id));
        w.WriteString("assetId", Codec.Id(value.Asset.Value));
        w.WriteString("date", Codec.Date(value.Date));
        w.WriteString("amount", Codec.Amount(value.Amount.Amount));
        w.WriteString("currency", value.Amount.Currency.Code);
    }

    /// <exception cref="AssetRefusedException">The history breaks a rule of <see cref="AssetLedger.Problem"/>.</exception>
    private void CheckHistory(AssetState state)
    {
        if (AssetLedger.Problem(state, Today) is not { } problem)
        {
            return;
        }

        var name = state.Asset.Name;
        throw new AssetRefusedException(problem, problem switch
        {
            AssetProblem.InFuture => "The date is in the future.",
            AssetProblem.BeforeStart => $"The date is before the start of '{name}'.",
            AssetProblem.NoHoldings => $"'{name}' has no start position or purchase yet.",
            AssetProblem.Oversold => $"'{name}' does not hold that much on that date.",
            AssetProblem.AlreadyHeld => $"'{name}' is already held.",
            AssetProblem.NotTraded => $"'{name}' is a cash or bank account: it has no purchases, sales or values.",
            AssetProblem.AfterClose => $"'{name}' was sold off before that date.",
            _ => $"The history of '{name}' is not valid.",
        });
    }

    private static string AssetPayload(Asset asset) => Payload.Write(w =>
    {
        w.WriteString("id", Codec.Id(asset.Id.Value));
        w.WriteString("name", asset.Name);
        w.WriteString("kind", asset.Kind.ToString());
        w.WriteString("heldCurrency", asset.HeldCurrency?.Code);
        w.WriteString("costCurrency", asset.CostCurrency.Code);
        w.WriteString("closeDate", asset.CloseDate is { } close ? Codec.Date(close) : null);
        w.WriteString("ownerId", asset.Owner is { } owner ? Codec.Id(owner.Value) : null);
        w.WriteBoolean("liquid", asset.IsLiquid);
        if (asset.Metal is { } metal)
        {
            w.WriteStartObject("metal");
            w.WriteString("metal", metal.Metal.ToString());
            w.WriteString("form", metal.Form.ToString());
            w.WriteString("fineness", Codec.Amount(metal.Fineness));
            w.WriteString("weightUnit", metal.Weight?.ToString());
            w.WriteEndObject();
        }

        if (asset.Start is { } start)
        {
            w.WriteStartObject("start");
            w.WriteString("quantity", Codec.Amount(start.Quantity));
            w.WriteString("value", Codec.Amount(start.Value));
            w.WriteString("date", Codec.Date(start.Date));
            w.WriteEndObject();
        }
    });

    private static void BindAsset(SqliteCommand command, Asset asset)
    {
        Add(command, "$id", Codec.Id(asset.Id.Value));
        Add(command, "$name", asset.Name);
        Add(command, "$kind", asset.Kind.ToString());
        Add(command, "$held", asset.HeldCurrency?.Code);
        Add(command, "$cost", asset.CostCurrency.Code);
        Add(command, "$quantity", asset.Start is { } q ? Codec.Amount(q.Quantity) : null);
        Add(command, "$value", asset.Start is { } v ? Codec.Amount(v.Value) : null);
        Add(command, "$date", asset.Start is { } d ? Codec.Date(d.Date) : null);
        Add(command, "$close", asset.CloseDate is { } close ? Codec.Date(close) : null);
        Add(command, "$metal", asset.Metal?.Metal.ToString());
        Add(command, "$form", asset.Metal?.Form.ToString());
        Add(command, "$fineness", asset.Metal is { } metal ? Codec.Amount(metal.Fineness) : null);
        Add(command, "$weight", asset.Metal?.Weight?.ToString());
        Add(command, "$owner", asset.Owner is { } owner ? Codec.Id(owner.Value) : null);
        Add(command, "$liquid", asset.IsLiquid ? 1 : 0);
    }

    private static List<Asset> ReadAssets(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var assets = new List<Asset>();
        while (reader.Read())
        {
            var start = Text(reader, 5) is { } quantity
                ? new StartPosition(Codec.ParseAmount(quantity), Codec.ParseAmount(reader.GetString(6)), Codec.ParseDate(reader.GetString(7)))
                : null;
            var asset = new Asset(new AssetId(Guid.Parse(reader.GetString(0))), reader.GetString(1), Codec.ParseEnum<AssetKind>(reader.GetString(2)),
                Text(reader, 3) is { } held ? Currency.Parse(held) : null, Currency.Parse(reader.GetString(4)), start);
            if (Text(reader, 9) is { } metal)
            {
                var form = Codec.ParseEnum<MetalForm>(reader.GetString(10));
                asset = asset with
                {
                    Metal = new MetalSpec(Codec.ParseEnum<Metal>(metal), form,
                        Text(reader, 12) is { } weight ? Codec.ParseEnum<WeightUnit>(weight) : null,
                        form == MetalForm.Custom ? Codec.ParseAmount(reader.GetString(11)) : null),
                };
            }

            asset = asset with
            {
                Owner = Text(reader, 13) is { } owner ? new FamilyMemberId(Guid.Parse(owner)) : null,
                IsLiquid = reader.GetInt64(14) != 0,
            };
            assets.Add(Text(reader, 8) is { } close ? asset with { CloseDate = Codec.ParseDate(close) } : asset);
        }

        return assets;
    }

    private static AssetTrade ReadTrade(SqliteDataReader reader) =>
        new(Guid.Parse(reader.GetString(0)), new AssetId(Guid.Parse(reader.GetString(1))), Codec.ParseEnum<TradeKind>(reader.GetString(2)),
            Codec.ParseDate(reader.GetString(3)), Codec.ParseAmount(reader.GetString(4)),
            new Money(Codec.ParseAmount(reader.GetString(5)), Currency.Parse(reader.GetString(6))));

    private static AssetValue ReadValue(SqliteDataReader reader) =>
        new(Guid.Parse(reader.GetString(0)), new AssetId(Guid.Parse(reader.GetString(1))), Codec.ParseDate(reader.GetString(2)),
            new Money(Codec.ParseAmount(reader.GetString(3)), Currency.Parse(reader.GetString(4))));

    /// <summary>Trade or value rows of one account (or of all accounts) by date and entry order; <paramref name="alias"/> is the query's table alias.</summary>
    private List<T> ReadAssetRows<T>(string query, string alias, AssetId? asset, Func<SqliteDataReader, T> read)
    {
        var filter = asset is null ? "" : $" WHERE {alias}.account_id = $asset";
        using var command = _database.Command($"{query}{filter} ORDER BY {alias}.date, {alias}.seq;");
        if (asset is { } id)
        {
            Add(command, "$asset", Codec.Id(id.Value));
        }

        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    private T? FindAssetRow<T>(string query, string idColumn, Guid id, Func<SqliteDataReader, T> read)
        where T : class
    {
        using var command = _database.Command($"{query} WHERE {idColumn} = $id;");
        Add(command, "$id", Codec.Id(id));
        using var reader = command.ExecuteReader();
        return reader.Read() ? read(reader) : null;
    }
}
