// Control-flow proof only. Data bindings must be removed by the graph adapter.
// A node is mandatory iff removing it makes every writer of the observed state
// unreachable from every entry. Writers themselves are excluded (strictly before).
function reachable(entries, edges, removed) {
  const seen = new Set(), pending = [...entries];
  while (pending.length) {
    const node = pending.pop();
    if (node === removed || seen.has(node)) continue;
    seen.add(node);
    for (const [from, to] of edges) if (from === node) pending.push(to);
  }
  return seen;
}
function mandatoryBefore(entries, edges, writers, candidates) {
  const reachableNodes = reachable(entries, edges);
  if (!writers.length || writers.some(n => !reachableNodes.has(n))) return [];
  return candidates.filter(node => !writers.includes(node) &&
    !writers.some(writer => reachable(entries, edges, node).has(writer)));
}
module.exports = { reachable, mandatoryBefore };
