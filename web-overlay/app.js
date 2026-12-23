(function () {
  "use strict";

  var BUILD_VER = "0.4.0";
  var UNITY_TARGET = "DownRangeSandbox";

  var canvas = document.getElementById("unity-canvas");
  var loadingOverlay = document.getElementById("loading-overlay");
  var loadingStatus = document.getElementById("loading-status");
  var progressFill = document.getElementById("progress-fill");
  var errorBanner = document.getElementById("error-banner");
  var fullscreenBtn = document.getElementById("fullscreen-btn");
  var soundBtn = document.getElementById("sound-btn");
  var scopeBtn = document.getElementById("scope-btn");
  var toggleScopeDock = document.getElementById("toggle-scope-dock");
  var scopeFrame = document.getElementById("scope-frame");
  var scopeBadge = document.getElementById("scope-badge");

  var btnFire = document.getElementById("btn-fire");
  var btnFire5 = document.getElementById("btn-fire5");
  var btnClear = document.getElementById("btn-clear");
  var loadSelect = document.getElementById("load-select");
  var loadMeta = document.getElementById("load-meta");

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
  var camButtons = Array.prototype.slice.call(document.querySelectorAll("[data-cam]"));
  var tabButtons = Array.prototype.slice.call(document.querySelectorAll(".tab-btn"));
  var dockSections = Array.prototype.slice.call(document.querySelectorAll(".dock-section"));

  var unityInstance = null;
  var lastImpactSeq = 0;
  var soundEnabled = true;
  var burstTimers = [];

  var state = {
    highHotAir: false,
    slowMo: false,
    suppressor: false,
    muzzleBrake: false,
    scopeEnabled: true,
    recoilNs: 5.0,
    audioTag: "Standard"
  };

  // ===== Procedural Web Audio Engine (zero external files, unlocks cleanly on iOS Safari tap) =====
  var RangeAudio = (function () {
    var ctx = null;
    var noiseBuffer = null;

    function ensureContext() {
      var AudioCtx = window.AudioContext || window.webkitAudioContext;
      if (!AudioCtx) return null;
      if (!ctx) {
        ctx = new AudioCtx();
      }
      if (ctx.state === "suspended") {
        ctx.resume().catch(function () {});
      }
      if (!noiseBuffer) {
        var len = Math.floor(ctx.sampleRate * 0.65);
        noiseBuffer = ctx.createBuffer(1, len, ctx.sampleRate);
        var data = noiseBuffer.getChannelData(0);
        for (var i = 0; i < len; i++) {
          data[i] = Math.random() * 2 - 1;
        }
      }
      return ctx;
    }

    function playGunshot(recoilNs, suppressed, braked) {
      if (!soundEnabled) return;
      var c = ensureContext();
      if (!c) return;

      var now = c.currentTime;
      // Scale punch gently by recoil impulse (0.22 LR ~0.6 N*s up to 12 ga ~15 N*s)
      var intensity = Math.max(0.45, Math.min(1.25, 0.55 + (recoilNs || 5) * 0.055));
      var masterVol = suppressed ? 0.24 * intensity : (braked ? 0.55 * intensity : 0.46 * intensity);

      // 1. Sharp ballistic crack (band-passed noise burst)
      var crackSrc = c.createBufferSource();
      crackSrc.buffer = noiseBuffer;
      var crackFilter = c.createBiquadFilter();
      crackFilter.type = suppressed ? "bandpass" : "highpass";
      crackFilter.frequency.setValueAtTime(suppressed ? 1100 : (braked ? 1400 : 850), now);
      crackFilter.Q.setValueAtTime(suppressed ? 1.8 : 0.7, now);

      var crackGain = c.createGain();
      var crackDecay = suppressed ? 0.065 : (braked ? 0.16 : 0.13);
      crackGain.gain.setValueAtTime(0.001, now);
      crackGain.gain.exponentialRampToValueAtTime(masterVol, now + 0.003);
      crackGain.gain.exponentialRampToValueAtTime(0.0008, now + crackDecay);

      crackSrc.connect(crackFilter);
      crackFilter.connect(crackGain);
      crackGain.connect(c.destination);
      crackSrc.start(now);
      crackSrc.stop(now + crackDecay + 0.02);

      // 2. Low-frequency muzzle blast thump (pitch-swept sine)
      var osc = c.createOscillator();
      osc.type = "triangle";
      var startHz = suppressed ? 140 : (190 - Math.min(60, (recoilNs || 5) * 3.5));
      osc.frequency.setValueAtTime(startHz, now);
      osc.frequency.exponentialRampToValueAtTime(34, now + (suppressed ? 0.055 : 0.11));

      var thumpGain = c.createGain();
      var thumpVol = suppressed ? 0.22 : Math.min(0.6, 0.35 * intensity);
      thumpGain.gain.setValueAtTime(thumpVol, now);
      thumpGain.gain.exponentialRampToValueAtTime(0.001, now + (suppressed ? 0.06 : 0.12));

      osc.connect(thumpGain);
      thumpGain.connect(c.destination);
      osc.start(now);
      osc.stop(now + 0.14);

      // 3. Subtle outdoor range echo tail (non-suppressed)
      if (!suppressed) {
        var tailSrc = c.createBufferSource();
        tailSrc.buffer = noiseBuffer;
        var tailFilter = c.createBiquadFilter();
        tailFilter.type = "lowpass";
        tailFilter.frequency.setValueAtTime(620, now);
        tailFilter.frequency.exponentialRampToValueAtTime(160, now + 0.42);

        var tailGain = c.createGain();
        tailGain.gain.setValueAtTime(0.001, now);
        tailGain.gain.linearRampToValueAtTime(masterVol * 0.34, now + 0.015);
        tailGain.gain.exponentialRampToValueAtTime(0.0008, now + 0.44);

        tailSrc.connect(tailFilter);
        tailFilter.connect(tailGain);
        tailGain.connect(c.destination);
        tailSrc.start(now);
        tailSrc.stop(now + 0.46);
      }
    }

    function playSteelPing(distYd) {
      if (!soundEnabled) return;
      var c = ensureContext();
      if (!c) return;

      var now = c.currentTime;
      var atten = Math.max(0.18, Math.min(0.45, 0.42 - (distYd || 100) * 0.00045));
      var freqs = [2080, 3260, 4780];
      for (var i = 0; i < freqs.length; i++) {
        var osc = c.createOscillator();
        osc.type = "sine";
        osc.frequency.setValueAtTime(freqs[i], now);
        var g = c.createGain();
        var vol = atten / (i + 1.3);
        var decay = 0.42 - i * 0.09;
        g.gain.setValueAtTime(0.0008, now);
        g.gain.exponentialRampToValueAtTime(vol, now + 0.004);
        g.gain.exponentialRampToValueAtTime(0.0005, now + decay);
        osc.connect(g);
        g.connect(c.destination);
        osc.start(now);
        osc.stop(now + decay + 0.02);
      }
    }

    function playDirtThud() {
      if (!soundEnabled) return;
      var c = ensureContext();
      if (!c) return;

      var now = c.currentTime;
      var src = c.createBufferSource();
      src.buffer = noiseBuffer;
      var lp = c.createBiquadFilter();
      lp.type = "lowpass";
      lp.frequency.setValueAtTime(240, now);
      var g = c.createGain();
      g.gain.setValueAtTime(0.16, now);
      g.gain.exponentialRampToValueAtTime(0.0008, now + 0.09);
      src.connect(lp);
      lp.connect(g);
      g.connect(c.destination);
      src.start(now);
      src.stop(now + 0.11);
    }

    function playPaperPunch() {
      if (!soundEnabled) return;
      var c = ensureContext();
      if (!c) return;

      var now = c.currentTime;
      var src = c.createBufferSource();
      src.buffer = noiseBuffer;
      var bp = c.createBiquadFilter();
      bp.type = "bandpass";
      bp.frequency.setValueAtTime(1600, now);
      bp.Q.setValueAtTime(1.5, now);
      var g = c.createGain();
      g.gain.setValueAtTime(0.24, now);
      g.gain.exponentialRampToValueAtTime(0.0008, now + 0.055);
      src.connect(bp);
      bp.connect(g);
      g.connect(c.destination);
      src.start(now);
      src.stop(now + 0.07);
    }

    return {
      unlock: ensureContext,
      playGunshot: playGunshot,
      playSteelPing: playSteelPing,
      playPaperPunch: playPaperPunch,
      playDirtThud: playDirtThud
    };
  })();

  function sendUnity(method, value) {
    if (!unityInstance) return;
    unityInstance.SendMessage(UNITY_TARGET, method, String(value));
  }

  function showError(msg) {
    errorBanner.textContent = msg;
    errorBanner.classList.remove("hidden");
    loadingOverlay.classList.add("hidden");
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
      fullscreenBtn, scopeBtn, toggleScopeDock, btnFire, btnFire5, btnClear, loadSelect,
      sliderPitch, sliderYaw, sliderWind,
      toggleHot, toggleSlowMo, toggleSup, toggleBrake
    ].concat(zeroButtons, camButtons);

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

  // Receive live telemetry snapshots from RangeSandboxController via DownrangeBridge.jslib
  window.onDownrangeTelemetry = function (jsonText) {
    var d;
    try {
      d = JSON.parse(jsonText);
    } catch (e) {
      return;
    }

    if (typeof d.loadIndex === "number" && loadSelect.value !== String(d.loadIndex)) {
      loadSelect.value = String(d.loadIndex);
    }

    state.recoilNs = typeof d.recoilNs === "number" ? d.recoilNs : 5.0;
    state.audioTag = d.audioTag || "Standard";

    loadMeta.textContent =
      d.dragModel + " BC " + Number(d.bc).toFixed(3) +
      " \u00b7 " + Number(d.weightGr).toFixed(1) + " gr" +
      " \u00b7 " + Number(d.barrelIn).toFixed(1) + "\" barrel \u00b7 Nominal";

    metricMuzzle.textContent =
      Math.round(d.mvFps).toLocaleString() + " fps \u00b7 " +
      Number(d.recoilNs).toFixed(1) + " N\u00b7s (" + Math.round(d.recoilJ) + " J)";

    if (d.hasHit) {
      if (d.hitTargetBoard) {
        metricImpact.textContent = d.hitRing + " (" + Number(d.hitRadiusIn).toFixed(1) + "\" off) \u00b7 " + d.hitTarget;
      } else {
        metricImpact.textContent = d.hitTarget + " @ " + Number(d.hitDistYd).toFixed(1) + " yd";
      }
      metricTerminal.textContent =
        Math.round(d.hitSpeedFps).toLocaleString() + " fps \u00b7 " +
        Math.round(d.hitEnergyFtLb).toLocaleString() + " ft-lb";
      var driftPrefix = d.hitDriftIn >= 0 ? "+" : "";
      metricDrift.textContent =
        Number(d.hitTofS).toFixed(2) + " s \u00b7 " +
        (d.hitTargetBoard ? driftPrefix + Number(d.hitDriftIn).toFixed(1) + "\" X" : d.hitOutcome);
      metricImpactCell.classList.toggle("hit-steel", !!d.hitBullseye);

      if (typeof d.impactSeq === "number" && d.impactSeq > lastImpactSeq) {
        lastImpactSeq = d.impactSeq;
        if (d.hitBullseye) {
          RangeAudio.playSteelPing(d.hitDistYd);
        } else if (d.hitTargetBoard) {
          RangeAudio.playPaperPunch();
        } else {
          RangeAudio.playDirtThud();
        }
      }
    } else {
      metricImpact.textContent = d.shotSummary || "Ready to fire";
      metricTerminal.textContent = "\u2014";
      metricDrift.textContent = "\u2014";
      metricImpactCell.classList.remove("hit-steel");
    }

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

    setToggleState(toggleHot, state.highHotAir);
    setToggleState(toggleSlowMo, state.slowMo);
    setToggleState(toggleSup, state.suppressor);
    setToggleState(toggleBrake, state.muzzleBrake);
    setActiveZero(d.targetIndex, !!d.isHighArc);
    setActiveCam(d.cameraMode);
  };

  function toggleScope() {
    state.scopeEnabled = !state.scopeEnabled;
    sendUnity("JsSetScopeEnabled", state.scopeEnabled ? "1" : "0");
  }

  scopeBtn.addEventListener("click", toggleScope);
  toggleScopeDock.addEventListener("click", toggleScope);

  soundBtn.addEventListener("click", function () {
    soundEnabled = !soundEnabled;
    soundBtn.textContent = soundEnabled ? "Sound" : "Muted";
    soundBtn.classList.toggle("active", soundEnabled);
    soundBtn.setAttribute("aria-pressed", soundEnabled ? "true" : "false");
    if (soundEnabled) RangeAudio.unlock();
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
    for (var i = 0; i < 5; i++) {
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
    showBanner: showBanner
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
        loadingOverlay.classList.add("hidden");
        setControlsEnabled(true);
        fullscreenBtn.addEventListener("click", function () {
          unityInstance.SetFullscreen(1);
        });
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
