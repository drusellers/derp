import type { GraphEdge, GraphNode } from './graph';

// Only immediate successors: shared destinations must not light up other incoming branches.
export function highlightSuccessors(nodes: GraphNode[], edges: GraphEdge[], activeId: string | null) {
  if (!activeId) return { nodes, edges };
  const nextIds = new Set(edges.filter((edge) => edge.source === activeId).map((edge) => edge.target));
  return {
    nodes: nodes.map((node) => {
      let className = 'graph-dimmed';
      if (node.id === activeId) className = 'graph-current';
      else if (nextIds.has(node.id)) className = 'graph-next';
      return { ...node, className };
    }),
    edges: edges.map((edge): GraphEdge => {
      let emphasis: 'active' | 'dimmed' = 'dimmed';
      if (edge.source === activeId) emphasis = 'active';
      let markerEnd = edge.markerEnd;
      if (emphasis === 'active' && typeof markerEnd === 'object')
        markerEnd = { ...markerEnd, color: 'var(--action-link-fg)' };
      return { ...edge, className: 'graph-' + emphasis, markerEnd, data: { ...edge.data!, emphasis } };
    }),
  };
}
