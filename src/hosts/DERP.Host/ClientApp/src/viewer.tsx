import { createRoot } from 'react-dom/client';
import { useEffect, useMemo, useState } from 'react';
import { highlightSuccessors } from './highlight';
import {
  Background, BaseEdge, Controls, EdgeLabelRenderer, Handle, MiniMap, Position,
  ReactFlow, type EdgeProps, type NodeProps,
} from '@xyflow/react';
import ELK from 'elkjs/lib/elk-api';
import { layoutDefinition, noX, yesX, type Definition, type GraphEdge, type GraphNode } from './graph';
import '@xyflow/react/dist/style.css';
import './viewer.css';

function DecisionNode({ id, data }: NodeProps<GraphNode>) {
  let className = 'decision-node';
  let caption = 'Decision';
  if (data.outcome) {
    className += ' decision-outcome decision-' + data.tone;
    caption = 'Outcome';
    if (data.tone === 'success') caption = 'Success';
    if (data.tone === 'failure') caption = 'Stopped';
  }
  if (data.start) { className += ' decision-start'; caption = 'Start'; }
  return <div className={className}>
    <Handle type="target" position={Position.Top} />
    <div className="decision-caption">{caption} · {id}</div>
    <div>{data.label}</div>
    {!data.outcome && <>
      <Handle type="source" position={Position.Bottom} id="yes" style={{ left: yesX }} />
      <Handle type="source" position={Position.Bottom} id="no" style={{ left: noX }} />
    </>}
  </div>;
}

function RoutedEdge({ id, data, label, markerEnd }: EdgeProps<GraphEdge>) {
  const points = data?.points ?? [];
  if (!points.length) return null;
  const path = points.map((point, index) => {
    let command = 'L';
    if (index === 0) command = 'M';
    return `${command} ${point.x} ${point.y}`;
  }).join(' ');
  return <>
    <BaseEdge id={id} path={path} markerEnd={markerEnd} />
    <EdgeLabelRenderer><span className={['decision-edge-label', data?.emphasis && 'graph-' + data.emphasis].filter(Boolean).join(' ')}
      style={{ transform: `translate(-50%, 0) translate(${points[0].x}px, ${points[0].y + 12}px)` }}>
      {label}
    </span></EdgeLabelRenderer>
  </>;
}
const nodeTypes = { decision: DecisionNode };
const edgeTypes = { routed: RoutedEdge };

function Viewer({ definition }: { definition: Definition }) {
  const [graph, setGraph] = useState<Awaited<ReturnType<typeof layoutDefinition>>>();
  const [error, setError] = useState(false);
  const [hoveredNode, setHoveredNode] = useState<string | null>(null);
  const [focusedNode, setFocusedNode] = useState<string | null>(null);
  const highlighted = useMemo(() => {
    if (!graph) return undefined;
    return highlightSuccessors(graph.nodes, graph.edges, hoveredNode ?? focusedNode);
  }, [graph, hoveredNode, focusedNode]);
  useEffect(() => {
    let active = true;
    try {
      const worker = new Worker(new URL('./elk-worker.min.js', import.meta.url));
      worker.addEventListener('error', () => { if (active) setError(true); worker.terminate(); });
      const elk = new ELK({ workerFactory: () => worker });
      const timeout = window.setTimeout(() => {
        if (active) setError(true);
        elk.terminateWorker();
      }, 15000);
      layoutDefinition(definition, elk)
        .then((result) => { if (active) setGraph(result); })
        .catch((reason: unknown) => { console.error('Decision graph layout failed', reason); if (active) setError(true); })
        .finally(() => { window.clearTimeout(timeout); elk.terminateWorker(); });
      return () => { active = false; window.clearTimeout(timeout); elk.terminateWorker(); };
    } catch (reason) {
      console.error('Decision graph worker initialization failed', reason);
      setError(true);
    }
  }, [definition]);
  if (error) return <p role="alert">The interactive graph could not be loaded. Use the text alternative below.</p>;
  if (!highlighted) return <p role="status">Laying out decision graph…</p>;
  return <ReactFlow<GraphNode, GraphEdge>
    nodes={highlighted.nodes} edges={highlighted.edges} nodeTypes={nodeTypes} edgeTypes={edgeTypes}
    onNodeMouseEnter={(_, node) => setHoveredNode(node.id)}
    onNodeMouseLeave={() => setHoveredNode(null)}
    onFocusCapture={(event) => {
      const target = event.target;
      if (target instanceof Element) setFocusedNode(target.closest('.react-flow__node')?.getAttribute('data-id') ?? null);
    }}
    onBlurCapture={(event) => {
      const target = event.relatedTarget;
      if (target instanceof Element && event.currentTarget.contains(target))
        setFocusedNode(target.closest('.react-flow__node')?.getAttribute('data-id') ?? null);
      else setFocusedNode(null);
    }}
    fitView fitViewOptions={{ padding: 0.15, maxZoom: 1 }} minZoom={0.1} maxZoom={2}
    nodesDraggable={false} nodesConnectable={false} edgesReconnectable={false}
    deleteKeyCode={null} colorMode="system" onlyRenderVisibleElements={false}
    aria-label={`${definition.id} version ${definition.version} decision graph`}>
    <Background />
    <Controls showInteractive={false} />
    <MiniMap pannable zoomable ariaLabel="Decision graph minimap" />
  </ReactFlow>;
}

const host = document.getElementById('decision-graph');
const payload = document.getElementById('decision-graph-definition');
if (host && payload?.textContent) {
  try {
    const definition = JSON.parse(payload.textContent) as Definition;
    createRoot(host).render(<Viewer definition={definition} />);
  } catch (error) {
    console.error('Decision graph initialization failed', error);
    host.textContent = 'The interactive graph could not be loaded. Use the text alternative below.';
  }
}
