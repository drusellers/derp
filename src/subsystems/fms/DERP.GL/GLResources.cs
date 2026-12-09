using DERP.Abstractions.Resources;
using static DERP.Abstractions.Resources.DataClass;

namespace DERP.ModuleDeclarations;

/// <summary>Owner-contributed business resource definitions, independent of transport adapters.</summary>
public static class GLResources
{
    public static IReadOnlyList<BusinessResourceDefinition> All { get; } = Array.AsReadOnly<BusinessResourceDefinition>(
    [
        R("gl.financial-books", "DERP.GL", "Financial books", DataClass.Configuration, "Legal entity, primary ledger, chart and fiscal-calendar configuration", "Ledger UUID; one primary ledger per legal entity", [], "Explicit USD accrual setup; no implicit periods/balances or multi-company support."),
        R("gl.books-history", "DERP.GL", "Financial setup history", Transaction, "Immutable initialization request and actor receipt", "Command UUID", ["gl.financial-books"], "Audit evidence, not editable configuration.", "gl.financial-books"),
        R("gl.fiscal-definitions", "DERP.GL", "Fiscal definitions", DataClass.Configuration, "Immutable calendar years and months", "Calendar/year/month UUIDs", ["gl.financial-books"], "Posting status belongs to the ledger period, not the shared calendar."),
        R("gl.reports", "DERP.GL", "Financial inquiries", Transaction, "Consistent authorized posted inquiries", "Ledger/date/classification filters", ["gl.journals", "gl.postings"], "Not accounting policy or close certification."),
        R("gl.balances", "DERP.GL", "Ledger balance cache", Transaction, "Rebuildable fiscal-period movement totals", "Ledger/period/account/set grain", ["gl.postings"], "Posting truth is retained journals; cache is not editable."),
        R("gl.dimensions", "DERP.GL", "Financial dimensions", Master, "Optional retained classifications and canonical sets", "Dimension/value/set UUID", ["gl.financial-books"], "Activation controls new posting; history is retained."),
        R("gl.accounts", "DERP.GL", "Chart of accounts", Master, "Stable posting-account identities", "UUID; unique account number", [], "An account is master data even when loaded as setup; posting restrictions still apply."),
        R("gl.periods", "DERP.GL", "Accounting periods", DataClass.Configuration, "Calendar-month definitions and posting locks", "UUID; fiscal year/month", [], "Closing is a command, not arbitrary period editing; does not change balances."),
        R("gl.period-history", "DERP.GL", "Period operation history", Transaction, "Retained create/close/reopen evidence", "Command UUID", ["gl.periods"], "Immutable evidence is distinct from current period configuration.", "gl.periods"),
        R("gl.journals", "DERP.GL", "Journals", Transaction, "Draft journal headers and lines", "UUID; journal number", ["gl.accounts", "gl.periods"], "Drafts are transaction data; posted journals cannot be edited."),
        R("gl.journal-history", "DERP.GL", "Journal command history", Transaction, "Retained validation, cancellation, posting and reversal receipts", "Command UUID", ["gl.journals"], "Immutable actor-bound evidence; no edit/delete surface.", "gl.journals"),
        R("gl.postings", "DERP.GL", "Postings", Transaction, "Immutable posted financial movements", "Posting UUID and journal reference", ["gl.journals", "gl.accounts"], "Created only through posting operations; no generic CRUD.", "gl.journals"),
    ]);

    private const string Scoped = "Scope and inheritance apply; environment/command-line overrides and reload timing can differ from saved database values.";

    private static BusinessResourceDefinition R(string id, string owner, string name, DataClass kind,
        string description, string identity, string[] related, string caveats, string? parent = null) =>
        new(id, owner, name, description, kind, identity, Array.AsReadOnly(related), caveats, parent);
}
