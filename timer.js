class Pomodoro {
  #deadline = null;
  #remainingMs;

  constructor() {
    this.minutes = 25;
    this.reset();
  }

  get remaining() {
    return Math.ceil(this.#remainingMs / 1000);
  }

  setMinutes(n) {
    if (this.state !== 'idle' && this.state !== 'finish') return;
    if (!Number.isInteger(n) || n < 1 || n > 99) return;
    this.minutes = n;
    this.reset();
  }

  start(now) {
    if (this.state === 'work') return;
    if (this.state === 'finish') this.reset();
    this.#deadline = now + this.#remainingMs;
    this.state = 'work';
  }

  pause(now) {
    if (this.state !== 'work' || this.tick(now)) return;
    this.#deadline = null;
    this.state = 'paused';
  }

  reset() {
    this.#deadline = null;
    this.#remainingMs = this.minutes * 60_000;
    this.state = 'idle';
  }

  tick(now) {
    if (this.state !== 'work') return false;
    this.#remainingMs = Math.max(0, this.#deadline - now);
    if (this.#remainingMs > 0) return false;
    this.#deadline = null;
    this.state = 'finish';
    return true;
  }
}

if (typeof module !== 'undefined') module.exports = Pomodoro;
