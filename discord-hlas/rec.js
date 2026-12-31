// Řeč na text a text na řeč, obojí přímo v počítači (sherpa-onnx): zvuk nikam neodchází. Čeština: Parakeet v3; hlas: Supertonic 3.
const path = require('node:path');
const sherpa = require('sherpa-onnx-node');
const { SLOZKA } = require('./spolecne');
const M = path.join(SLOZKA, 'modely'), T = path.join(M, 'supertonic'), A = path.join(M, 'sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8');

// Přepis sám hádá jazyk a z krátké věty ho neuhodne („Tak jo“ → „Tack Jo“). Proto dostane před ni českou větu a její slova se pak zahodí.
// Model jazyk pevně nastavit neumí. Změřeno 31. 12. 2026 na 36 krátkých větách strojovým hlasem: správně 34 místo 25.
const PREDPONA = 'Dobře, a teď k tomu, co jsme spolu řešili včera večer.', MEZERA = 0.5, KRATKA = 8; // sekundy; delší věta si s češtinou poradí sama
const spoj = (...casti) => { const o = new Float32Array(casti.reduce((n, c) => n + c.length, 0)); let i = 0; for (const c of casti) { o.set(c, i); i += c.length; } return o; };
const odCasu = (r, od) => r.tokens.filter((_, i) => r.timestamps[i] >= od).join('').trim();

async function nacti() {
  const tts = await sherpa.OfflineTts.createAsync({ model: { supertonic: {
    durationPredictor: T + '/duration_predictor.int8.onnx', textEncoder: T + '/text_encoder.int8.onnx', vectorEstimator: T + '/vector_estimator.int8.onnx',
    vocoder: T + '/vocoder.int8.onnx', ttsJson: T + '/tts.json', unicodeIndexer: T + '/unicode_indexer.bin', voiceStyle: T + '/voice.bin' }, numThreads: 4, provider: 'cpu' } });
  const asr = new sherpa.OfflineRecognizer({ featConfig: { sampleRate: 16000, featureDim: 80 }, modelConfig: {
    transducer: { encoder: A + '/encoder.int8.onnx', decoder: A + '/decoder.int8.onnx', joiner: A + '/joiner.int8.onnx' },
    tokens: A + '/tokens.txt', modelType: 'nemo_transducer', numThreads: 4, provider: 'cpu' } });
  const prepisZvuk = samples => { const st = asr.createStream(); st.acceptWaveform({ sampleRate: 16000, samples }); return asr.decodeAsync(st); };
  const z = await tts.generateAsync({ text: PREDPONA, enableExternalBuffer: false, generationConfig: { sid: 4, numSteps: 8, speed: 1.05, extra: { lang: 'cs' } } });
  const predpona = na16k(proDiscord(z.samples, z.sampleRate)), konec = predpona.length / 16000;
  return {
    // Async verze, aby se během počítání nezasekl zvuk, který zrovna hraje.
    async prepis(samples) {
      if (samples.length > KRATKA * 16000) return (await prepisZvuk(samples)).text.trim();
      return odCasu(await prepisZvuk(spoj(predpona, new Float32Array(MEZERA * 16000), samples)), konec + MEZERA / 2);
    },
    async rekni(text, hlas, kroky) {
      return tts.generateAsync({ text, enableExternalBuffer: false, generationConfig: { sid: hlas, numSteps: kroky, speed: 1.05, extra: { lang: 'cs' } } });
    },
  };
}
const usi = ticho => new sherpa.Vad({ sileroVad: { model: path.join(M, 'silero_vad.onnx'), threshold: 0.5, minSpeechDuration: 0.25,
  minSilenceDuration: ticho, maxSpeechDuration: 25, windowSize: 512 }, sampleRate: 16000, numThreads: 1, provider: 'cpu' }, 60);

// Discord posílá 48 kHz stereo, přepis chce 16 kHz mono: průměr šesti čísel (3 vzorky × 2 kanály).
function na16k(pcm) {
  const n = Math.floor(pcm.length / 12), out = new Float32Array(n);
  for (let i = 0; i < n; i++) { let s = 0; for (let j = 0; j < 6; j++) s += pcm.readInt16LE(i * 12 + j * 2); out[i] = s / 6 / 32768; }
  return out;
}
// Hlas má 44,1 kHz mono, Discord chce 48 kHz stereo: dopočítat mezilehlé vzorky.
function proDiscord(samples, rate) {
  const n = Math.floor(samples.length * 48000 / rate), out = Buffer.alloc(n * 4);
  for (let i = 0; i < n; i++) {
    const x = i * rate / 48000, a = Math.floor(x), b = Math.min(a + 1, samples.length - 1);
    const v = Math.max(-1, Math.min(1, samples[a] + (samples[b] - samples[a]) * (x - a))) * 32767 | 0;
    out.writeInt16LE(v, i * 4); out.writeInt16LE(v, i * 4 + 2);
  }
  return out;
}
module.exports = { odCasu, nacti, usi, na16k, proDiscord };
