# Financial dimensions

Optional GL-owned classifications supplement the account. Define dimensions and values at `/finance/dimensions`; a dimension has its own canonical detail route. Codes are normalized, names and identities retained, activation changes use expected versions. Nothing makes dimensions mandatory or assigns defaults from a questionnaire.

Create/find a canonical set containing at most one value per dimension. Input order does not matter. The explicit `_` empty set represents unclassified posting; posting fills it atomically. Ledger/set and legal-entity/value ownership are checked in .NET and PostgreSQL. Sets and members are immutable after their creation transaction. Source-compatible journal lines may omit classifications.

Choose an existing set when appending a manual journal line. JSON lines accept `dimensionSetId`; CLI add-line accepts `--dimension-set`. New posting locks dimension/value rows against deactivation and rejects inactive classifications. An exact authorized reversal retains the original set, even after deactivation. Historical labels remain available. Validation is advisory; posting rechecks current activation.

CLI `gl dimension list|create|create-value|set|activate|activate-value`: writes take typed `--file` JSON (or `-` stdin). Bodies match CreateDimension, CreateDimensionValue, ResolveDimensionSet and SetDimensionActivation contracts. Normal connection/actor requirements apply. HTTP `/api/fms/gl/dimensions`, `/dimension-values`, `/dimension-sets` and activation actions call the same owner operations; writes require antiforgery. ReadDimensions/MaintainDimensions never grant ledger/configuration access by themselves.

Trial balance and account-ledger queries accept an exact dimension-set filter; subsequent statement/detail inquiries preserve that filter. A filtered slice can be unbalanced when only one side of an entry carries that classification—do not fabricate balancing lines. FDD financial-dimensions v1 records reviewed intent only, not record creation or permission grants.

The additive migration classifies retained undimensioned lines with their ledger's empty set; it invents no department/project assignments. Deployed guards protect ownership, canonical identity, history and exact reversal classifications. Only disposable test databases have been migrated by implementation checks.
