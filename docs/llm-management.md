# LLM management

`DERP.Llm` owns schema `llm`. **Setup → LLM management** groups overview, provider, model/price and profile subitems. `/llm` is a management capability, not a generic settings editor.
It manages policy and resolves configurations; general inference, agent delegation, fallback,
usage billing and scheduled catalog refresh are not implemented.

## Operator workflow

1. Apply deployment migrations explicitly (never at web startup).
2. Refresh public metadata using the existing CLI:
   ```sh
   dotnet run --project src/hosts/DERP.CLI -- llm catalog refresh --actor YOUR_NAME --json
   dotnet run --project src/hosts/DERP.CLI -- llm catalog status --json
   ```
   Set `ConnectionStrings__Derp` or pass `--connection`. Refresh requires an audit actor.
   Failed refresh returns a nonzero exit code while retaining the previous catalog.
3. Save OpenAI, Kimi or Jev endpoints/keys at `/llm/providers`.
4. At `/llm/models`, approve multiple exact model IDs for each connection. Catalog mappings
   must match the endpoint. Custom models need explicit text-output declarations; manual
   capabilities/efforts/prices are operator claims with visible provenance.
5. Create a named environment-scoped profile at `/llm/profiles`. Select exactly one frontline
   System One and zero or more named System Two specialists. A model can occupy both roles.
   To allow low/high effort on a specialist, add two named entries with those explicit efforts.
6. Explicitly select the default profile. Its System One becomes the default System One.
   Missing credentials are separate from policy validity; saving makes no inference request.
7. Optional billable diagnostics use a selected approved saved model and saved credentials,
   not unsaved input or effective host overrides. Each test sends one bounded request.

## Legacy transition and FDD

Existing `Llm:DefaultProvider` and `Llm:Providers:{provider}:Model` values remain untouched but
are not authoritative for profiles. No migration auto-approves models, guesses capabilities or
creates a default. The provider screen shows legacy model suggestions for explicit operator
review. Existing base URLs/API keys retain inheritance and explicit-clear semantics.
`/settings/llm` redirects GETs to management and rejects old POSTs (with antiforgery retained).

FDD `llm-configuration` v3 records reviewed use, ownership, custom-metadata policy and default
profile intent only. It writes no approval, profile or executable default. Follow the links to
management for actual authorized configuration. v1/v2 remain immutable and retain their
legacy provider-preference mapping; applying them cannot change a profile default.
Never put keys into interview answers, notes or exports.

## Catalog, prices and security

The only source is `https://models.dev/api.json`; no credentials or connection data are sent.
Downloads are bounded to 16 MiB and ten seconds. A PostgreSQL session advisory lock serializes
fetch/publication across processes; network work is outside database transactions. Publication
is atomic; unchanged metadata keeps its versions. Removed models remain for references.
Web catalog reads are database-only and become current without a process restart.

Base token rates are USD per million tokens (see [upstream documentation](https://github.com/anomalyco/models.dev)).
Input, output, cache-read and cache-write rates preserve decimal precision. Absent is unknown,
not zero. Complete metadata retains tiers, additional price dimensions, dates, limits and
capabilities. Base prices are estimates, not complete account-specific invoices. Catalog
presence does not mean account access. Explicit manual overrides never get replaced by refresh.

Approvals bind environment + provider + normalized API root + exact model ID. Endpoint changes
(including host overrides) block profile resolution until reviewed. Catalog disappearance or
deprecation warns; explicit revocation blocks referencing profiles without deleting them.
No silent fallback. Effort labels come only from explicit catalog/manual allowlists; a reasoning
flag alone does not establish supported efforts. Omitted effort means provider default.
`Resolve(environment, profileName?)` returns exact selections, provenance, policy version,
credential-presence booleans and structured errors, never keys. Revalidate when used: a resolved
snapshot is not an indefinitely valid execution permission.

`ReadLlm`, `ManageLlm`, `RefreshLlmCatalog`, existing configuration permissions and
`TestLlmConnection` are checked independently. Writes require an actor, expected versions,
transactions and audit stamps. The CLI is trusted local administration. Web authorization
remains permissive development authorization; this is not a production access-control rollout.
Keys remain plaintext in the central Configuration database by existing explicit policy;
protect database access/backups and do not expose the dev host publicly.
