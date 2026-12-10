import assert from 'node:assert/strict';
import test from 'node:test';
import { highlightSuccessors } from '../src/highlight';
import type { GraphEdge, GraphNode } from '../src/graph';

const nodes: GraphNode[] = ['current', 'next', 'later', 'blocked'].map((id) => ({
  id, type: 'decision', position: { x: 0, y: 0 },
  data: { label: id, start: id === 'current', outcome: id === 'blocked', tone: 'neutral' },
}));
const edges: GraphEdge[] = [
  { id: 'current-yes', source: 'current', target: 'next', data: { points: [] } },
  { id: 'current-no', source: 'current', target: 'blocked', data: { points: [] } },
  { id: 'next-yes', source: 'next', target: 'later', data: { points: [] } },
  { id: 'next-no', source: 'next', target: 'blocked', data: { points: [] } },
];

test('highlights only the active step, immediate successors, and its outgoing branches', () => {
  const result = highlightSuccessors(nodes, edges, 'current');
  assert.equal(result.nodes.find((node) => node.id === 'current')?.className, 'graph-current');
  assert.equal(result.nodes.find((node) => node.id === 'next')?.className, 'graph-next');
  assert.equal(result.nodes.find((node) => node.id === 'blocked')?.className, 'graph-next');
  assert.equal(result.nodes.find((node) => node.id === 'later')?.className, 'graph-dimmed');
  assert.deepEqual(result.edges.filter((edge) => edge.data?.emphasis === 'active').map((edge) => edge.id), ['current-yes', 'current-no']);
  assert.equal(result.edges.find((edge) => edge.id === 'next-no')?.className, 'graph-dimmed');
  assert.ok(nodes.every((node) => node.className === undefined));
  assert.ok(edges.every((edge) => edge.data?.emphasis === undefined));
});

test('terminal focus highlights no outgoing branches and clearing restores the original graph', () => {
  const result = highlightSuccessors(nodes, edges, 'blocked');
  assert.equal(result.nodes.filter((node) => node.className === 'graph-current').length, 1);
  assert.equal(result.nodes.filter((node) => node.className === 'graph-next').length, 0);
  assert.ok(result.edges.every((edge) => edge.data?.emphasis === 'dimmed'));
  const reset = highlightSuccessors(nodes, edges, null);
  assert.equal(reset.nodes, nodes);
  assert.equal(reset.edges, edges);
});
