// Junta 256 frames (5,3 ms a 48 kHz) em PCM 16 bits estéreo e entrega à página.
class Envio extends AudioWorkletProcessor {
  constructor() { super(); this.b = new Int16Array(512); this.n = 0; }
  process(inputs) {
    const e = inputs[0], l = e[0];
    if (!l) return true;
    const r = e[1] || l;
    for (let i = 0; i < l.length; i++) {
      this.b[this.n++] = Math.max(-1, Math.min(1, l[i])) * 32767;
      this.b[this.n++] = Math.max(-1, Math.min(1, r[i])) * 32767;
      if (this.n === 512) {
        this.port.postMessage(this.b.buffer, [this.b.buffer]);
        this.b = new Int16Array(512); this.n = 0;
      }
    }
    return true;
  }
}
registerProcessor('envio', Envio);
