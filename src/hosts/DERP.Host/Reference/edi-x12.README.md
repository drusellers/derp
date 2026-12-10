# X12 display reference

Edit [`edi-x12.yaml`](edi-x12.yaml) to change the names and explanations shown by
`/edi/upload`. The host reads it once per request: save the YAML and reload or re-upload
to see the change. No code edit, rebuild or restart is needed. Published deployments
include the YAML at `Reference/edi-x12.yaml`; edit or deploy that file on the server.

```yaml
formatVersion: 1
description: Human-readable scope and limitations of this catalog.
segments:
  PO1:
    name: Baseline Item Data
    description: One purchase-order line.
    elements:
      3:
        name: Unit or Basis for Measurement Code
        description: Unit for the quantity in PO102.
        codes:
          "EA": Each
```

- `elements` keys are **one-based positions**. PO1 position 3 is **PO103**, not PO13.
- Quote code keys (`"00"`, `"01"`, `"850"`) so leading zeroes and identifiers remain intact.
- Code meanings are scoped to a specific segment/element, never a global code dictionary.
- YAML anchors/aliases can share repeated definitions (for example PO1 product-ID pairs).
- Text is plain text and HTML-escaped when rendered. Do not put HTML or Markdown in labels.
- Segment and element names/descriptions are required for documented entries. Unknown fields,
  duplicate keys, invalid positions and missing names are errors, not silently ignored typos.
- Omit undocumented elements or code meanings. Unknown data still renders with its raw identifier
  and value; partial reference coverage must never prevent valid X12 inspection.

This is a **curated display reference**, not a complete licensed X12 dictionary, a transaction
schema, a partner implementation guide or an import mapping. Names and usage can vary by
release; descriptions call out important differences such as ISA11 and older N1 naming.
No required/optional status, business policy, loop inference or validation is derived from it.
For release- or partner-specific semantics beyond these common labels, add explicit context-aware
catalog selection before introducing conflicting definitions.

Checks: `dotnet test tests/DERP.Web.Tests --filter 'FullyQualifiedName~X12ReferenceCatalogTests|FullyQualifiedName~Edi_upload'`.
