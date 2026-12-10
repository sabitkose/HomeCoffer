using HomeCoffer.Data;
using HomeCoffer.Domain.Family;
using HomeCoffer.Sync.Crypto;

namespace HomeCoffer.App.Setup;

/// <summary>What the sync steps and the join path need from the window: the staging database and a folder picker (null when cancelled).</summary>
public sealed record SetupSyncHost(BudgetDatabase Staging, Func<Task<string?>> PickFolder, Func<Task<byte[]?>>? PickBackup = null);

/// <summary>The folder and family key of a household this device now belongs to.</summary>
public sealed record SetupSync(string FolderPath, FamilyKey Key);

/// <summary>What the wizard decided that is device-local and so lives outside the staging database.</summary>
public sealed record SetupOutcome(SetupSync? Sync, FamilyMemberId? DeviceMember, FamilyKey? BackupKey = null);
