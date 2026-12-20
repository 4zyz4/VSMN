(function () {
  'use strict';

  var CHANNEL_DEFS = {
    1: [['M', '单声道']],
    2: [['L', '左'], ['R', '右']],
    4: [['FL', '前置左'], ['FR', '前置右'], ['RL', '后置左'], ['RR', '后置右']]
  };
  var LS = {
    id: 'vsmn_client_id',
    name: 'vsmn_client_name',
    channels: 'vsmn_client_channels'
  };

  // 屏幕常亮视频兜底：1.2 秒 176x144 黑色短视频，带数字静音音轨
  // （MP4 H.264+AAC / WebM VP8+Vorbis）。非安全上下文（局域网 HTTP）下
  // Screen Wake Lock API 不可用，循环播放带静音音轨的视频可让移动浏览器保持亮屏。
  var AWAKE_MP4 = 'data:video/mp4;base64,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';
  var AWAKE_WEBM = 'data:video/webm;base64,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AACSpgGeKQKaKAIAAAAAAACAJoqAaKqAqJoAAAAAAAAAoIkiIKoiIJoqAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACSpgGaKAKeKAIAAAAAAACAJoqAqJqAKKoAAAAAAAAAoIkmIJoqIKomAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACAAACAAAcAgAALodCQFQFAnACAwXEsCwAAHEnSLAAAcCRL0wAAwNI0UQQAAEvTRBEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAwIADAECACWWg0JCVAEAUAIBBMTwNYFkAywJoGkDTAJ4H8DyAKAIAAQAABQ4AAAE2aEosDlBoyEoAIAoAwKAolmVZngdN0zRRhKZpmihC0zRPFKFpmiaKEEXPM014oueZJkxTFE0TiKJpCgAAKHAAAAiwQVNicYBCQ1YCACEBAAZHsSxP8zzPE0XTVFVomueJoiiKpmmqKjTN80RRFE3TNFUVmuZ5oiiKpqmqqgpN8zxRFEXTVFVVheeJoiiapmmqquvC80RRFE3TNFXVdSGKomiapqmqquu6QBRN0zRVVVVdF4iiaZqmqrquLANRNE3TVFXXlWVgmqqqqqrrurIMUE1VVVXXlWWAqrqq67quLANUVXVd15VlGeC6ruvKsmzbAFzXdWXZtgUAABw4AAAEGEEnGVUWYaMJFx6AQkNWBABRAACAMUwpppRhTEIoITSKSQgphExKSqmVVEFIJaVSKgippFRKRqWllFLKIJRSUioVhFRKKqUAALADBwCwAwuh0JCVAEAeAABBiFKMMcaclFIpxpxzTkqpFGPOOSelZIwx55yTUjLGmHPOSSkdc84556SUjDnnnHNSSuecc845KaWUzjnnnJRSSgidc05KKaVzzjknAACowAEAIMBGkc0JRoIKDVkJAKQCABgcx7I0TdM8TxQ1SdI0z/M8UTRNTbI0zfM8TxRNk+d5niiKommqKs/zPFEURdNUVa4riqZpmqqqqmRZFEXRNFVVdWGapqmqquq6ME1RVFXVdV3IsmmqquvKMmzbNFXVdWUZqKqqyq4sA9dVVdeVZQEA4AkOAEAFNqyOcFI0FlhoyEoAIAMAgCAEIaUUQkophJRSCCmlEBIAADDgAAAQYEIZKDRkRQAQJwAAICSlgk5KJaGUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimlk1JKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllJJSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSSmllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRSSimllFJKKaWUUkoppZRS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';

  function $(id) { return document.getElementById(id); }

  function lsGet(key) {
    try { return window.localStorage.getItem(key); } catch (e) { return null; }
  }
  function lsSet(key, value) {
    try { window.localStorage.setItem(key, value); } catch (e) { /* private mode */ }
  }

  function randomId() {
    var chars = 'abcdef0123456789';
    var bytes = new Uint8Array(12);
    if (window.crypto && window.crypto.getRandomValues) {
      window.crypto.getRandomValues(bytes);
    } else {
      for (var i = 0; i < bytes.length; i++) bytes[i] = Math.floor(Math.random() * 256);
    }
    var out = '';
    for (var j = 0; j < bytes.length; j++) out += chars[bytes[j] % 16];
    return out;
  }

  function randomSuffix() {
    var chars = 'ABCDEF0123456789';
    var s = '';
    for (var i = 0; i < 4; i++) s += chars[Math.floor(Math.random() * chars.length)];
    return s;
  }

  function defaultName() {
    var ua = navigator.userAgent || '';
    var isPhone = /Android|iPhone|iPod|Mobile/i.test(ua) || (/iPad/i.test(ua));
    return (isPhone ? '手机' : '电脑') + ' ' + randomSuffix();
  }

  var clientId = lsGet(LS.id);
  if (!clientId || !/^[A-Za-z0-9_-]{8,48}$/.test(clientId)) {
    clientId = randomId();
    lsSet(LS.id, clientId);
  }
  var clientName = (lsGet(LS.name) || '').trim() || defaultName();
  if (clientName.length > 28) clientName = clientName.slice(0, 28);
  var savedChannels = parseInt(lsGet(LS.channels) || '2', 10);
  var channels = (savedChannels === 1 || savedChannels === 2 || savedChannels === 4) ? savedChannels : 2;

  // ── WebSocket ─────────────────────────────────────────────────────────────
  var ws = null;
  var wsReady = false;
  var reconnectTimer = null;
  var reconnectDelay = 700;

  // ── 虚拟流格式 / 音频图 ───────────────────────────────────────────────────
  var virtualRate = 48000;
  var audioCtx = null;
  var processor = null;
  var processorChannels = 0;
  var audioActive = false;
  var fifo = null;
  var fifoCapFrames = 0;
  var fifoRead = 0;
  var fifoWrite = 0;
  var fifoCount = 0;
  var playing = false;
  var prebufferFrames = 0;
  var fifoTrimThresholdFrames = 0;
  var fifoTrimTargetFrames = 0;
  var pcmScratch = new Float32Array(0);
  var resample = { havePrev: false, prev: null, phase: 0 };
  var packets = 0;
  var lastPacketAt = 0;
  var nameTimer = null;
  var toastTimer = null;

  // ── 屏幕常亮 / 横屏状态 ───────────────────────────────────────────────────
  var root = document.documentElement;
  var handheld = isHandheldDevice();
  var keepAwakeWanted = false;
  var keepAwakeMode = 'off'; // off | busy | wakeLock | video | unavailable
  var awakeToken = 0;
  var wakeLockSeq = 0;
  var wakeLock = null;
  var awakeVideo = null;

  // ── UI 基础函数 ───────────────────────────────────────────────────────────
  function toast(message) {
    var el = $('toast');
    el.textContent = message;
    el.classList.add('show');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(function () { el.classList.remove('show'); }, 2200);
  }

  function setConn(kind, text) {
    var chip = $('connChip');
    chip.className = 'chip ' + kind;
    $('connText').textContent = text;
  }

  function rateText(rate) {
    var khz = rate / 1000;
    return (Math.abs(khz - Math.round(khz)) < 0.001 ? String(Math.round(khz)) : khz.toFixed(1)) + ' kHz';
  }

  function updateChannelUi() {
    var buttons = $('channelSeg').querySelectorAll('button');
    for (var i = 0; i < buttons.length; i++) {
      var value = parseInt(buttons[i].getAttribute('data-channels'), 10);
      buttons[i].classList.toggle('selected', value === channels);
      buttons[i].setAttribute('aria-pressed', value === channels ? 'true' : 'false');
    }
    var chipBox = $('channelChips');
    chipBox.innerHTML = '';
    var defs = CHANNEL_DEFS[channels] || CHANNEL_DEFS[2];
    for (var j = 0; j < defs.length; j++) {
      var chip = document.createElement('span');
      chip.className = 'chan-chip';
      var b = document.createElement('b');
      b.textContent = defs[j][0];
      var span = document.createElement('span');
      span.textContent = defs[j][1];
      chip.appendChild(b);
      chip.appendChild(span);
      chipBox.appendChild(chip);
    }
    $('nodeId').textContent = '设备 ID ' + clientId.toUpperCase();
  }

  function updateRateUi() {
    $('rateLabel').textContent = '采样率 ' + rateText(virtualRate);
  }

  function updateAudioUi() {
    var btn = $('audioBtn');
    btn.classList.toggle('on', audioActive);
    btn.textContent = audioActive ? '音频输出中 点击暂停' : '启用音频输出';
    $('audioTitle').textContent = audioActive ? '音频输出已启用' : '音频输出未启用';
    $('audioSub').textContent = audioActive
      ? '已作为扬声器节点加入 VSMN 音频网络'
      : '浏览器要求先点击一次按钮才允许播放声音';
  }

  // ── 屏幕方向检测与横屏锁定 ────────────────────────────────────────────────
  function isHandheldDevice() {
    var ua = navigator.userAgent || '';
    if (/Android|iPhone|iPad|iPod|Mobile/i.test(ua)) return true;
    // iPadOS 13+ 默认以 Macintosh 桌面 UA 上报，但支持多点触控。
    if (/Macintosh/i.test(ua) && navigator.maxTouchPoints > 1) return true;
    try {
      if (window.matchMedia('(pointer: coarse)').matches &&
          Math.min(window.screen.width || 9999, window.screen.height || 9999) <= 1024) return true;
    } catch (e) { /* ignore */ }
    return false;
  }

  function updateOrientation() {
    var w = window.innerWidth || root.clientWidth || 0;
    var h = window.innerHeight || root.clientHeight || 0;
    var physicalLandscape = w > h;
    var rotate = !physicalLandscape && handheld;
    root.classList.toggle('force-rotate', rotate);
    root.classList.toggle('layout-landscape', physicalLandscape || rotate);
    root.setAttribute('data-orientation', physicalLandscape ? 'landscape' : (rotate ? 'rotated' : 'portrait'));
  }

  function scheduleOrientation() {
    updateOrientation();
    setTimeout(updateOrientation, 80);
    setTimeout(updateOrientation, 360);
  }

  function tryFullscreenAndLockLandscape() {
    if (!handheld) return;
    var fullscreenPromise = null;
    try {
      if (!document.fullscreenElement && root.requestFullscreen) {
        fullscreenPromise = root.requestFullscreen({ navigationUI: 'hide' });
      }
    } catch (e) { fullscreenPromise = null; }

    function lockLandscape() {
      try {
        if (screen.orientation && screen.orientation.lock) {
          var lockPromise = screen.orientation.lock('landscape');
          if (lockPromise && lockPromise.catch) lockPromise.catch(function () {});
        }
      } catch (e) { /* 不支持锁定时由 CSS 自动旋转兜底 */ }
      scheduleOrientation();
    }

    if (fullscreenPromise && fullscreenPromise.then) {
      fullscreenPromise.then(function () {
        lockLandscape();
      }).catch(function () {
        lockLandscape();
      });
    } else {
      lockLandscape();
    }
  }

  // ── 屏幕常亮：优先系统唤醒锁，失败则播放隐藏循环视频 ─────────────────────
  function updateAwakeUi() {
    var chip = $('awakeChip');
    var text = $('awakeText');
    var cls = 'mode-off';
    var label = '屏幕常亮 未开启';
    var pressed = 'false';
    var tip = '点击切换屏幕常亮';
    if (keepAwakeMode === 'wakeLock' || keepAwakeMode === 'video') {
      cls = 'mode-on';
      label = '屏幕常亮 已开启';
      pressed = 'true';
      tip = keepAwakeMode === 'wakeLock'
        ? '系统唤醒锁已生效 点击关闭屏幕常亮'
        : '当前使用视频兜底保持屏幕常亮 点击关闭';
    } else if (keepAwakeMode === 'busy') {
      cls = 'mode-busy';
      label = '屏幕常亮 开启中';
      pressed = 'true';
      tip = '正在开启屏幕常亮';
    } else if (keepAwakeMode === 'unavailable') {
      cls = 'mode-na';
      label = '屏幕常亮 不可用';
      tip = '当前浏览器阻止了屏幕常亮 点击重试';
    }
    chip.className = 'chip chip-button ' + cls;
    chip.setAttribute('aria-pressed', pressed);
    chip.setAttribute('data-mode', keepAwakeMode);
    chip.title = tip;
    text.textContent = label;
  }

  function ensureAwakeVideo() {
    if (awakeVideo) return awakeVideo;
    var video = document.createElement('video');
    video.setAttribute('playsinline', '');
    video.setAttribute('webkit-playsinline', '');
    video.setAttribute('aria-hidden', 'true');
    video.setAttribute('disablepictureinpicture', '');
    video.tabIndex = -1;
    video.loop = true;
    video.preload = 'auto';
    try { video.disableRemotePlayback = true; } catch (e) { /* ignore */ }

    var mp4 = document.createElement('source');
    mp4.type = 'video/mp4';
    mp4.src = AWAKE_MP4;
    video.appendChild(mp4);
    var webm = document.createElement('source');
    webm.type = 'video/webm';
    webm.src = AWAKE_WEBM;
    video.appendChild(webm);

    // MP4 时长超过 1 秒：用 timeupdate 回到开头循环，兼容不触发 loop 的移动浏览器。
    video.addEventListener('loadedmetadata', function () {
      if (isFinite(video.duration) && video.duration > 1) {
        video.loop = false;
        video.addEventListener('timeupdate', function () {
          if (video.currentTime > 0.55) {
            try { video.currentTime = 0.05; } catch (e) { /* ignore */ }
          }
        });
      }
    });

    // 留在渲染树与视口内（2 像素、透明度 0.01）：屏幕外或隐藏的 video
    // 会被部分移动浏览器暂停解码，导致常亮失效。
    video.style.cssText = 'position:fixed;left:0;top:0;width:2px;height:2px;opacity:0.01;pointer-events:none;z-index:2147483647;';
    document.body.appendChild(video);
    awakeVideo = video;
    return video;
  }

  async function playAwakeVideo(video, muted) {
    try {
      video.muted = muted;
      if (muted) video.setAttribute('muted', '');
      else video.removeAttribute('muted');
      if (video.ended) {
        try { video.currentTime = 0; } catch (e) { /* ignore */ }
      }
      var p = video.play();
      if (p && p.then) await p;
      return !video.paused;
    } catch (e) {
      return false;
    }
  }

  async function startAwakeVideo() {
    var video = ensureAwakeVideo();
    // 先按“有声”播放：内嵌音轨是数字静音，不会发出声音，但部分移动浏览器
    // 只在带音频的媒体播放期间保持亮屏（NoSleep.js 也采用同样做法）。
    // 若浏览器拒绝无手势的有声播放，再退回静音播放（静音视频允许自动播放）。
    if (await playAwakeVideo(video, false)) return true;
    return await playAwakeVideo(video, true);
  }

  function stopAwakeVideo() {
    if (!awakeVideo) return;
    try { awakeVideo.pause(); } catch (e) { /* ignore */ }
  }

  function releaseNativeWakeLock() {
    wakeLockSeq++;
    var lock = wakeLock;
    wakeLock = null;
    if (!lock) return;
    try {
      var p = lock.release();
      if (p && p.catch) p.catch(function () {});
    } catch (e) { /* ignore */ }
  }

  async function acquireNativeWakeLock() {
    if (!('wakeLock' in navigator) || document.visibilityState !== 'visible') return false;
    var seq = ++wakeLockSeq;
    try {
      var lock = await navigator.wakeLock.request('screen');
      if (seq !== wakeLockSeq || !keepAwakeWanted) {
        try { lock.release(); } catch (e) { /* ignore */ }
        return false;
      }
      wakeLock = lock;
      lock.addEventListener('release', function () {
        if (wakeLock === lock) wakeLock = null;
        if (keepAwakeWanted && document.visibilityState === 'visible') {
          setTimeout(function () {
            if (keepAwakeWanted && !wakeLock && keepAwakeMode === 'wakeLock') applyKeepAwake();
          }, 400);
        }
      });
      return true;
    } catch (e) {
      return false;
    }
  }

  async function applyKeepAwake() {
    var token = ++awakeToken;
    if (!keepAwakeWanted) {
      keepAwakeMode = 'off';
      updateAwakeUi();
      return;
    }

    if (wakeLock) {
      stopAwakeVideo();
      keepAwakeMode = 'wakeLock';
      updateAwakeUi();
      return;
    }

    if ('wakeLock' in navigator && document.visibilityState === 'visible') {
      var nativeOk = await acquireNativeWakeLock();
      if (token !== awakeToken) return;
      if (nativeOk) {
        stopAwakeVideo();
        keepAwakeMode = 'wakeLock';
        updateAwakeUi();
        return;
      }
    }

    var videoOk = await startAwakeVideo();
    if (token !== awakeToken) return;
    if (videoOk) {
      keepAwakeMode = 'video';
      updateAwakeUi();
      return;
    }

    keepAwakeMode = 'unavailable';
    updateAwakeUi();
  }

  function requestKeepAwake() {
    keepAwakeWanted = true;
    if (keepAwakeMode !== 'wakeLock' && keepAwakeMode !== 'video') {
      keepAwakeMode = 'busy';
      updateAwakeUi();
    }
    applyKeepAwake();
  }

  function stopKeepAwake() {
    keepAwakeWanted = false;
    awakeToken++;
    releaseNativeWakeLock();
    stopAwakeVideo();
    keepAwakeMode = 'off';
    updateAwakeUi();
  }

  function onAwakeChipClick() {
    if (keepAwakeWanted && keepAwakeMode !== 'unavailable') {
      stopKeepAwake();
    } else {
      requestKeepAwake();
    }
  }

  // ── PCM FIFO + 重采样 ─────────────────────────────────────────────────────
  function ctxRate() {
    return audioCtx ? audioCtx.sampleRate : 48000;
  }

  function initAudioBuffer() {
    var outRate = ctxRate();
    fifoCapFrames = Math.ceil(outRate * 1.2);
    fifo = new Float32Array(fifoCapFrames * channels);
    fifoRead = 0;
    fifoWrite = 0;
    fifoCount = 0;
    playing = false;
    // 低延迟参数：25 ms 预缓冲，超过 45 ms 回落到 25 ms。
    prebufferFrames = Math.round(outRate * 0.025);
    fifoTrimThresholdFrames = Math.round(outRate * 0.045);
    fifoTrimTargetFrames = Math.round(outRate * 0.025);
    resample.havePrev = false;
    resample.prev = new Float32Array(channels);
    resample.phase = 0;
  }

  // 高水位修剪：网络突发、页面切到后台被节流或两端时钟漂移都会让 FIFO
  // 水位只增不减。超过阈值时丢弃最旧音频回到目标水位，避免延迟持续累积。
  function trimFifoIfNeeded() {
    if (!fifo || fifoCount <= fifoTrimThresholdFrames) return;
    var excess = fifoCount - fifoTrimTargetFrames;
    fifoRead = (fifoRead + excess) % fifoCapFrames;
    fifoCount = fifoTrimTargetFrames;
  }

  function clearAudioBuffer() {
    fifoRead = 0;
    fifoWrite = 0;
    fifoCount = 0;
    playing = false;
    resample.havePrev = false;
    resample.phase = 0;
  }

  function feedPcm(pcm, frames) {
    if (!fifo) return;
    var ch = channels;
    var prev = resample.prev;
    var outRate = ctxRate();
    var step = virtualRate / outRate;
    if (!isFinite(step) || step <= 0) step = 1;

    // 时钟漂移补偿：按 FIFO 水位相对目标的偏差微调重采样步长（最大 ±0.5%），
    // 让主机虚拟时钟与浏览器 AudioContext 时钟长期保持同步，避免周期性
    // 欠载或丢帧。稳态修正量只有零点几个音分，听不出音高变化。
    if (fifoTrimTargetFrames > 0 && outRate > 0) {
      var drift = (fifoCount - fifoTrimTargetFrames) / outRate;
      var adjust = Math.max(-0.005, Math.min(0.005, drift * 0.25));
      step *= 1 + adjust;
    }

    for (var f = 0; f < frames; f++) {
      var base = f * ch;
      if (!resample.havePrev) {
        for (var c0 = 0; c0 < ch; c0++) prev[c0] = pcm[base + c0];
        resample.havePrev = true;
        resample.phase = 0;
        continue;
      }

      // 在 prev 与当前帧之间线性插值，产生输出采样率的帧。
      while (resample.phase < 1) {
        var t = resample.phase;
        if (fifoCount >= fifoCapFrames) {
          fifoRead = (fifoRead + 1) % fifoCapFrames;
          fifoCount--;
        }
        var w = fifoWrite * ch;
        for (var c1 = 0; c1 < ch; c1++) {
          var a = prev[c1];
          fifo[w + c1] = a + (pcm[base + c1] - a) * t;
        }
        fifoWrite = (fifoWrite + 1) % fifoCapFrames;
        fifoCount++;
        resample.phase += step;
      }
      resample.phase -= 1;
      for (var c2 = 0; c2 < ch; c2++) prev[c2] = pcm[base + c2];
    }
    trimFifoIfNeeded();
  }

  function onAudioProcess(event) {
    var outBuf = event.outputBuffer;
    var outCh = outBuf.numberOfChannels;
    var frames = outBuf.length;
    var ch = channels;

    if (!audioActive || !fifo) {
      playing = false;
      for (var z = 0; z < outCh; z++) outBuf.getChannelData(z).fill(0);
      return;
    }

    trimFifoIfNeeded();
    if (fifoCount >= prebufferFrames) playing = true;
    if (fifoCount === 0) playing = false;

    var readFrames = playing ? Math.min(frames, fifoCount) : 0;
    for (var c = 0; c < outCh; c++) {
      var data = outBuf.getChannelData(c);
      if (c >= ch) {
        data.fill(0);
        continue;
      }
      var r = fifoRead;
      for (var i = 0; i < readFrames; i++) {
        data[i] = fifo[r * ch + c];
        r++;
        if (r >= fifoCapFrames) r = 0;
      }
      for (var k = readFrames; k < frames; k++) data[k] = 0;
    }

    if (readFrames > 0) {
      fifoRead = (fifoRead + readFrames) % fifoCapFrames;
      fifoCount -= readFrames;
    }
  }

  function createProcessorForChannels() {
    // ScriptProcessorNode 在普通 HTTP 下也可用；AudioWorklet 需要安全上下文，
    // 局域网 IP 的 HTTP 页面不是安全上下文。
    var attempts = [
      [512, 1, channels],
      [512, 0, channels],
      [1024, 1, channels],
      [1024, 0, channels],
      [2048, 1, channels],
      [2048, 0, channels]
    ];
    var lastError = null;
    for (var i = 0; i < attempts.length; i++) {
      var node = null;
      try {
        node = audioCtx.createScriptProcessor(attempts[i][0], attempts[i][1], attempts[i][2]);
      } catch (e) {
        lastError = e;
      }
      if (node) {
        node.onaudioprocess = onAudioProcess;
        node.connect(audioCtx.destination);
        return node;
      }
    }
    throw lastError || new Error('无法创建音频处理节点');
  }

  function ensureProcessor() {
    if (processor && processorChannels === channels) return;
    if (processor) {
      try { processor.onaudioprocess = null; processor.disconnect(); } catch (e) { /* ignore */ }
    }
    processor = createProcessorForChannels();
    processorChannels = channels;
    initAudioBuffer();
  }

  async function enableAudio() {
    var AudioCtor = window.AudioContext || window.webkitAudioContext;
    if (!AudioCtor) {
      toast('当前浏览器不支持播放音频');
      return false;
    }
    if (!audioCtx) {
      // 请求浏览器交互式低延迟输出缓冲。
      try { audioCtx = new AudioCtor({ latencyHint: 'interactive' }); }
      catch (e) { audioCtx = new AudioCtor(); }
    }
    ensureProcessor();
    initAudioBuffer();
    try {
      if (audioCtx.state !== 'running') await audioCtx.resume();
    } catch (e) {
      toast('无法启动音频：' + (e && e.message ? e.message : e));
      return false;
    }
    return true;
  }

  async function toggleAudio() {
    if (!audioActive) {
      // 以下两个调用发生在点击手势内：请求全屏并锁定横屏，同时开启屏幕常亮。
      tryFullscreenAndLockLandscape();
      requestKeepAwake();
      var ok = await enableAudio();
      if (!ok) {
        stopKeepAwake();
        return;
      }
      audioActive = true;
      packets = 0;
      updateAudioUi();
      sendJson({ type: 'activate', value: true });
    } else {
      audioActive = false;
      sendJson({ type: 'activate', value: false });
      if (fifo) clearAudioBuffer();
      updateAudioUi();
      stopKeepAwake();
      if (audioCtx && audioCtx.state === 'running') {
        try { await audioCtx.suspend(); } catch (e) { /* ignore */ }
      }
    }
  }

  // ── 音频数据包处理 ────────────────────────────────────────────────────────
  function handleBinary(buffer) {
    if (buffer.byteLength < 12) return;
    var view = new DataView(buffer);
    if (view.getUint8(0) !== 0x56 || view.getUint8(1) !== 0x53) return;
    if (view.getUint8(2) !== 1) return;
    var ch = view.getUint8(3);
    var frames = view.getUint16(8, true);
    if (ch !== channels || frames === 0) return;
    var expected = 12 + frames * ch * 2;
    if (buffer.byteLength < expected) return;

    packets++;
    lastPacketAt = performance.now();

    if (!audioActive || !audioCtx || audioCtx.state !== 'running' || !fifo) return;

    var total = frames * ch;
    if (pcmScratch.length < total) pcmScratch = new Float32Array(total);
    for (var i = 0; i < total; i++) {
      pcmScratch[i] = view.getInt16(12 + i * 2, true) / 32768;
    }
    feedPcm(pcmScratch, frames);
  }

  function handleServerText(text) {
    var msg;
    try { msg = JSON.parse(text); } catch (e) { return; }
    if (!msg || msg.type !== 'welcome') return;

    if (typeof msg.id === 'string' && /^[A-Za-z0-9_-]{8,48}$/.test(msg.id)) {
      clientId = msg.id;
      lsSet(LS.id, clientId);
    }
    if (typeof msg.name === 'string' && msg.name) {
      clientName = msg.name;
      lsSet(LS.name, clientName);
      if (document.activeElement !== $('nameInput')) $('nameInput').value = clientName;
    }
    if (typeof msg.channels === 'number' && CHANNEL_DEFS[msg.channels]) {
      channels = msg.channels;
      lsSet(LS.channels, String(channels));
    }
    virtualRate = (typeof msg.sampleRate === 'number' && msg.sampleRate > 0) ? msg.sampleRate : 48000;
    wsReady = true;
    reconnectDelay = 700;
    setConn('ok', '已连接');
    updateChannelUi();
    updateRateUi();

    if (audioCtx) {
      // 主机可能以新的采样率重建了虚拟声卡，重新初始化缓冲与重采样器。
      if (processor && processorChannels !== channels) {
        try { processor.onaudioprocess = null; processor.disconnect(); } catch (e) { /* ignore */ }
        processor = null;
      }
      if (audioActive) {
        try {
          ensureProcessor();
        } catch (e) {
          toast('无法切换声道布局：' + (e && e.message ? e.message : e));
          audioActive = false;
          updateAudioUi();
          stopKeepAwake();
          return;
        }
      }
      initAudioBuffer();
    }

    if (audioActive) {
      if (audioCtx && audioCtx.state === 'suspended') {
        audioCtx.resume().catch(function () { /* ignore */ });
      }
      sendJson({ type: 'activate', value: true });
    }
  }

  function sendJson(obj) {
    if (ws && ws.readyState === WebSocket.OPEN) {
      ws.send(JSON.stringify(obj));
    }
  }

  function connect() {
    clearTimeout(reconnectTimer);
    reconnectTimer = null;
    if (ws) {
      ws.onopen = null;
      ws.onmessage = null;
      ws.onclose = null;
      ws.onerror = null;
      try { ws.close(); } catch (e) { /* ignore */ }
    }
    wsReady = false;
    setConn('connecting', '连接中');

    var protocol = location.protocol === 'https:' ? 'wss://' : 'ws://';
    var socket;
    try {
      socket = new WebSocket(protocol + location.host + '/ws');
    } catch (e) {
      scheduleReconnect();
      return;
    }
    ws = socket;
    socket.binaryType = 'arraybuffer';

    socket.onopen = function () {
      if (ws !== socket) return;
      sendJson({ type: 'hello', id: clientId, name: clientName, channels: channels });
    };
    socket.onmessage = function (event) {
      if (ws !== socket) return;
      if (typeof event.data === 'string') handleServerText(event.data);
      else if (event.data instanceof ArrayBuffer) handleBinary(event.data);
    };
    socket.onerror = function () {
      try { socket.close(); } catch (e) { /* ignore */ }
    };
    socket.onclose = function () {
      if (ws !== socket) return;
      wsReady = false;
      setConn('off', '重连中…');
      scheduleReconnect();
    };
  }

  function scheduleReconnect() {
    clearTimeout(reconnectTimer);
    reconnectTimer = setTimeout(connect, reconnectDelay);
    reconnectDelay = Math.min(3000, reconnectDelay + 350);
  }

  // ── 用户操作 ──────────────────────────────────────────────────────────────
  function changeChannels(value) {
    if (!CHANNEL_DEFS[value] || value === channels) return;
    channels = value;
    lsSet(LS.channels, String(channels));
    updateChannelUi();
    if (audioCtx && audioActive) {
      try {
        ensureProcessor();
      } catch (e) {
        toast('无法切换到 ' + value + ' 声道：' + (e && e.message ? e.message : e));
        audioActive = false;
        updateAudioUi();
        stopKeepAwake();
        return;
      }
    }
    // 重新连接，让主机登记新的声道数量并清理失效路由。
    connect();
  }

  function onNameInput() {
    var input = $('nameInput');
    clearTimeout(nameTimer);
    nameTimer = setTimeout(function () {
      var value = (input.value || '').trim().slice(0, 28);
      if (!value) return;
      clientName = value;
      lsSet(LS.name, clientName);
      sendJson({ type: 'rename', name: clientName });
    }, 280);
  }

  function onNameBlur() {
    var input = $('nameInput');
    if (!input.value.trim()) input.value = clientName;
  }

  // ── 状态刷新 ──────────────────────────────────────────────────────────────
  function tickStats() {
    var live = audioActive && (performance.now() - lastPacketAt < 450);
    $('meter').classList.toggle('on', live);
    $('statPackets').textContent = String(packets);
    $('statState').textContent = audioActive ? (live ? '输出中' : '已启用') : '未启用';
    var ms = 0;
    if (audioCtx && fifoCount > 0) ms = Math.round(fifoCount / ctxRate() * 1000);
    var el = $('statBuffer');
    el.textContent = ms + ' ms';
    if (audioCtx) {
      var outputMs = Math.round(((audioCtx.baseLatency || 0) + (audioCtx.outputLatency || 0)) * 1000);
      el.title = 'FIFO ' + ms + ' ms · 浏览器音频输出 ' + outputMs + ' ms';
    }
  }

  // ── 初始化 ────────────────────────────────────────────────────────────────
  function init() {
    $('nameInput').value = clientName;
    $('nameInput').addEventListener('input', onNameInput);
    $('nameInput').addEventListener('blur', onNameBlur);
    $('footHost').textContent = location.host;
    $('audioBtn').addEventListener('click', toggleAudio);
    $('awakeChip').addEventListener('click', onAwakeChipClick);

    var buttons = $('channelSeg').querySelectorAll('button');
    for (var i = 0; i < buttons.length; i++) {
      (function (button) {
        button.addEventListener('click', function () {
          changeChannels(parseInt(button.getAttribute('data-channels'), 10));
        });
      })(buttons[i]);
    }

    // 自动检测屏幕方向：横屏设备直接使用横屏布局，手持设备竖屏时自动旋转。
    window.addEventListener('resize', scheduleOrientation);
    window.addEventListener('orientationchange', scheduleOrientation);
    if (screen.orientation && screen.orientation.addEventListener) {
      screen.orientation.addEventListener('change', scheduleOrientation);
    }
    document.addEventListener('fullscreenchange', scheduleOrientation);
    if (window.visualViewport) window.visualViewport.addEventListener('resize', scheduleOrientation);
    updateOrientation();

    document.addEventListener('visibilitychange', function () {
      if (document.visibilityState === 'visible') {
        scheduleOrientation();
        // 包括之前标记为不可用的情况：回到前台后都重新尝试一次。
        if (keepAwakeWanted) applyKeepAwake();
      }
    });

    // 若首次尝试被浏览器拦截，在用户下一次触摸/点击时借手势重试。
    document.addEventListener('pointerdown', function () {
      if (keepAwakeWanted && keepAwakeMode === 'unavailable') applyKeepAwake();
    }, true);

    window.addEventListener('pagehide', function () {
      // 进入后台或离开页面时释放唤醒锁并暂停兜底视频；返回时重新申请。
      releaseNativeWakeLock();
      stopAwakeVideo();
    });
    window.addEventListener('pageshow', function () {
      scheduleOrientation();
      if (keepAwakeWanted) applyKeepAwake();
    });

    updateChannelUi();
    updateRateUi();
    updateAudioUi();
    updateAwakeUi();
    setInterval(tickStats, 180);
    tickStats();

    connect();
  }

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init);
  else init();
})();
