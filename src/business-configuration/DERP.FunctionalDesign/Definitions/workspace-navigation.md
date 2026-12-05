# Workspace navigation

A workspace is a shared arrangement of navigation links, not a security role. Choose a workspace independently of Work as, which continues to select work queues and record layouts. Maintain definitions at [Settings → Workspace navigation](/settings/workspaces).

```fdd-definition
{"formatVersion":1,"id":"workspace-navigation","version":1,"bindingVersion":1,"title":"Workspace navigation"}
```

## audiences
Who will use each workspace, and which pages do they need frequently?

**Mapping notes:** This essay uses the existing review-note binding. It records human-reviewed intent only. Review each answer with a rationale; no names, audiences, roles, permissions or links are inferred or written. The shared editor owns workspace definitions in ui.workspace_navigation; this interview never edits that table or raw configuration keys.

```fdd-question
{"id":"audiences","kind":"essay","required":true,"binding":"review-note"}
```

## grouping
How should the pages be grouped and ordered? Explain which starter workspaces to keep, rename or deactivate.

**Mapping notes:** Record a reviewed grouping decision, then explicitly implement it in /settings/workspaces. At least one workspace must remain active. Catalog IDs and destinations remain code-owned. Applying this interview records the reviewed decision only and creates no workspace configuration or business settings. DatabaseConfigured means intent was reviewed, not that the sidebar was configured or tested. Check the actual editor and browser separately. No personal workspaces or Work as defaults are configured in this slice.

```fdd-question
{"id":"grouping","kind":"essay","required":true,"binding":"review-note"}
```
