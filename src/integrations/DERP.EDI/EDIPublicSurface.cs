using DERP.Abstractions.Modules;

namespace DERP.ModuleDeclarations;

/// <summary>Explicit code-owned application methods and legacy authorization mappings. Never invokes or discovers handlers.</summary>
public static class EDIPublicSurface
{
    public static IReadOnlyList<ModuleOperationDefinition> Operations { get; } = Array.AsReadOnly<ModuleOperationDefinition>(
    [
        ModuleOperation.ForMethod(typeof(global::DERP.EDI.TradingPartnerFileStore), "edi.trading-partner-file-store.list", "List",
            "List through DERP.EDI.TradingPartnerFileStore. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.EDI.TradingPartnerFileStore.List),
            []),
        ModuleOperation.ForMethod(typeof(global::DERP.EDI.TradingPartnerFileStore), "edi.trading-partner-file-store.save", "Save",
            "Save through DERP.EDI.TradingPartnerFileStore. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Command, nameof(global::DERP.EDI.TradingPartnerFileStore.Save),
            [typeof(global::DERP.EDI.TradingPartner), typeof(global::System.Guid), typeof(global::System.Boolean), typeof(global::System.String)]),
        ModuleOperation.ForMethod(typeof(global::DERP.EDI.X12Codec), "edi.x12-codec.read", "Read",
            "Read through DERP.EDI.X12Codec. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.EDI.X12Codec.Read),
            [typeof(global::System.String)]),
        ModuleOperation.ForMethod(typeof(global::DERP.EDI.X12Codec), "edi.x12-codec.write", "Write",
            "Write through DERP.EDI.X12Codec. Contract inventory is not execution authorization or a host-availability guarantee.", ModuleOperationKind.Query, nameof(global::DERP.EDI.X12Codec.Write),
            [typeof(global::DERP.EDI.X12Document)]),
    ]);
    public static IReadOnlyList<ModulePermissionDefinition> Permissions { get; } = Array.AsReadOnly<ModulePermissionDefinition>(
    [

    ]);
}
