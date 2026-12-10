import assert from 'node:assert/strict';
import test from 'node:test';
import ELK from 'elkjs/lib/elk.bundled.js';
import { layoutDefinition, outcomeTone, type Definition } from '../src/graph';

const definition: Definition = {
  id: 'Example', version: 2, start: 'allowed',
  nodes: [
    { id: 'allowed', label: 'Actor permitted?', yes: 'draft', no: 'denied' },
    { id: 'draft', label: 'Draft order?', yes: 'valid', no: 'blocked' },
    { id: 'valid', label: 'A long decision label that must wrap without changing the source definition or losing its branches?', yes: 'done', no: 'blocked' },
  ],
  outcomes: [{ id: 'done', label: 'Complete' }, { id: 'blocked', label: 'Blocked' }, { id: 'denied', label: 'Denied' }],
};

test('ELK preserves definition identity, every branch, fixed ports, and nonoverlapping nodes', async () => {
  const input = structuredClone(definition);
  const graph = await layoutDefinition(definition, new ELK());
  assert.deepEqual(definition, input);
  assert.equal(graph.nodes.length, definition.nodes.length + definition.outcomes.length);
  assert.equal(graph.edges.length, definition.nodes.length * 2);
  assert.equal(graph.nodes.find((node) => node.id === definition.start)?.data.start, true);
  for (const node of graph.nodes) {
    assert.equal(node.draggable, false);
    assert.equal(node.deletable, false);
    assert.equal(node.connectable, false);
    for (const other of graph.nodes.filter((other) => other.id !== node.id)) {
      const separate = node.position.x + node.width! <= other.position.x
        || other.position.x + other.width! <= node.position.x
        || node.position.y + node.height! <= other.position.y
        || other.position.y + other.height! <= node.position.y;
      assert.ok(separate, `${node.id} overlaps ${other.id}`);
    }
  }
  for (const decision of definition.nodes) {
    for (const [branch, target] of [['yes', decision.yes], ['no', decision.no]]) {
      const edge = graph.edges.find((edge) => edge.id === `${decision.id}-${branch}`)!;
      assert.equal(edge.target, target);
      assert.equal(edge.sourceHandle, branch);
      assert.equal(edge.label?.toString().toLowerCase(), branch);
      const source = graph.nodes.find((node) => node.id === decision.id)!;
      const destination = graph.nodes.find((node) => node.id === target)!;
      const points = edge.data!.points;
      assert.equal(points[0].y, source.position.y + source.height!);
      assert.equal(points.at(-1)!.y, destination.position.y);
      for (const point of points) assert.ok(Number.isFinite(point.x) && Number.isFinite(point.y));
      for (let i = 1; i < points.length; i++)
        assert.ok(points[i].x === points[i - 1].x || points[i].y === points[i - 1].y, 'Edges should be orthogonal');
    }
  }
});

test('outcome colors use known semantic IDs and leave unfamiliar outcomes neutral', () => {
  for (const id of ['blocked', 'denied', 'rejected', 'error', 'failed']) assert.equal(outcomeTone(id), 'failure');
  for (const id of ['accepted', 'ready', 'posted', 'cancelled', 'converted', 'applied']) assert.equal(outcomeTone(id), 'success');
  assert.equal(outcomeTone('future_outcome'), 'neutral');
});

test('layout errors propagate so the viewer can show its fallback', async () => {
  await assert.rejects(layoutDefinition(definition, { layout: async () => { throw new Error('Layout failed'); } }), /Layout failed/);
});
