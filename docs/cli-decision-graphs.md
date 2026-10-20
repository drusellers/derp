# Discover operations and export decision graphs

These commands are **offline**: no database connection, actor, account mappings,
migrations or running host are required. They export the existing executable
versioned definitions, not a second hand-maintained workflow diagram.

```sh
mise run cli -- sales operations
mise run cli -- purchasing operations --json
mise run cli -- stock operations

mise run cli -- sales graph SubmitOrder
mise run cli -- sales graph CloseOrder --version 1
mise run cli -- purchasing graph ReceivePurchaseOrder --version 2
mise run cli -- purchasing graph PrepareVendorInvoice --json
mise run cli -- stock graph StockPosting --version 1
```

`operations` reports the process/domain verb, source, target, effect, graph identity
and **current** graph version. It is a domain catalog, not a promise that every
operation already has a CLI execution command. For example, purchasing scheduling
is discoverable even though its CLI maintenance is on the TODO list. The `sales`
catalog includes AR; `purchasing` includes AP. Stock lists four operation names
sharing one `StockPosting` graph.

`graph` accepts an exact domain verb, not the CLI spelling: `SubmitOrder`, not
`submit`. Stock accepts its shared graph ID (`StockPosting`) or any of `Receipt`,
`Issue`, `Adjustment`, `Transfer`. Version is optional and defaults to the current
supported definition. Explicit unknown operations or versions fail with exit 2;
there is no silent fallback to a newer/older graph.

## Export formats

Without `--json`, output is raw **Mermaid source**, with no Markdown fence, terminal
wrapping, table formatting or extra source header. Redirect it directly:

```sh
mise run cli -- sales graph CloseOrder --version 2 > close-order.mmd
mise run cli -- purchasing graph PrepareVendorInvoice --version 1 > old-matching.mmd
mise run cli -- stock graph StockPosting --json > stock-posting.json
```

Mise task diagnostics go to stderr. The graph body goes to stdout. `--json` returns
the structured definition (`id`, `version`, `start`, `nodes`, `outcomes`), not a JSON
string containing Mermaid. Renderers can use either format; no external Mermaid
renderer or browser is launched. Graph commands are read-only and install nothing.

For retained evidence, select its recorded graph identity/version. For example,
Sales Close/Cancel have archived v1 and current v2; purchasing business graphs have
archived v1 and current v2, while purchasing scheduling is v1. Stock currently has
only v1. Current discovery reports versions from the actual definitions, not a
hard-coded assumption that every graph uses the same version. Old evidence is not
rewritten when exporting a current diagram.

## Definitions, previews, evidence and lineage are different

- **Graph definition:** static supported decision structure; does not evaluate a
  particular document, authorize execution or mutate configuration.
- **Preview/actions:** evaluate current document/request facts through existing
  domain inspection APIs; advisory, not a stock reservation or execution guarantee.
- **History/evidence:** retained results from actual commands, not today's graph
  run against today's masters. `stock movement evidence <uuid>` renders original
  Stock facts and trace; sales/purchasing history retains its process evidence.
- **Lineage/fulfillment:** linked business documents and independently derived
  progress, not an accounting-date snapshot or policy definition.

Not every validation rule is a decision node: canonical request validation,
authorization and transactional constraints still apply at their existing
boundaries. In particular Stock authorization occurs outside its four-node posting
graph. Exports do not add a policy editor, database-configurable workflow engine or
new business behavior. See [decision-graph design](decision-graphs.md).
