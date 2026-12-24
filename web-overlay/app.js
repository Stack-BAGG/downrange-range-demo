(function () {
  "use strict";

  var BUILD_VER = "0.9.1";
  var UNITY_TARGET = "DownRangeSandbox";

  // Swallow unrelated browser-injected errors (e.g., Brave/Firefox iOS `__firefox__` WKWebView hooks
  // or browser extensions) in capture phase before Unity's loader.js aborts createUnityInstance().
  function isExternalBrowserError(msg, filename) {
    var text = String(msg || "");
    var src = String(filename || "");
    if (/__firefox__|__gCrWeb|__brave__|webkit\.messageHandlers/i.test(text)) {
      return true;
    }
    if (/^(chrome-extension|moz-extension|safari-extension|safari-web-extension|webkit-masked-url):/i.test(src)) {
      return true;
    }
    return false;
  }

  window.addEventListener("error", function (e) {
    if (isExternalBrowserError(e && e.message, e && e.filename)) {
      e.stopImmediatePropagation();
      e.preventDefault();
    }
  }, true);

  window.addEventListener("unhandledrejection", function (e) {
    var reason = e && e.reason;
    var msg = reason && reason.message ? reason.message : reason;
    if (isExternalBrowserError(msg, "")) {
      e.stopImmediatePropagation();
      e.preventDefault();
    }
  }, true);

  var canvas = document.getElementById("unity-canvas");
  var loadingOverlay = document.getElementById("loading-overlay");
  var loadingStatus = document.getElementById("loading-status");
  var progressFill = document.getElementById("progress-fill");
  var errorBanner = document.getElementById("error-banner");
  var fullscreenBtn = document.getElementById("fullscreen-btn");
  var soundBtn = document.getElementById("sound-btn");
  var scopeBtn = document.getElementById("scope-btn");
  var toggleScopeDock = document.getElementById("toggle-scope-dock");
  var toggleGroupRings = document.getElementById("toggle-group-rings");
  var toggleSunset = document.getElementById("toggle-sunset");
  var scopeFrame = document.getElementById("scope-frame");
  var scopeBadge = document.getElementById("scope-badge");
  var groupOverlay = document.getElementById("group-overlay");

  var btnFire = document.getElementById("btn-fire");
  var btnFire5 = document.getElementById("btn-fire5");
  var btnClear = document.getElementById("btn-clear");
  var loadSelect = document.getElementById("load-select");
  var loadColorDot = document.getElementById("load-color-dot");
  var loadMetaText = document.getElementById("load-meta-text");
  var toggleHoldZero = document.getElementById("toggle-hold-zero");

  var sliderPitch = document.getElementById("slider-pitch");
  var sliderYaw = document.getElementById("slider-yaw");
  var sliderWind = document.getElementById("slider-wind");
  var valPitch = document.getElementById("val-pitch");
  var valYaw = document.getElementById("val-yaw");
  var valWind = document.getElementById("val-wind");

  var toggleHot = document.getElementById("toggle-hot");
  var toggleSlowMo = document.getElementById("toggle-slowmo");
  var toggleSup = document.getElementById("toggle-sup");
  var toggleBrake = document.getElementById("toggle-brake");

  var metricMuzzle = document.getElementById("metric-muzzle");
  var metricImpact = document.getElementById("metric-impact");
  var metricImpactCell = document.getElementById("metric-impact-cell");
  var metricTerminal = document.getElementById("metric-terminal");
  var metricDrift = document.getElementById("metric-drift");

  var zeroButtons = Array.prototype.slice.call(document.querySelectorAll("[data-zero]"));
  var barrierButtons = Array.prototype.slice.call(document.querySelectorAll("[data-barrier]"));
  var camButtons = Array.prototype.slice.call(document.querySelectorAll("[data-cam]"));
  var tabButtons = Array.prototype.slice.call(document.querySelectorAll(".tab-btn"));
  var dockSections = Array.prototype.slice.call(document.querySelectorAll(".dock-section"));

  var unityInstance = null;
  var engineReady = false;
  var initWatchdog = null;
  var lastImpactSeq = 0;
  var soundEnabled = true;
  var burstTimers = [];

  var state = {
    highHotAir: false,
    slowMo: false,
    suppressor: false,
    muzzleBrake: false,
    holdZero: false,
    barrierMode: 0,
    scopeEnabled: true,
    groupRings: true,
    goldenHour: false,
    recoilNs: 5.0,
    audioTag: "Standard"
  };

  // ===== Procedural Web Audio Engine (iOS Silent-Switch & Safari-safe) =====
  var RangeAudio = (function () {
    var ctx = null;
    var masterOut = null;
    var noiseBuffer = null;
    var silentAudio = null;
    var silentAudioUrl = null;
    var silentPrimed = false;
    var isIOS = /iPhone|iPad|iPod/i.test(navigator.userAgent) ||
      (navigator.platform === "MacIntel" && navigator.maxTouchPoints > 1);

    function setAudioSession(mode) {
      if (navigator.audioSession) {
        try {
          if (navigator.audioSession.type !== mode) {
            navigator.audioSession.type = mode;
          }
          return true;
        } catch (e) {}
      }
      return false;
    }

    // Request playback audio session before Unity/WebAudio initializes so iOS bypasses Silent Mode.
    setAudioSession("playback");

    function getSilentWavUrl() {
      if (silentAudioUrl) return silentAudioUrl;
      // 44-byte RIFF/WAVE header + 1102 silent 16-bit mono PCM samples @ 44.1 kHz (25 ms)
      var dataBytes = 2204;
      var buf = new ArrayBuffer(44 + dataBytes);
      var view = new DataView(buf);
      function writeStr(off, s) {
        for (var i = 0; i < s.length; i++) view.setUint8(off + i, s.charCodeAt(i));
      }
      writeStr(0, "RIFF");
      view.setUint32(4, 36 + dataBytes, true);
      writeStr(8, "WAVE");
      writeStr(12, "fmt ");
      view.setUint32(16, 16, true);
      view.setUint16(20, 1, true);
      view.setUint16(22, 1, true);
      view.setUint32(24, 44100, true);
      view.setUint32(28, 88200, true);
      view.setUint16(32, 2, true);
      view.setUint16(34, 16, true);
      writeStr(36, "data");
      view.setUint32(40, dataBytes, true);
      try {
        silentAudioUrl = URL.createObjectURL(new Blob([buf], { type: "audio/wav" }));
      } catch (e) {
        silentAudioUrl = null;
      }
      return silentAudioUrl;
    }

    function primePlaybackChannel(fromGesture) {
      if (!soundEnabled) return;
      var hasAudioSession = setAudioSession("playback");
      if (!fromGesture || !isIOS) return;

      // On iOS 16.4+ with navigator.audioSession, a single one-shot silent <audio> play
      // nudges WebKit to engage the Playback AVAudioSession without leaving a Lock Screen widget.
      // On older iOS without navigator.audioSession, loop quietly while visible & unmuted.
      if (hasAudioSession && silentPrimed) return;
      var url = getSilentWavUrl();
      if (!url) return;

      if (!silentAudio) {
        silentAudio = document.createElement("audio");
        silentAudio.setAttribute("playsinline", "");
        silentAudio.setAttribute("webkit-playsinline", "");
        silentAudio.setAttribute("x-webkit-airplay", "deny");
        silentAudio.preload = "auto";
        silentAudio.loop = !hasAudioSession;
        silentAudio.src = url;
      }
      try {
        var playPromise = silentAudio.play();
        if (playPromise && typeof playPromise.then === "function") {
          playPromise.then(function () {
            silentPrimed = true;
          }).catch(function () {});
        } else {
          silentPrimed = true;
        }
      } catch (e) {}
    }

    function pauseFallbackAudio() {
      if (silentAudio && !silentAudio.paused) {
        try { silentAudio.pause(); } catch (e) {}
      }
    }

    function ensureContext(fromGesture) {
      var AudioCtx = window.AudioContext || window.webkitAudioContext;
      if (!AudioCtx) return null;
      primePlaybackChannel(fromGesture);

      if (!ctx || ctx.state === "closed") {
        ctx = new AudioCtx();
        noiseBuffer = null;
        if (typeof ctx.createDynamicsCompressor === "function") {
          var comp = ctx.createDynamicsCompressor();
          comp.threshold.value = -8;
          comp.knee.value = 12;
          comp.ratio.value = 6;
          comp.attack.value = 0.002;
          comp.release.value = 0.08;
          comp.connect(ctx.destination);
          masterOut = comp;
        } else {
          masterOut = ctx.destination;
        }
      }

      if (!noiseBuffer) {
        var len = Math.floor(ctx.sampleRate * 0.65);
        noiseBuffer = ctx.createBuffer(1, len, ctx.sampleRate);
        var data = noiseBuffer.getChannelData(0);
        for (var i = 0; i < len; i++) {
          data[i] = Math.random() * 2 - 1;
        }
      }

      if (ctx.state !== "running") {
        try {
          // Kick WebKit audio graph awake with a 1-sample silent buffer on gesture
          if (fromGesture) {
            var blip = ctx.createBufferSource();
            blip.buffer = ctx.createBuffer(1, 1, 22050);
            blip.connect(masterOut);
            blip.start(0);
          }
        } catch (e) {}
        try {
          var p = ctx.resume();
          if (p && typeof p.catch === "function") p.catch(function () {});
        } catch (e) {}
      }
      return ctx;
    }

    function withReadyContext(fromGesture, fn) {
      if (!soundEnabled) return;
      var c = ensureContext(fromGesture);
      if (!c) return;
      if (c.state === "running") {
        fn(c);
        return;
      }
      try {
        var p = c.resume();
        if (p && typeof p.then === "function") {
          p.then(function () {
            if (soundEnabled && c.state === "running") {
              fn(c);
            }
          }).catch(function () {});
        } else {
          fn(c);
        }
      } catch (e) {}
    }

    function playGunshot(recoilNs, suppressed, braked) {
      withReadyContext(true, function (c) {
        var now = c.currentTime + 0.004;
        // Scale punch gently by recoil impulse (0.22 LR ~0.6 N*s up to 12 ga ~15 N*s)
        var intensity = Math.max(0.55, Math.min(1.25, 0.62 + (recoilNs || 5) * 0.055));
        var masterVol = Math.min(0.95, suppressed ? 0.36 * intensity : (braked ? 0.82 * intensity : 0.72 * intensity));

        // 1. Sharp ballistic crack (band/high-passed noise burst)
        var crackSrc = c.createBufferSource();
        crackSrc.buffer = noiseBuffer;
        var crackFilter = c.createBiquadFilter();
        crackFilter.type = suppressed ? "bandpass" : "highpass";
        crackFilter.frequency.setValueAtTime(suppressed ? 1100 : (braked ? 1200 : 720), now);
        crackFilter.Q.setValueAtTime(suppressed ? 1.6 : 0.7, now);

        var crackGain = c.createGain();
        var crackDecay = suppressed ? 0.075 : (braked ? 0.18 : 0.15);
        crackGain.gain.setValueAtTime(0.001, now);
        crackGain.gain.exponentialRampToValueAtTime(masterVol, now + 0.003);
        crackGain.gain.exponentialRampToValueAtTime(0.0008, now + crackDecay);

        crackSrc.connect(crackFilter);
        crackFilter.connect(crackGain);
        crackGain.connect(masterOut);
        crackSrc.start(now);
        crackSrc.stop(now + crackDecay + 0.02);

        // 2. Mid/low muzzle blast punch (audible even on small phone speakers)
        var osc = c.createOscillator();
        osc.type = "triangle";
        var startHz = suppressed ? 210 : (310 - Math.min(80, (recoilNs || 5) * 4.5));
        osc.frequency.setValueAtTime(startHz, now);
        osc.frequency.exponentialRampToValueAtTime(52, now + (suppressed ? 0.06 : 0.12));

        var thumpGain = c.createGain();
        var thumpVol = suppressed ? 0.32 : Math.min(0.85, 0.56 * intensity);
        thumpGain.gain.setValueAtTime(thumpVol, now);
        thumpGain.gain.exponentialRampToValueAtTime(0.001, now + (suppressed ? 0.065 : 0.13));

        osc.connect(thumpGain);
        thumpGain.connect(masterOut);
        osc.start(now);
        osc.stop(now + 0.15);

        // 3. Outdoor range echo tail (non-suppressed)
        if (!suppressed) {
          var tailSrc = c.createBufferSource();
          tailSrc.buffer = noiseBuffer;
          var tailFilter = c.createBiquadFilter();
          tailFilter.type = "lowpass";
          tailFilter.frequency.setValueAtTime(920, now);
          tailFilter.frequency.exponentialRampToValueAtTime(190, now + 0.42);

          var tailGain = c.createGain();
          tailGain.gain.setValueAtTime(0.001, now);
          tailGain.gain.linearRampToValueAtTime(masterVol * 0.42, now + 0.014);
          tailGain.gain.exponentialRampToValueAtTime(0.0008, now + 0.44);

          tailSrc.connect(tailFilter);
          tailFilter.connect(tailGain);
          tailGain.connect(masterOut);
          tailSrc.start(now);
          tailSrc.stop(now + 0.46);
        }
      });
    }

    function playSteelPing(distYd) {
      withReadyContext(false, function (c) {
        var now = c.currentTime + 0.004;
        var atten = Math.max(0.24, Math.min(0.58, 0.54 - (distYd || 100) * 0.00045));
        var freqs = [2080, 3260, 4780];
        for (var i = 0; i < freqs.length; i++) {
          var osc = c.createOscillator();
          osc.type = "sine";
          osc.frequency.setValueAtTime(freqs[i], now);
          var g = c.createGain();
          var vol = atten / (i + 1.25);
          var decay = 0.42 - i * 0.09;
          g.gain.setValueAtTime(0.0008, now);
          g.gain.exponentialRampToValueAtTime(vol, now + 0.004);
          g.gain.exponentialRampToValueAtTime(0.0005, now + decay);
          osc.connect(g);
          g.connect(masterOut);
          osc.start(now);
          osc.stop(now + decay + 0.02);
        }
      });
    }

    function playDirtThud() {
      withReadyContext(false, function (c) {
        var now = c.currentTime + 0.004;
        var src = c.createBufferSource();
        src.buffer = noiseBuffer;
        var lp = c.createBiquadFilter();
        lp.type = "lowpass";
        lp.frequency.setValueAtTime(340, now);
        var g = c.createGain();
        g.gain.setValueAtTime(0.28, now);
        g.gain.exponentialRampToValueAtTime(0.0008, now + 0.1);
        src.connect(lp);
        lp.connect(g);
        g.connect(masterOut);
        src.start(now);
        src.stop(now + 0.12);
      });
    }

    function playPaperPunch() {
      withReadyContext(false, function (c) {
        var now = c.currentTime + 0.004;
        var src = c.createBufferSource();
        src.buffer = noiseBuffer;
        var bp = c.createBiquadFilter();
        bp.type = "bandpass";
        bp.frequency.setValueAtTime(1600, now);
        bp.Q.setValueAtTime(1.5, now);
        var g = c.createGain();
        g.gain.setValueAtTime(0.36, now);
        g.gain.exponentialRampToValueAtTime(0.0008, now + 0.06);
        src.connect(bp);
        bp.connect(g);
        g.connect(masterOut);
        src.start(now);
        src.stop(now + 0.08);
      });
    }

    function playWoodCrack() {
      withReadyContext(false, function (c) {
        var now = c.currentTime + 0.004;
        var src = c.createBufferSource();
        src.buffer = noiseBuffer;
        var bp = c.createBiquadFilter();
        bp.type = "bandpass";
        bp.frequency.setValueAtTime(680, now);
        bp.Q.setValueAtTime(1.8, now);
        var g = c.createGain();
        g.gain.setValueAtTime(0.46, now);
        g.gain.exponentialRampToValueAtTime(0.0008, now + 0.085);
        src.connect(bp);
        bp.connect(g);
        g.connect(masterOut);
        src.start(now);
        src.stop(now + 0.1);
      });
    }

    function unlock() {
      if (!soundEnabled) return;
      ensureContext(true);
    }

    function setMuted(muted) {
      if (muted) {
        pauseFallbackAudio();
      } else {
        unlock();
      }
    }

    function handleGestureUnlock() {
      if (!soundEnabled) return;
      if (ctx && ctx.state === "running" && (!isIOS || silentPrimed)) return;
      unlock();
    }

    document.addEventListener("touchstart", handleGestureUnlock, true);
    document.addEventListener("touchend", handleGestureUnlock, true);
    document.addEventListener("pointerdown", handleGestureUnlock, true);
    document.addEventListener("click", handleGestureUnlock, true);
    document.addEventListener("keydown", handleGestureUnlock, true);
    document.addEventListener("visibilitychange", function () {
      if (document.hidden) {
        silentPrimed = false;
        pauseFallbackAudio();
      } else if (soundEnabled && ctx && ctx.state !== "running") {
        setAudioSession("playback");
        try {
          var p = ctx.resume();
          if (p && typeof p.catch === "function") p.catch(function () {});
        } catch (e) {}
      }
    });

    return {
      unlock: unlock,
      setMuted: setMuted,
      playGunshot: playGunshot,
      playSteelPing: playSteelPing,
      playPaperPunch: playPaperPunch,
      playWoodCrack: playWoodCrack,
      playDirtThud: playDirtThud
    };
  })();

  function formatErrorText(err) {
    if (!err) return "Unknown WebGL runtime error.";
    if (typeof err === "string") return err;
    if (err.message) return String(err.message);
    return String(err);
  }

  function showError(msg) {
    cancelBurst();
    if (initWatchdog) {
      clearTimeout(initWatchdog);
      initWatchdog = null;
    }
    setControlsEnabled(false);
    errorBanner.textContent = "";

    var span = document.createElement("span");
    span.className = "error-banner-text";
    span.textContent = msg;
    errorBanner.appendChild(span);

    var reloadBtn = document.createElement("button");
    reloadBtn.type = "button";
    reloadBtn.className = "error-reload-btn";
    reloadBtn.textContent = "Reload Range";
    reloadBtn.addEventListener("click", function () {
      window.location.reload();
    });
    errorBanner.appendChild(reloadBtn);

    errorBanner.classList.remove("hidden");
    loadingOverlay.classList.add("hidden");
  }

  function sendUnity(method, value) {
    if (!unityInstance || !engineReady) return;
    try {
      unityInstance.SendMessage(UNITY_TARGET, method, String(value));
    } catch (err) {
      showError("Simulation runtime error (" + method + "): " + formatErrorText(err));
    }
  }

  function showBanner(msg, type) {
    if (type === "error") {
      showError(msg);
    } else if (type === "warning") {
      console.warn("[DownRange WebGL]", msg);
    } else {
      console.log("[DownRange WebGL]", msg);
    }
  }

  function setControlsEnabled(enabled) {
    var items = [
      fullscreenBtn, scopeBtn, toggleScopeDock, toggleGroupRings, toggleSunset, toggleHoldZero, btnFire, btnFire5, btnClear, loadSelect,
      sliderPitch, sliderYaw, sliderWind,
      toggleHot, toggleSlowMo, toggleSup, toggleBrake
    ].concat(zeroButtons, barrierButtons, camButtons);

    for (var i = 0; i < items.length; i++) {
      if (items[i]) items[i].disabled = !enabled;
    }
  }

  function setToggleState(btn, active) {
    btn.classList.toggle("active", !!active);
    btn.setAttribute("aria-pressed", active ? "true" : "false");
  }

  function setActiveZero(targetIndex, isHighArc) {
    for (var i = 0; i < zeroButtons.length; i++) {
      var idx = Number(zeroButtons[i].getAttribute("data-zero"));
      var active = isHighArc ? idx === 4 : idx === targetIndex;
      zeroButtons[i].classList.toggle("active", active);
    }
  }

  function setActiveCam(mode) {
    for (var i = 0; i < camButtons.length; i++) {
      var idx = Number(camButtons[i].getAttribute("data-cam"));
      camButtons[i].classList.toggle("active", idx === mode);
    }
  }

  function setActiveBarrier(mode) {
    for (var i = 0; i < barrierButtons.length; i++) {
      var idx = Number(barrierButtons[i].getAttribute("data-barrier"));
      barrierButtons[i].classList.toggle("active", idx === mode);
    }
  }

  function renderGroupOverlay(groups, holdZeroOn) {
    if (!groups || !groups.length) {
      groupOverlay.classList.add("hidden");
      groupOverlay.textContent = "";
      return;
    }

    groupOverlay.textContent = "";
    for (var i = 0; i < groups.length; i++) {
      var g = groups[i];
      var chip = document.createElement("div");
      chip.className = "group-chip";

      var dot = document.createElement("span");
      dot.className = "group-dot";
      dot.style.backgroundColor = g.colorHex || "#dafa46";
      chip.appendChild(dot);

      var nameEl = document.createElement("strong");
      nameEl.textContent = g.shortLabel + " (" + g.count + ")";
      chip.appendChild(nameEl);

      var statEl = document.createElement("span");
      statEl.className = "group-stat-muted";
      var txt = g.count >= 2
        ? Number(g.spreadIn).toFixed(1) + "\" \u00b7 " + Number(g.spreadMoa).toFixed(1) + " MOA"
        : "1 hit";
      if (holdZeroOn || Math.abs(g.meanYIn) >= 2.0 || Math.abs(g.meanXIn) >= 2.0) {
        var yArrow = g.meanYIn >= 0 ? "\u2191" : "\u2193";
        txt += " " + yArrow + Math.abs(g.meanYIn).toFixed(1) + "\"";
      }
      statEl.textContent = txt;
      chip.appendChild(statEl);

      groupOverlay.appendChild(chip);
    }
    groupOverlay.classList.remove("hidden");
  }

  function cancelBurst() {
    for (var i = 0; i < burstTimers.length; i++) {
      clearTimeout(burstTimers[i]);
    }
    burstTimers = [];
  }

  function fireSingleShot() {
    RangeAudio.playGunshot(state.recoilNs, state.suppressor, state.muzzleBrake);
    sendUnity("JsFire", "1");
  }

  function formatWindDrift(driftIn) {
    var val = Number(driftIn) || 0;
    if (Math.abs(val) < 0.05) {
      return "0.0\" drift";
    }
    var sign = val > 0 ? "+" : "-";
    var absIn = Math.abs(val);
    if (absIn >= 360) {
      return sign + (absIn / 36).toFixed(1) + " yd drift";
    }
    return sign + absIn.toFixed(1) + "\" drift";
  }

  // Receive live telemetry snapshots from RangeSandboxController via DownrangeBridge.jslib
  window.onDownrangeTelemetry = function (jsonText) {
    var d;
    try {
      d = JSON.parse(jsonText);
    } catch (e) {
      return;
    }

    if (!engineReady && d.ready) {
      engineReady = true;
      if (initWatchdog) {
        clearTimeout(initWatchdog);
        initWatchdog = null;
      }
      loadingOverlay.classList.add("hidden");
      setControlsEnabled(true);
      syncCanvasDpr();
    }

    if (typeof d.loadIndex === "number" && loadSelect.value !== String(d.loadIndex)) {
      loadSelect.value = String(d.loadIndex);
    }

    state.recoilNs = typeof d.recoilNs === "number" ? d.recoilNs : 5.0;
    state.audioTag = d.audioTag || "Standard";

    if (loadColorDot && d.currentLoadColorHex) {
      loadColorDot.style.backgroundColor = d.currentLoadColorHex;
    }
    loadMetaText.textContent =
      d.dragModel + " BC " + Number(d.bc).toFixed(3) +
      " \u00b7 " + Number(d.weightGr).toFixed(1) + " gr" +
      " \u00b7 " + Number(d.barrelIn).toFixed(1) + "\" barrel \u00b7 Nominal";

    metricMuzzle.textContent =
      Math.round(d.mvFps).toLocaleString() + " fps \u00b7 " +
      Number(d.recoilNs).toFixed(1) + " N\u00b7s (" + Math.round(d.recoilJ) + " J)";

    if (d.hasHit) {
      if (d.hitBarrier) {
        metricImpact.textContent = d.piercedBarrier
          ? "PIERCED " + d.hitBarrierName + " (~" + Math.round(d.barrierRetainedPct) + "% E, illust.)"
          : "STOPPED by " + d.hitBarrierName + " (illust.)";
      } else if (d.hitTargetBoard) {
        var prefix = d.piercedBarrier && d.hitBarrierName ? "Thru " + d.hitBarrierName + " \u2192 " : "";
        metricImpact.textContent = prefix + d.hitRing + " (" + Number(d.hitRadiusIn).toFixed(1) + "\" off)";
      } else {
        var surfaceLabel = d.hitTarget === "RangeFloor" ? "Ground" : d.hitTarget;
        metricImpact.textContent = surfaceLabel + " @ " + Number(d.hitDistYd).toFixed(1) + " yd";
      }
      metricTerminal.textContent =
        Math.round(d.hitSpeedFps).toLocaleString() + " fps \u00b7 " +
        Math.round(d.hitEnergyFtLb).toLocaleString() + " ft-lb";
      metricDrift.textContent =
        Number(d.hitTofS).toFixed(2) + " s \u00b7 " + formatWindDrift(d.hitDriftIn);
      metricImpactCell.classList.toggle("hit-steel", !!(d.hitBullseye || (d.hitBarrier && !d.piercedBarrier)));

      if (typeof d.impactSeq === "number" && d.impactSeq > lastImpactSeq) {
        lastImpactSeq = d.impactSeq;
        if (d.hitBarrier) {
          if (!d.piercedBarrier && d.barrierMode === 3) {
            RangeAudio.playSteelPing(d.hitDistYd);
          } else if (d.barrierMode === 2) {
            RangeAudio.playWoodCrack();
          } else {
            RangeAudio.playPaperPunch();
          }
        } else if (d.hitBullseye) {
          RangeAudio.playSteelPing(d.hitDistYd);
        } else if (d.hitTargetBoard) {
          RangeAudio.playPaperPunch();
        } else {
          RangeAudio.playDirtThud();
        }
      }
    } else if (d.timedOut) {
      metricImpact.textContent = d.shotSummary || "Shot timed out (>60 s)";
      metricTerminal.textContent = "\u2014";
      metricDrift.textContent = "Timed out (>60 s)";
      metricImpactCell.classList.remove("hit-steel");
    } else if (d.inFlight) {
      metricImpact.textContent = "In flight \u00b7 " + Math.round(d.flightDistYd || 0).toLocaleString() + " yd";
      metricTerminal.textContent = "Alt " + Math.round(d.flightAltFt || 0).toLocaleString() + " ft";
      metricDrift.textContent = Number(d.flightTofS || 0).toFixed(1) + " s \u00b7 Airborne";
      metricImpactCell.classList.remove("hit-steel");
    } else {
      metricImpact.textContent = d.shotSummary || "Ready to fire";
      metricTerminal.textContent = "\u2014";
      metricDrift.textContent = "\u2014";
      metricImpactCell.classList.remove("hit-steel");
    }

    state.holdZero = !!d.holdZero;
    setToggleState(toggleHoldZero, state.holdZero);
    toggleHoldZero.textContent = state.holdZero
      ? "Hold Zero (Compare Drop): ON"
      : "Hold Zero (Compare Drop): OFF";

    state.barrierMode = typeof d.barrierMode === "number" ? d.barrierMode : 0;
    setActiveBarrier(state.barrierMode);
    renderGroupOverlay(d.groups, state.holdZero);

    // Sync top-right Picture-in-Picture Target Scope overlay frame
    state.scopeEnabled = !!d.scopeEnabled;
    setToggleState(scopeBtn, state.scopeEnabled);
    setToggleState(toggleScopeDock, state.scopeEnabled);
    toggleScopeDock.textContent = state.scopeEnabled ? "Target Close-Up Scope: ON" : "Target Close-Up Scope: OFF";

    if (d.scopeVisible && d.scopeWidthPct > 1) {
      scopeFrame.style.left = d.scopeLeftPct.toFixed(2) + "%";
      scopeFrame.style.top = d.scopeTopPct.toFixed(2) + "%";
      scopeFrame.style.width = d.scopeWidthPct.toFixed(2) + "%";
      scopeFrame.style.height = d.scopeHeightPct.toFixed(2) + "%";
      scopeBadge.textContent = d.targetYards + " yd TARGET";
      scopeFrame.classList.remove("hidden");
    } else {
      scopeFrame.classList.add("hidden");
    }

    sliderPitch.value = Number(d.pitchDeg).toFixed(2);
    valPitch.textContent = Number(d.pitchDeg).toFixed(2) + "\u00b0";
    sliderYaw.value = Number(d.yawDeg).toFixed(2);
    valYaw.textContent = Number(d.yawDeg).toFixed(2) + "\u00b0";
    sliderWind.value = String(Math.round(d.crosswindMph));
    valWind.textContent = Math.round(d.crosswindMph) + " mph";

    state.highHotAir = !!d.highHotAir;
    state.slowMo = !!d.slowMo;
    state.suppressor = !!d.suppressor;
    state.muzzleBrake = !!d.muzzleBrake;
    state.goldenHour = !!d.goldenHour;
    state.groupRings = d.groupRings !== undefined ? !!d.groupRings : true;

    setToggleState(toggleHot, state.highHotAir);
    setToggleState(toggleSlowMo, state.slowMo);
    setToggleState(toggleSup, state.suppressor);
    setToggleState(toggleBrake, state.muzzleBrake);
    setToggleState(toggleSunset, state.goldenHour);
    toggleSunset.textContent = state.goldenHour ? "Lighting: Golden Hour" : "Lighting: Daylight";
    if (toggleGroupRings) {
      setToggleState(toggleGroupRings, state.groupRings);
      toggleGroupRings.textContent = state.groupRings ? "Group Rings on Target: ON" : "Group Rings on Target: OFF";
    }
    setActiveZero(d.targetIndex, !!d.isHighArc);
    setActiveCam(d.cameraMode);
  };

  function syncCanvasDpr() {
    if (!engineReady || !canvas) return;
    var cssW = canvas.clientWidth || window.innerWidth || 1;
    var dpr = canvas.width > 0 ? (canvas.width / cssW) : (window.devicePixelRatio || 1);
    if (dpr > 0 && isFinite(dpr)) {
      sendUnity("JsSetCanvasDpr", dpr.toFixed(3));
    }
  }

  window.addEventListener("resize", function () {
    setTimeout(syncCanvasDpr, 60);
  });

  function toggleScope() {
    state.scopeEnabled = !state.scopeEnabled;
    sendUnity("JsSetScopeEnabled", state.scopeEnabled ? "1" : "0");
  }

  scopeBtn.addEventListener("click", toggleScope);
  toggleScopeDock.addEventListener("click", toggleScope);

  toggleSunset.addEventListener("click", function () {
    state.goldenHour = !state.goldenHour;
    sendUnity("JsSetGoldenHour", state.goldenHour ? "1" : "0");
  });

  if (toggleGroupRings) {
    toggleGroupRings.addEventListener("click", function () {
      state.groupRings = !state.groupRings;
      sendUnity("JsSetGroupRings", state.groupRings ? "1" : "0");
    });
  }

  soundBtn.addEventListener("click", function () {
    soundEnabled = !soundEnabled;
    soundBtn.textContent = soundEnabled ? "Sound" : "Muted";
    soundBtn.classList.toggle("active", soundEnabled);
    soundBtn.setAttribute("aria-pressed", soundEnabled ? "true" : "false");
    RangeAudio.setMuted(!soundEnabled);
  });
  soundBtn.classList.add("active");

  // Wire mobile tab switcher
  tabButtons.forEach(function (btn) {
    btn.addEventListener("click", function () {
      var target = btn.getAttribute("data-tab");
      tabButtons.forEach(function (b) {
        var on = b === btn;
        b.classList.toggle("active", on);
        b.setAttribute("aria-selected", on ? "true" : "false");
      });
      dockSections.forEach(function (sec) {
        sec.classList.toggle("active", sec.getAttribute("data-panel") === target);
      });
    });
  });

  // Wire primary action & control bindings
  btnFire.addEventListener("click", function () {
    cancelBurst();
    fireSingleShot();
  });

  btnFire5.addEventListener("click", function () {
    cancelBurst();
    RangeAudio.unlock();
    fireSingleShot();
    for (var i = 1; i < 5; i++) {
      (function (idx) {
        var t = setTimeout(function () {
          fireSingleShot();
        }, idx * 130);
        burstTimers.push(t);
      })(i);
    }
  });

  btnClear.addEventListener("click", function () {
    cancelBurst();
    sendUnity("JsClear", "1");
  });

  loadSelect.addEventListener("change", function () {
    cancelBurst();
    sendUnity("JsSelectLoad", loadSelect.value);
  });

  zeroButtons.forEach(function (btn) {
    btn.addEventListener("click", function () {
      sendUnity("JsZeroTarget", btn.getAttribute("data-zero"));
    });
  });

  toggleHoldZero.addEventListener("click", function () {
    state.holdZero = !state.holdZero;
    sendUnity("JsSetHoldZero", state.holdZero ? "1" : "0");
  });

  barrierButtons.forEach(function (btn) {
    btn.addEventListener("click", function () {
      sendUnity("JsSetBarrierMode", btn.getAttribute("data-barrier"));
    });
  });

  camButtons.forEach(function (btn) {
    btn.addEventListener("click", function () {
      sendUnity("JsSetCameraMode", btn.getAttribute("data-cam"));
    });
  });

  sliderPitch.addEventListener("input", function () {
    valPitch.textContent = Number(sliderPitch.value).toFixed(2) + "\u00b0";
    sendUnity("JsSetPitch", sliderPitch.value);
  });

  sliderYaw.addEventListener("input", function () {
    valYaw.textContent = Number(sliderYaw.value).toFixed(2) + "\u00b0";
    sendUnity("JsSetYaw", sliderYaw.value);
  });

  sliderWind.addEventListener("input", function () {
    valWind.textContent = sliderWind.value + " mph";
    sendUnity("JsSetCrosswind", sliderWind.value);
  });

  toggleHot.addEventListener("click", function () {
    state.highHotAir = !state.highHotAir;
    sendUnity("JsSetHighHotAir", state.highHotAir ? "1" : "0");
  });

  toggleSlowMo.addEventListener("click", function () {
    state.slowMo = !state.slowMo;
    sendUnity("JsSetSlowMo", state.slowMo ? "1" : "0");
  });

  toggleSup.addEventListener("click", function () {
    state.suppressor = !state.suppressor;
    sendUnity("JsSetSuppressor", state.suppressor ? "1" : "0");
  });

  toggleBrake.addEventListener("click", function () {
    state.muzzleBrake = !state.muzzleBrake;
    sendUnity("JsSetMuzzleBrake", state.muzzleBrake ? "1" : "0");
  });

  // Boot Unity WebGL 2 runtime
  var buildUrl = "/Build";
  var loaderUrl = buildUrl + "/downrange.loader.js?v=" + BUILD_VER;
  var config = {
    arguments: [],
    dataUrl: buildUrl + "/downrange.data.unityweb?v=" + BUILD_VER,
    frameworkUrl: buildUrl + "/downrange.framework.js.unityweb?v=" + BUILD_VER,
    codeUrl: buildUrl + "/downrange.wasm.unityweb?v=" + BUILD_VER,
    streamingAssetsUrl: "StreamingAssets",
    fullscreenElementID: "unity-fullscreen-container",
    companyName: "StackBAGG",
    productName: "DownRange3D",
    productVersion: BUILD_VER,
    showBanner: showBanner,
    errorHandler: function (err, url, line) {
      if (isExternalBrowserError(err, url)) {
        return true;
      }
      showError("3D simulation error: " + formatErrorText(err));
      return true;
    },
    abortHandler: function (msg) {
      if (isExternalBrowserError(msg, "")) {
        return true;
      }
      showError("3D simulation halted: " + formatErrorText(msg));
      return true;
    }
  };

  if (/iPhone|iPad|iPod|Android/i.test(navigator.userAgent)) {
    config.devicePixelRatio = Math.min(window.devicePixelRatio || 1, 1.5);
  }

  var script = document.createElement("script");
  script.src = loaderUrl;
  script.onload = function () {
    if (typeof createUnityInstance !== "function") {
      showError("Unity WebGL loader did not initialize properly.");
      return;
    }

    loadingStatus.textContent = "Downloading & compiling WebAssembly (~5.2 MB)...";
    createUnityInstance(canvas, config, function (progress) {
      var pct = Math.max(4, Math.min(100, Math.round(progress * 100)));
      progressFill.style.width = pct + "%";
      if (pct < 90) {
        loadingStatus.textContent = "Downloading ballistics engine (" + pct + "%)...";
      } else {
        loadingStatus.textContent = "Starting 3D range simulation...";
      }
    })
      .then(function (instance) {
        unityInstance = instance;
        fullscreenBtn.addEventListener("click", function () {
          if (unityInstance) unityInstance.SetFullscreen(1);
        });
        if (!engineReady) {
          loadingStatus.textContent = "Building 3D range & targets...";
          initWatchdog = setTimeout(function () {
            if (!engineReady) {
              showError("3D range initialization timed out. Tap Reload Range to try again.");
            }
          }, 15000);
        }
      })
      .catch(function (err) {
        showError("Unable to start 3D WebGL simulation: " + String(err));
      });
  };
  script.onerror = function () {
    showError("Failed to load " + loaderUrl + ". Check your network connection and refresh.");
  };

  document.body.appendChild(script);
})();
