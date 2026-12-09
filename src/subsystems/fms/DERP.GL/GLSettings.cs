using DERP.Abstractions.Modules;
using DERP.GL;

namespace DERP.ModuleDeclarations;

internal static class GLSettings
{
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } =
    [
        new("AccountingPeriod." + nameof(AccountingPeriod.Status), "Posting period status", "AccountingPeriodStatus",
            "Open permits postings dated in the period; Closed blocks new postings without changing balances or certifying reconciliation.",
            ModuleSettingKind.Record, "Per accounting period (calendar month)", "Open when a year is explicitly created",
            "Open or Closed. Change only through authorized close/reopen commands with a reason and concurrency checks; not arbitrary record editing. Missing periods are not implicitly open.",
            "Finance → Accounting periods")
    ];
}
