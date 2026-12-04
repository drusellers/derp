# Role-driven workspace navigation

Work as now selects navigation as well as role work queues and record layouts. A workspace remains shared presentation configuration, never a permission role. Review the [workspace list](/settings/workspaces), then open a workspace detail page to maintain its groups and role bindings.

```fdd-definition
{"formatVersion":1,"id":"workspace-navigation","version":2,"bindingVersion":1,"title":"Role-driven workspace navigation"}
```

## audiences
Who will use each workspace, and which pages do they need frequently?

**Mapping notes:** The review-note binding records explicitly human-reviewed intent only. It creates no audience, workspace, permission or role. Maintain workspace names, active state and groups in the workspace detail editor under /settings/workspaces. These belong to the existing ui.workspace_navigation JSONB aggregate, not raw configuration keys.

```fdd-question
{"id":"audiences","kind":"essay","required":true,"binding":"review-note"}
```

## grouping
How should the pages be grouped and ordered? Which workspaces should be kept, renamed or deactivated?

**Mapping notes:** Record reviewed intent, then implement it explicitly in the detail editor. At least one workspace must remain active. Destinations and labels remain code-owned. Applying this questionnaire creates no workspace definitions or business settings. DatabaseConfigured records reviewed intent, not verified sidebar readiness.

```fdd-question
{"id":"grouping","kind":"essay","required":true,"binding":"review-note"}
```

## role-bindings
Which Work as roles should use each workspace?

**Mapping notes:** Record a reviewed mapping using the existing eight presentation roles. A workspace can serve several roles, but a role can be explicitly bound to only one workspace. In a workspace detail editor, checking a role and saving atomically moves that binding from any other workspace; unchecked roles become unassigned. Bindings are stored as roleIds on workspace definitions in ui.workspace_navigation and use the same aggregate revision as navigation edits. The interview never applies this mapping. Unassigned roles use their starter workspace; inactive or absent starters fall back to the first active workspace. Old saved definitions without roleIds remain readable with those starter fallbacks. The former independent workspace cookie is ignored and the sidebar picker is removed. Work as remains a public presentation preference, not IAM or authorization.

```fdd-question
{"id":"role-bindings","kind":"essay","required":true,"binding":"review-note"}
```
