(function () {
  "use strict";

  var BUILD_VER = "0.2.0";
  var UNITY_TARGET = "DownRangeSandbox";

  var canvas = document.getElementById("unity-canvas");
  var loadingOverlay = document.getElementById("loading-overlay");
  var loadingStatus = document.getElementById("loading-status");
  var progressFill = document.getElementById("progress-fill");
  var errorBanner = document.getElementById("error-banner");
  var fullscreenBtn = document.getElementById("fullscreen-btn");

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
  var state = {
    highHotAir: false,
    slowMo: false,
    suppressor: false,
    muzzleBrake: false
  };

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
      fullscreenBtn, btnFire, btnFire5, btnClear, loadSelect,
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

    loadMeta.textContent =
      d.dragModel + " BC " + Number(d.bc).toFixed(3) +
      " \u00b7 " + Number(d.weightGr).toFixed(1) + " gr" +
      " \u00b7 " + Number(d.barrelIn).toFixed(1) + "\" barrel \u00b7 Nominal";

    metricMuzzle.textContent =
      Math.round(d.mvFps).toLocaleString() + " fps \u00b7 " +
      Number(d.recoilNs).toFixed(1) + " N\u00b7s (" + Math.round(d.recoilJ) + " J)";

    if (d.hasHit) {
      metricImpact.textContent = d.hitTarget + " @ " + Number(d.hitDistYd).toFixed(1) + " yd";
      metricTerminal.textContent =
        Math.round(d.hitSpeedFps).toLocaleString() + " fps \u00b7 " +
        Math.round(d.hitEnergyFtLb).toLocaleString() + " ft-lb";
      var driftPrefix = d.hitDriftIn >= 0 ? "+" : "";
      metricDrift.textContent =
        Number(d.hitTofS).toFixed(2) + " s \u00b7 " +
        (d.hitSteel ? driftPrefix + Number(d.hitDriftIn).toFixed(1) + "\" X \u00b7 " : "") +
        d.hitOutcome;
      metricImpactCell.classList.toggle("hit-steel", !!d.hitSteel);
    } else {
      metricImpact.textContent = d.shotSummary || "Ready to fire";
      metricTerminal.textContent = "\u2014";
      metricDrift.textContent = "\u2014";
      metricImpactCell.classList.remove("hit-steel");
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
  btnFire.addEventListener("click", function () { sendUnity("JsFire", "1"); });
  btnFire5.addEventListener("click", function () { sendUnity("JsFire", "5"); });
  btnClear.addEventListener("click", function () { sendUnity("JsClear", "1"); });

  loadSelect.addEventListener("change", function () {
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

    loadingStatus.textContent = "Downloading & compiling WebAssembly (~6 MB)...";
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
