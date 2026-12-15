const assert = require('node:assert/strict');
const { mandatoryBefore } = require('./proof.cjs');
// Two optional responses converge on the same writer; the epilogue follows it.
const edges = [['start','common'],['common','A'],['common','B'],
  ['A','state'],['B','state'],['state','epilogue']];
assert.deepEqual(mandatoryBefore(['start'], edges, ['state'],
  ['common','A','B','state','epilogue']), ['common']);
// Different writers for one state must be intersected, too.
assert.deepEqual(mandatoryBefore(['start'], [...edges,['B','otherWriter']],
  ['state','otherWriter'], ['common','A','B','epilogue']), ['common']);
// An alternate entry, loops and an unreachable writer cannot manufacture proof.
assert.deepEqual(mandatoryBefore(['start','B'], [...edges,['B','B']],
  ['state'], ['common','A','B']), []);
assert.deepEqual(mandatoryBefore(['start'], edges, ['missing'], ['common']), []);
console.log('Dialogue proof: optional branch, multiple writers, alternate entry, cycle, post-state and unreachable checks passed.');
