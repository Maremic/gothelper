(() => {
  if (window !== window.top || !/(^|\.)youtube\.com$/.test(location.hostname)) return;
  let pageMode = false, previousURL = '', player, audio, analyser, source, stream, observed, bins;
  const css = document.createElement('style');
  css.textContent = `
    html.goth-video,html.goth-video body { overflow:hidden!important;background:#000!important }
    html.goth-video #movie_player { position:fixed!important; inset:0!important; width:100vw!important;height:100vh!important;
      max-height:none!important; z-index:2147483646!important;background:black!important; }
    html.goth-video #movie_player .html5-video-container { position:absolute!important;inset:0!important;width:100%!important;height:100%!important;transform:none!important; }
    html.goth-video #movie_player video { position:absolute!important;max-width:none!important;max-height:none!important;transform:none!important;inset:0!important;width:100%!important;height:100%!important;object-fit:contain!important; }
    html.goth-video #masthead-container { visibility:hidden!important }
    html.goth-video #movie_player .ytp-chrome-bottom { width:calc(100% - 24px)!important;left:12px!important; }
  `;
  function release() {
    if(source) source.disconnect();
    if(stream) stream.getTracks().forEach(track => track.stop());
    if(audio) audio.close().catch(()=>{});
    observed = stream = audio = source = analyser = bins = null;
  }
  function bind(video) {
    release(); observed = video;
    try {
      stream = video.captureStream();
      if (!stream.getAudioTracks().length) return;
      audio = new AudioContext();
      source = audio.createMediaStreamSource(stream);
      analyser = audio.createAnalyser(); analyser.fftSize = 512; analyser.smoothingTimeConstant=.32;
      bins = new Uint8Array(analyser.frequencyBinCount); source.connect(analyser);
      audio.resume().catch(()=>{});
    } catch { /* Playback remains usable when the stream cannot be analysed. */ }
  }
  function sample() {
    if (!css.isConnected && document.head) document.head.append(css);
    const url = location.pathname + ':' + new URLSearchParams(location.search).get('v');
    if (url !== previousURL) { pageMode = false; previousURL = url; release(); }
    player = document.querySelector('#movie_player');
    const video = player && player.querySelector('video');
    document.documentElement.classList.toggle('goth-video', !!video && location.pathname === '/watch' && !pageMode && !document.fullscreenElement);
    if (!video || video.paused || video.ended || video.readyState < 2) { if(observed) release(); return -2; }
    if (observed !== video) bind(video);
    if (video.muted || video.volume===0) return 0;
    if (!analyser || audio.state !== 'running') return -1;
    analyser.getByteFrequencyData(bins);
    let energy=0;
    for(let i=1;i<=32;i++) energy+=bins[i]*bins[i];
    const bass=(bins[1]+bins[2]+bins[3]+bins[4])/1020;
    return .60*bass+.40*Math.sqrt(energy/32)/255;
  }
  function readout() {
    const level=sample();
    const lines=player && level>=-1 ? Array.from(player.querySelectorAll('.caption-window .captions-text'))
      .filter(el=>el.getClientRects().length && getComputedStyle(el).visibility!=='hidden')
      .map(el=>el.innerText.trim()).filter(Boolean) : [];
    return level+'|'+encodeURIComponent([...new Set(lines)].join('\n').slice(0,320));
  }
  window.gothPlayer = { sample, readout, toggle() {
    if(document.fullscreenElement) document.exitFullscreen().catch(()=>{});
    pageMode = !pageMode; sample();
  }};
  addEventListener('pagehide', release);
})();