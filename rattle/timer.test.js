const { spawn } = require('node:child_process');
const { once } = require('node:events');
const { join } = require('node:path');
const { createInterface } = require('node:readline');
const assert = require('node:assert/strict');
const test = require('node:test');

const binary = join(__dirname, process.platform === 'win32' ? 'timer.exe' : 'timer-linux');

test('one live reply per command, including across pauses and restarts', { timeout: 5000 }, async t => {
  const child = spawn(binary, { windowsHide: true, stdio: ['pipe', 'pipe', 'inherit'] });
  t.after(() => child.kill());
  const closed = once(child, 'close');
  const lines = createInterface({ input: child.stdout })[Symbol.asyncIterator]();
  for (const [command, expected] of [
    ['tick 0', 'idle 25 1500000'],
    ['pause 1', 'idle 25 1500000'],
    ['set 99', 'idle 99 5940000'],
    ['set 100', 'idle 99 5940000'],
    ['set 0', 'idle 99 5940000'],
    ['set 1.5', 'idle 99 5940000'],
    ['set -1', 'idle 99 5940000'],
    ['set 1', 'idle 1 60000'],
    ['start 5000', 'work 1 60000'],
    ['start 5010', 'work 1 60000'],
    ['set 2', 'work 1 60000'],
    ['tick 6000', 'work 1 59000'],
    ['pause 6250', 'paused 1 58750'],
    ['set 5', 'paused 1 58750'],
    ['tick 90000', 'paused 1 58750'],
    ['start 100000', 'work 1 58750'],
    ['tick 158749', 'work 1 1'],
    ['tick 158750', 'finish 1 0'],
    ['tick 158751', 'finish 1 0'],
    ['start 200000', 'work 1 60000'],
    ['pause 260001', 'finish 1 0'],
    ['set 3', 'idle 3 180000'],
    ['start 5000000000', 'work 3 180000'],
    ['pause 5000000050', 'paused 3 179950'],
    ['reset 5000000051', 'idle 3 180000'],
    ['start 5000000052', 'work 3 180000'],
    ['reset 5000000053', 'idle 3 180000'],
    ['tick 5000200000', 'idle 3 180000'],
  ]) {
    child.stdin.write(command + '\r\n');
    assert.equal((await lines.next()).value, expected, command);
  }
  child.stdin.end();
  assert.deepEqual(await closed, [0, null]);
  assert.equal((await lines.next()).done, true);
});
