namespace DERP.EDI;

/// <summary>Document-specific support, distinct from generic envelope round-tripping.</summary>
public sealed record X12SupportEntry(string Code, string Name, string Area);

public static class X12SupportCatalog
{
    public static IReadOnlyList<X12SupportEntry> Documents { get; } = Array.AsReadOnly<X12SupportEntry>([
        new("997", "Functional Acknowledgment", "Technical acknowledgments"),
        new("999", "Implementation Acknowledgment", "Technical acknowledgments"),
        new("TA1", "Interchange Acknowledgment (interchange-level segment)", "Technical acknowledgments"),
        new("850", "Purchase Order", "Orders"),
        new("855", "Purchase Order Acknowledgment", "Orders"),
        new("860", "Purchase Order Change Request — Buyer Initiated", "Orders"),
        new("865", "Purchase Order Change Acknowledgment/Request — Seller Initiated", "Orders"),
        new("856", "Ship Notice/Manifest (ASN)", "Fulfillment and inventory"),
        new("861", "Receiving Advice/Acceptance Certificate", "Fulfillment and inventory"),
        new("846", "Inventory Inquiry/Advice", "Fulfillment and inventory"),
        new("940", "Warehouse Shipping Order", "Fulfillment and inventory"),
        new("945", "Warehouse Shipping Advice", "Fulfillment and inventory"),
        new("943", "Warehouse Stock Transfer Shipment Advice", "Fulfillment and inventory"),
        new("944", "Warehouse Stock Transfer Receipt Advice", "Fulfillment and inventory"),
        new("810", "Invoice", "Billing and settlement"),
        new("812", "Credit/Debit Adjustment", "Billing and settlement"),
        new("820", "Payment Order/Remittance Advice", "Billing and settlement"),
        new("824", "Application Advice", "Billing and settlement"),
        new("830", "Planning Schedule with Release Capability", "Manufacturing planning"),
        new("862", "Shipping Schedule", "Manufacturing planning"),
        new("840", "Request for Quotation", "Manufacturing planning"),
        new("843", "Response to Request for Quotation", "Manufacturing planning"),
        new("832", "Price/Sales Catalog", "Manufacturing planning")
    ]);
}
