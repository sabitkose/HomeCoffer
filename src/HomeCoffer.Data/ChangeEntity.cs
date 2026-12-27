using System.Text.Json;

namespace HomeCoffer.Data;

/// <summary>
/// Names the record a change-log row modifies (<c>"items:&lt;id&gt;"</c>), so sync can tell whether two devices changed
/// the same record. Rows that only add something new (sub-entries) name no record: adding is never a conflict.
/// </summary>
internal static class ChangeEntity
{
    private static readonly Dictionary<string, (string Table, string Field)> Keys = new()
    {
        ["FamilyMemberAdded"] = ("family_members", "id"),
        ["FamilyMemberChanged"] = ("family_members", "id"),
        ["FamilyMemberDeleted"] = ("family_members", "id"),
        ["GroupAdded"] = ("groups", "id"),
        ["GroupChanged"] = ("groups", "id"),
        ["GroupDeleted"] = ("groups", "id"),
        ["ItemsReordered"] = ("item_order", "id"),
        ["GroupsReordered"] = ("group_order", "id"),
        ["ItemAdded"] = ("items", "id"),
        ["ItemChanged"] = ("items", "id"),
        ["ItemDeleted"] = ("items", "id"),
        ["CardAdded"] = ("cards", "id"),
        ["CardChanged"] = ("cards", "id"),
        ["CardClosed"] = ("cards", "cardId"),
        ["CardDeleted"] = ("cards", "cardId"),
        ["AssetAdded"] = ("assets", "id"),
        ["AssetChanged"] = ("assets", "id"),
        ["AssetDeleted"] = ("assets", "assetId"),
        ["AssetClosed"] = ("assets", "assetId"),
        ["AssetReopened"] = ("assets", "assetId"),
        ["TradeAdded"] = ("trades", "id"),
        ["TradeChanged"] = ("trades", "id"),
        ["TradeDeleted"] = ("trades", "id"),
        ["AssetValueAdded"] = ("asset_values", "id"),
        ["AssetValueChanged"] = ("asset_values", "id"),
        ["AssetValueDeleted"] = ("asset_values", "id"),
        ["DebtAdded"] = ("debts", "id"),
        ["DebtChanged"] = ("debts", "id"),
        ["DebtDeleted"] = ("debts", "debtId"),
        ["DebtIncreaseAdded"] = ("debt_increases", "id"),
        ["DebtIncreaseDeleted"] = ("debt_increases", "id"),
        ["SnapshotAdded"] = ("snapshots", "id"),
        ["SnapshotChanged"] = ("snapshots", "id"),
        ["SnapshotDeleted"] = ("snapshots", "id"),
        ["YearAdded"] = ("budget_years", "year"),
        ["YearRemoved"] = ("budget_years", "year"),
        ["GoalAdded"] = ("goals", "id"),
        ["GoalChanged"] = ("goals", "id"),
        ["GoalDeleted"] = ("goals", "id"),
        ["LoanAdded"] = ("loans", "id"),
        ["LoanChanged"] = ("loans", "id"),
        ["LoanDeleted"] = ("loans", "loanId"),
        ["LoanPrincipalSet"] = ("loan_principals", "id"),
        ["LoanPrincipalDeleted"] = ("loan_principals", "id"),
        ["LoanPlanChanged"] = ("loan_segments", "id"),
        ["LoanPlanChangeDeleted"] = ("loan_segments", "id"),
        ["LoanPaymentAdded"] = ("loan_payments", "id"),
        ["LoanPaymentUndone"] = ("loan_payments", "id"),
    };

    private static readonly string[] LineFields = ["itemId", "cardId", "debtId", "loanId"];

    /// <summary>The record the row modifies, or null when the kind names none.</summary>
    public static string? Of(string kind, string payload)
    {
        switch (kind)
        {
            case "FamilyMembersChanged":
                return "family";
            case "SettingsChanged":
                return "settings";
            case "SubEntryAdded":
                return null;
        }

        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        switch (kind)
        {
            case "StatementSet":
                return $"statements:{Text(root, "cardId")}:{Text(root, "month")}";
            case "RealizationUndone":
                foreach (var field in LineFields)
                {
                    if (root.TryGetProperty(field, out var line))
                    {
                        return $"cells:{line.GetString()}:{Text(root, "month")}";
                    }
                }

                return null;
        }

        return Keys.TryGetValue(kind, out var key) ? $"{key.Table}:{Text(root, key.Field)}" : null;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() : null;
}
