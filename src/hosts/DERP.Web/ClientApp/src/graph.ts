import type { ElkNode } from 'elkjs/lib/elk-api';
import { MarkerType, type Edge, type Node } from '@xyflow/react';

export type Definition = {
  id: string;
  version: number;
  start: string;
  nodes: { id: string; label: string; yes: string; no: string }[];
  outcomes: { id: string; label: string }[];
};
export type OutcomeTone = 'success' | 'failure' | 'neutral';

// Presentation only: use stable outcome IDs, never infer success from labels or branch direction.
export function outcomeTone(id: string): OutcomeTone {
  if (['blocked', 'denied', 'rejected', 'error', 'failed'].includes(id)) return 'failure';
  if ([
    'accepted', 'ready', 'created', 'edited', 'assigned', 'delivery_set', 'calculated',
    'shipped', 'scheduled', 'prepared', 'cancelled', 'recorded', 'posted', 'applied',
    'revised', 'closed', 'received', 'refreshed', 'converted', 'answered',
  ].includes(id)) return 'success';
  return 'neutral';
}

export type GraphNode = Node<{ label: string; start: boolean; outcome: boolean; tone: OutcomeTone }, 'decision'>;
export type Point = { x: number; y: number };
export type GraphEdge = Edge<{ points: Point[]; emphasis?: 'active' | 'dimmed' }, 'routed'>;
export type LayoutEngine = { layout(graph: ElkNode): Promise<ElkNode> };
export const nodeWidth = 320;
export const yesX = 100;
export const noX = 220;

export async function layoutDefinition(definition: Definition, elk: LayoutEngine) {
  const decisions = new Set(definition.nodes.map((node) => node.id));
  const nodes: GraphNode[] = [...definition.nodes, ...definition.outcomes].map((node) => {
    const outcome = !decisions.has(node.id);
    return {
      id: node.id,
      type: 'decision',
      position: { x: 0, y: 0 },
      width: nodeWidth,
      height: Math.max(120, 65 + Math.ceil(node.label.length / 30) * 20),
      data: { label: node.label, start: node.id === definition.start, outcome, tone: outcomeTone(node.id) },
      draggable: false,
      connectable: false,
      deletable: false,
      ariaLabel: `${node.id}: ${node.label}`,
    };
  });
  const edges: GraphEdge[] = definition.nodes.flatMap((node) => [
    { id: `${node.id}-yes`, source: node.id, sourceHandle: 'yes', target: node.yes, label: 'Yes', type: 'routed' },
    { id: `${node.id}-no`, source: node.id, sourceHandle: 'no', target: node.no, label: 'No', type: 'routed' },
  ]);
  const result = await elk.layout({
    id: 'root',
    layoutOptions: {
      'elk.algorithm': 'layered',
      'elk.direction': 'DOWN',
      'elk.edgeRouting': 'ORTHOGONAL',
      'elk.spacing.nodeNode': '65',
      'elk.layered.spacing.nodeNodeBetweenLayers': '90',
      'elk.layered.spacing.edgeNodeBetweenLayers': '30',
    },
    children: nodes.map((node) => {
      const ports = [{ id: `${node.id}-in`, x: nodeWidth / 2, y: 0, width: 0, height: 0 }];
      if (!node.data.outcome) {
        ports.push({ id: `${node.id}-yes`, x: yesX, y: node.height!, width: 0, height: 0 });
        ports.push({ id: `${node.id}-no`, x: noX, y: node.height!, width: 0, height: 0 });
      }
      return {
        id: node.id, width: node.width, height: node.height,
        layoutOptions: { 'elk.portConstraints': 'FIXED_POS' }, ports,
      };
    }),
    edges: edges.map((edge) => ({ id: edge.id, sources: [edge.id], targets: [`${edge.target}-in`] })),
  });
  const positions = new Map(result.children?.map((node) => [node.id, node]));
  const routes = new Map(result.edges?.map((edge) => [edge.id, edge]));
  return {
    nodes: nodes.map((node) => {
      const position = positions.get(node.id);
      if (position?.x === undefined || position.y === undefined) throw new Error('Missing node layout.');
      return { ...node, style: { width: node.width, height: node.height }, position: { x: position.x, y: position.y } };
    }),
    edges: edges.map((edge): GraphEdge => {
      const section = routes.get(edge.id)?.sections?.[0];
      if (!section) throw new Error('Missing edge layout.');
      return {
        ...edge, deletable: false, reconnectable: false,
        markerEnd: { type: MarkerType.ArrowClosed, color: 'var(--text-secondary)' },
        data: { points: [section.startPoint, ...(section.bendPoints ?? []), section.endPoint] },
      };
    }),
  };
}
