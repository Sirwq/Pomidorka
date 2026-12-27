const test = require('node:test');
const assert = require('node:assert/strict');
const Pomodoro = require('./timer.js');

test('defaults to 25 minutes and accepts only integers from 1 to 99', () => {
  const timer = new Pomodoro();
  assert.equal(timer.state, 'idle');
  assert.equal(timer.minutes, 25);
  assert.equal(timer.remaining, 1500);
  timer.pause(100);
  assert.equal(timer.tick(200), false);
  for (const n of [0, -1, 100, 1.5, '5', NaN, Infinity, null]) {
    timer.setMinutes(n);
    assert.equal(timer.minutes, 25);
  }
  for (const n of [1, 99]) {
    timer.setMinutes(n);
    assert.equal(timer.minutes, n);
    assert.equal(timer.remaining, n * 60);
  }
});

test('delayed ticks follow the original deadline and signal completion once', () => {
  const timer = new Pomodoro();
  timer.setMinutes(1);
  timer.start(5000);
  timer.start(6000);
  timer.setMinutes(2);
  assert.equal(timer.state, 'work');
  assert.equal(timer.minutes, 1);
  assert.equal(timer.tick(6000), false);
  assert.equal(timer.remaining, 59);
  assert.equal(timer.tick(64999), false);
  assert.equal(timer.remaining, 1);
  assert.equal(timer.tick(81000), true);
  assert.equal(timer.state, 'finish');
  assert.equal(timer.remaining, 0);
  assert.equal(timer.tick(82000), false);
});

test('pause preserves fractional seconds and locks duration until reset', () => {
  const timer = new Pomodoro();
  timer.setMinutes(1);
  timer.start(0);
  timer.pause(1250);
  timer.pause(5000);
  timer.setMinutes(5);
  assert.equal(timer.state, 'paused');
  assert.equal(timer.minutes, 1);
  assert.equal(timer.tick(90000), false);
  assert.equal(timer.remaining, 59);
  timer.start(100000);
  assert.equal(timer.tick(158749), false);
  assert.equal(timer.tick(158750), true);
});

test('a late pause finishes the session and finish allows restart or editing', () => {
  const timer = new Pomodoro();
  timer.setMinutes(1);
  timer.start(0);
  timer.pause(60001);
  assert.equal(timer.state, 'finish');
  assert.equal(timer.tick(60002), false);
  timer.start(70000);
  assert.equal(timer.state, 'work');
  assert.equal(timer.remaining, 60);
  assert.equal(timer.tick(130000), true);
  timer.setMinutes(2);
  assert.equal(timer.state, 'idle');
  assert.equal(timer.remaining, 120);
});

test('reset cancels running and paused sessions and keeps the selected duration', () => {
  const timer = new Pomodoro();
  timer.setMinutes(3);
  for (const paused of [false, true]) {
    timer.start(0);
    timer.tick(3000);
    if (paused) timer.pause(4000);
    timer.reset();
    assert.equal(timer.tick(200000), false);
    assert.equal(timer.state, 'idle');
    assert.equal(timer.remaining, 180);
  }
});
